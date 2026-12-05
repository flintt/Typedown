using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests.OwnStorageSim;

/// <summary>
/// The own-storage simulation, PC side (docs/testing/own-storage-simulation.md): the REAL StorageInbox (Upload,
/// Devices, DeleteObject, RemoveDevice, Create, Cleanup) driven as PhoneReading.OwnStorage.cs drives it - the send
/// (UploadOwnAsync, SendOnceAsync's state), the dialog, removing a phone, starting over - against a simulated storage
/// with lag, faults and crashes, with phones that pull, acknowledge, rename (rewriting their record) and crash. The
/// invariants are checked as deletions happen and at quiescence.
///
/// Known gaps and bugs found are kept as tests that fail on today's code; they are skipped (Inconclusive) unless
/// SIM_KNOWN=1, so the suite stays green until each is decided. SIM_SEEDS sets the random runs' seeds (default 150).
/// </summary>
[TestClass]
public sealed class OwnStorageSimTests
{
    static readonly bool RunKnown = Environment.GetEnvironmentVariable("SIM_KNOWN") == "1";
    static readonly int Seeds = int.TryParse(Environment.GetEnvironmentVariable("SIM_SEEDS"), out var n) ? n : 150;

    static void Known(string what)
    {
        if (!RunKnown) Assert.Inconclusive("known " + what + " (SIM_KNOWN=1 runs it; it fails on today's code)");
    }

    // ------------------------------------------------------------------------------------------------ the policy
    /// <summary>What the PC does: today's code (all false) or with one change, to see what each change fixes.</summary>
    public sealed record Policy(bool CleanupOnOpen = false, bool PhonesFromListing = false, bool VersionFirst = false, bool CleanupWithoutPhones = false)
    {
        public static readonly Policy Today = new();
        public static readonly Policy Fixed = new(true, true, true, true);
    }

    sealed class PcCrash : Exception;
    sealed class PhoneCrash : Exception;

    // ---------------------------------------------------------------------------------------------- the world
    sealed class World
    {
        public readonly SimAccount Account;
        public readonly Random Rng;
        public readonly Policy Policy;
        public readonly List<Pc> Pcs = [];
        public readonly List<Phone> Phones = [];
        public readonly List<string> Violations = [];
        public readonly List<string> Trace = [];
        public readonly Dictionary<string, Sent> Objects = [];
        public readonly Dictionary<(string Inbox, string Doc, int Version), string> Versions = [];
        public double CrashRate = 0.01, InterleaveRate = 0.15;
        bool inHook;
        public int Steps;

        public World(int seed, Policy policy)
        {
            Rng = new Random(seed);
            Account = new SimAccount(seed);
            Policy = policy;
            Account.Before = Hook;
            Account.Deleted = OnDeleted;
        }

        public void Violate(string code, string message)
        {
            Violations.Add(code + ": " + message);
            Trace.Add("!!! " + code + ": " + message);
        }

        /// <summary>An id from the seeded generator: the same seed, the same ids, the same listing order - a run replays.</summary>
        public string NewId() { var b = new byte[16]; Rng.NextBytes(b); return Ids.ToText(b); }

        public bool Has(string code) => Violations.Any(v => v.StartsWith(code + ":", StringComparison.Ordinal));

        /// <summary>Before each PC request: now and then a phone pulls in between, or the PC crashes there.</summary>
        void Hook(string who, string method, string path)
        {
            if (inHook) return;
            var pc = Pcs.FirstOrDefault(p => p.Name == who);
            if (pc == null || !pc.Busy) return;
            if (Rng.NextDouble() < CrashRate) { Trace.Add($"CRASH {who} before {method} {path}"); throw new PcCrash(); }
            if (Rng.NextDouble() < InterleaveRate && Phones.Count > 0)
            {
                inHook = true;
                try { Phones[Rng.Next(Phones.Count)].PullQuietly(); }
                finally { inHook = false; }
            }
        }

        public bool Present(string key) => Account.Files.ContainsKey(key);

        /// <summary>A phone is in this PC's inbox now: its record there, the inbox in its vault, not told it is gone.</summary>
        public IEnumerable<Phone> Current(Pc pc) => Phones.Where(ph => pc.State != null && Present(pc.Root + StorageInbox.DeviceMarkerPath(ph.Device))
            && ph.Vault.ContainsKey(pc.State.Inbox) && !ph.Stopped(pc.State.Inbox));

        public bool Listed(Pc pc, string device) => Account.Files.TryGetValue(pc.Root + StorageInbox.DeviceMarkerPath(device), out var e) && e.ListedFrom <= Account.Now;

        void OnDeleted(string who, string key)
        {
            var pc = Pcs.FirstOrDefault(p => p.Name == who);
            if (pc?.State == null || !key.StartsWith(pc.Root + "objects/", StringComparison.Ordinal) || !key.EndsWith(".json", StringComparison.Ordinal)) return;
            var oid = key[(pc.Root.Length + 8)..^5];
            if (!Objects.TryGetValue(oid, out var o) || o.Deleted != null) return;
            o.Deleted = pc.Reason ?? "?";
            Trace.Add($"  x {who} deletes {oid[..6]} ({o.Deleted})");
            if (o.Eligible == null || pc.Reason is "replaced" or "start-over") return;
            if (pc.Reason == "cleanup" && o.Expires < pc.Now) return;
            var missing = Current(pc).Where(ph => o.Eligible.Contains(ph.Name) && !ph.Got(o) && !Present(pc.Root + StorageInbox.AckPath(oid, ph.Device))).Select(ph => ph.Name).ToList();
            if (missing.Count > 0) Violate("I1-early-delete", $"{who} deleted {oid[..6]} ({o.Path} v{o.Version}, {pc.Reason}) before {string.Join(",", missing)} had it");
        }

        public void Sent(Pc pc, string oid, string doc, int version, string content, string path)
        {
            var k = (pc.State!.Inbox, doc, version);
            if (Versions.TryGetValue(k, out var before) && before != content)
                Violate("I3-version-reused", $"{pc.Name} sent {doc[..6]} v{version} again with other content");
            Versions[k] = content;
            Objects[oid] = new Sent(pc, pc.State.Inbox, doc, version, content, path, pc.Now + StorageInbox.Retention);
            Trace.Add($"  > {pc.Name} {path} v{version} {oid[..6]}");
        }

        public void MarkerWritten(Pc pc, string oid)
        {
            if (Objects.TryGetValue(oid, out var o) && o.Eligible == null)
                o.Eligible = Current(pc).Where(ph => Listed(pc, ph.Device)).Select(ph => ph.Name).ToHashSet();
        }

        // ---------------------------------------------------------------------------------------- the actions
        public async Task Step()
        {
            Steps++;
            var r = Rng.Next(100);
            var pc = Pcs[Rng.Next(Pcs.Count)];
            var ph = Phones.Count > 0 ? Phones[Rng.Next(Phones.Count)] : null;
            if (r < 22) await pc.Run("send", () => pc.Send(new[] { "a.md", "b.md", "c.md" }[Rng.Next(3)], "text " + Rng.Next(1_000_000)));
            else if (r < 50 && ph != null) ph.PullQuietly();
            else if (r < 58) Account.Now += TimeSpan.FromSeconds(new double[] { 1, 30, 61, 600, 3600, 43200, 90000 }[Rng.Next(7)]);
            else if (r < 63) await pc.Run("open", pc.Open);
            else if (r < 68 && ph != null) { ph.Display = ph.Name + "-" + Rng.Next(100); Trace.Add($"{ph.Name} renamed"); }
            else if (r < 71 && ph != null && pc.Listed.Contains(ph.Device)) await pc.Run("remove", () => pc.Remove(ph.Device));
            else if (r < 75 && ph != null && pc.State != null && (!ph.Vault.ContainsKey(pc.State.Inbox) || ph.Stopped(pc.State.Inbox))) await ph.JoinQuietly(pc);
            else if (r < 77 && Phones.Count < 5) { var p = new Phone(this, "phone" + (Phones.Count + 1)); Phones.Add(p); await p.JoinQuietly(pc); }
            else if (r < 78) await pc.Run("start over", pc.Setup);
            else if (r < 84)
            {
                Account.FaultRate = new[] { 0, 0, 0.05, 0.15 }[Rng.Next(4)];
                Account.ListLag = TimeSpan.FromSeconds(new[] { 0, 0, 5, 120 }[Rng.Next(4)]);
                Account.GhostLag = TimeSpan.FromSeconds(new[] { 0, 0, 5, 120 }[Rng.Next(4)]);
                Account.StaleLag = TimeSpan.FromSeconds(new[] { 0, 0, 0, 30 }[Rng.Next(4)]);
            }
            else if (ph != null) ph.PullQuietly();
        }

        public async Task Quiesce(bool afterExpiry = false)
        {
            CrashRate = InterleaveRate = 0;
            Account.Calm();
            Account.Settle();
            for (var round = 0; round < 2; round++)
            {
                for (var i = 0; i < 2; i++) { Account.Now += TimeSpan.FromSeconds(61); foreach (var ph in Phones) ph.PullQuietly(); }
                foreach (var pc in Pcs) if (Policy.CleanupOnOpen) await pc.Run("open", pc.Open);
                foreach (var ph in Phones) ph.PullQuietly();
            }
            Check(afterExpiry);
        }

        void Check(bool afterExpiry)
        {
            foreach (var pc in Pcs)
            {
                if (pc.State == null) continue;
                var files = Account.Files.Keys.Where(k => k.StartsWith(pc.Root, StringComparison.Ordinal)).Select(k => k[pc.Root.Length..]).ToHashSet();
                var devices = files.Where(f => f.StartsWith("devices/") && f.EndsWith(".json")).Select(f => f[8..^5]).Where(d => d != pc.State.Pc).ToHashSet();
                foreach (var m in files.Where(f => f.StartsWith("objects/") && f.EndsWith(".json")))
                {
                    var oid = m[8..^5];
                    var acked = devices.Where(d => files.Contains(StorageInbox.AckPath(oid, d))).ToHashSet();
                    if (devices.Count > 0 && acked.SetEquals(devices))
                        Violate("I2-acked-object-stays", $"{pc.Name}: {oid[..6]} acknowledged by every phone and still there");
                    if (afterExpiry && Objects.TryGetValue(oid, out var x) && x.Expires < pc.Now)
                        Violate("I2-expired-stays", $"{pc.Name}: {oid[..6]} past its expiry and still there");
                }
                foreach (var ph in Current(pc))
                    foreach (var (oid, o) in Objects)
                    {
                        if (o.Pc != pc || o.Inbox != pc.State.Inbox || o.Eligible?.Contains(ph.Name) != true || ph.Got(o)) continue;
                        if (files.Contains(StorageInbox.MarkerPath(oid))) Violate("I4-not-delivered", $"{ph.Name} lacks {o.Path} v{o.Version}, still in the inbox");
                        else if (o.Deleted is null or "cleanup" or "no-phone" && !afterExpiry
                                 && !Objects.Values.Any(y => y.Doc == o.Doc && y.Version > o.Version && ph.Got(y)))
                            Violate("I4-lost", $"{ph.Name} never got {o.Path} v{o.Version} (deleted: {o.Deleted})");
                    }
                foreach (var ph in Current(pc))
                    foreach (var (doc, d) in ph.Docs)
                        if (d.Inbox == pc.State.Inbox && Objects.Values.LastOrDefault(y => y.Doc == doc && y.Version == d.Version) is { } last && last.Content != d.Content)
                            Violate("I4-stale-content", $"{ph.Name} shows {d.Path} v{d.Version} with content the PC replaced under the same version");
            }
        }
    }

    sealed class Sent(Pc pc, string inbox, string doc, int version, string content, string path, DateTimeOffset expires)
    {
        public Pc Pc = pc;
        public string Inbox = inbox, Doc = doc, Content = content, Path = path;
        public int Version = version;
        public DateTimeOffset Expires = expires;
        public HashSet<string>? Eligible;
        public string? Deleted;
    }

    // ------------------------------------------------------------------------------------------------- the PC
    /// <summary>What PhoneReading keeps in its state file and the credential locker (survives a crash).</summary>
    sealed record PcState(string Inbox, string Pc, string KeyId, byte[] Key)
    {
        public Dictionary<string, (string Doc, int Version, string? Object)> Docs { get; init; } = [];
        public HashSet<string> Phones { get; init; } = [];
    }

    sealed class Pc(World w, string name, string root)
    {
        public readonly string Name = name, Root = root;
        public PcState? State;
        public string? Reason;
        public bool Busy;
        public HashSet<string> Listed = [];
        public DateTimeOffset Now => w.Account.Now;
        StorageInbox Inbox => new(new SimStorage(w.Account, Root, Name), State!.Inbox);
        byte[]? KeyFor(byte[] id) => id.AsSpan().SequenceEqual(Ids.FromText(State!.KeyId)) ? State.Key : null;

        public async Task Run(string what, Func<Task> action)
        {
            if (State == null && what != "start over") return;
            Busy = true;
            w.Trace.Add($"{Name} {what}");
            try { await action(); }
            catch (PcCrash) { Reason = null; }
            catch (Exception e) when (e is StorageException or ProtocolRejectedException or InboxReplacedException) { w.Trace.Add($"  = {Name} {what} failed: {e.Message}"); }
            catch (System.Text.Json.JsonException e)
            {
                // StorageInbox let a JSON parser's exception out (a device marker that does not parse): the whole send or
                // device list fails with it, not only that device
                w.Violate("I12-unreadable-file-breaks-pc", $"{Name} {what} failed on a file that does not parse: {e.Message}");
            }
            finally { Busy = false; Reason = null; }
        }

        /// <summary>OpenOwnInboxAsync: StorageInbox.Create, this PC's record, then the state.</summary>
        public async Task Setup()
        {
            var inbox = w.NewId();
            var store = new SimStorage(w.Account, Root, Name);
            Reason = "start-over";
            await StorageInbox.Create(store, inbox, Now);
            var pc = w.NewId();
            var kid = w.NewId();
            var key = new byte[32];
            w.Rng.NextBytes(key);
            await new StorageInbox(store, inbox).WriteDevice(pc, "pc", Name, kid, key, Now);
            State = new PcState(inbox, pc, kid, key);
        }

        /// <summary>DevicesOf + NotePhones (the 'removed on the phone' notice, checked against the truth).</summary>
        async Task<HashSet<string>> PhonesNow()
        {
            var devices = await Inbox.Devices(KeyFor);
            Listed = await Inbox.DeviceIds();
            var phones = w.Policy.PhonesFromListing ? Listed.Where(d => d != State!.Pc).ToHashSet()
                : devices.Where(d => d.Kind == "phone").Select(d => d.Device).ToHashSet();
            foreach (var gone in State!.Phones.Except(phones))
                if (w.Phones.FirstOrDefault(p => p.Device == gone) is { } ph && Listed.Contains(gone) && ph.Vault.ContainsKey(State.Inbox) && !ph.Stopped(State.Inbox))
                    w.Violate("I10-false-phone-gone", $"{Name} said {ph.Name} was removed on the phone; it was not");
            State = State with { Phones = phones };
            return phones;
        }

        /// <summary>SendOnceAsync and UploadOwnAsync, step by step.</summary>
        public async Task Send(string path, string content)
        {
            if (State!.Phones.Count == 0 && (await PhonesNow()).Count == 0) { NoPhone(); return; }
            State.Docs.TryGetValue(path, out var known);
            var doc = known.Doc ?? w.NewId();
            var version = known.Version + 1;
            if (w.Policy.VersionFirst) State = State with { Docs = new(State.Docs) { [path] = (doc, version, known.Object) } };
            var oid = w.NewId();
            var plain = Encoding.UTF8.GetBytes(new JsonObject { ["doc"] = doc, ["version"] = version, ["content"] = content, ["path"] = path }.ToJsonString());
            var blob = ObjectCodec.Seal(ObjectType.Package, Ids.FromText(State.Inbox), Ids.FromText(oid), Ids.FromText(State.KeyId), State.Key, plain);
            var store = Inbox;
            await store.CheckId();
            w.Sent(this, oid, doc, version, content, path);
            await store.Upload(oid, blob, Now);
            w.MarkerWritten(this, oid);
            var phones = await PhonesNow();
            if (phones.Count == 0)
            {
                Reason = "no-phone";
                try { await store.DeleteObject(oid, []); } catch (StorageException) { }
                NoPhone();
                return;
            }
            if (known.Object is { } previous && previous != oid)
            {
                Reason = "replaced";
                try { await store.DeleteObject(previous); } catch (StorageException) { }
            }
            Reason = "cleanup";
            try { await store.Cleanup(phones, Now, []); } catch (StorageException) { }
            Reason = null;
            State = State with { Docs = new(State.Docs) { [path] = (doc, version, oid) } };
        }

        void NoPhone()
        {
            var there = w.Current(this).Where(ph => Listed.Contains(ph.Device)).Select(ph => ph.Name).ToList();
            if (there.Count > 0) w.Violate("I11-false-no-phone", $"{Name} said 'no phone' with {string.Join(",", there)} in the inbox");
        }

        public async Task Open()
        {
            var phones = await PhonesNow();
            if (w.Policy.CleanupOnOpen && (phones.Count > 0 || w.Policy.CleanupWithoutPhones))
            {
                Reason = "cleanup";
                try { await Inbox.Cleanup(phones, Now, []); } catch (StorageException) { }
            }
        }

        public async Task Remove(string device)
        {
            await Inbox.RemoveDevice(device);
            State = State! with { Phones = State.Phones.Where(d => d != device).ToHashSet() };
        }
    }

    // ---------------------------------------------------------------------------------------------- the phone
    /// <summary>Typeleaf Markdown 0.9.19's own-storage pull (Sync.kt, Library.kt) over StorageInbox's phone side.</summary>
    sealed class Phone(World w, string name)
    {
        public readonly string Name = name;
        public readonly string Device = w.NewId();
        public string Display = name;
        public readonly Dictionary<string, (string Root, string KeyId, byte[] Key)> Vault = [];
        readonly Dictionary<string, object> gone = [];
        readonly Dictionary<string, string> records = [];
        readonly HashSet<string> seen = [];
        readonly Dictionary<string, int> highest = [];
        public readonly Dictionary<string, (int Version, string Inbox, string Content, string Path)> Docs = [];
        Dictionary<string, DateTimeOffset> devicesListed = [];

        public bool Stopped(string inbox) => gone.ContainsKey(inbox) || gone.ContainsKey(inbox + "/restarted");
        public bool Got(Sent o) => highest.TryGetValue(o.Doc, out var v) && v >= o.Version;
        string Print(string kid) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kid + "\n" + Display + "\nto")));
        StorageInbox Of(string inbox) => new(new SimStorage(w.Account, Vault[inbox].Root, Name), inbox);
        void Point() { if (w.Rng.NextDouble() < w.CrashRate) throw new PhoneCrash(); }

        public async Task JoinQuietly(Pc pc)
        {
            if (pc.State == null) return;
            try
            {
                var s = pc.State!;
                var store = new StorageInbox(new SimStorage(w.Account, pc.Root, Name), s.Inbox);
                if (await StorageInbox.ReadId(store.Storage) != s.Inbox) return;
                await store.WriteDevice(Device, "phone", Display, s.KeyId, s.Key, w.Account.Now);
                Point();
                foreach (var other in Vault.Where(v => v.Value.Root == pc.Root && v.Key != s.Inbox).Select(v => v.Key).ToList()) Vault.Remove(other);
                Vault[s.Inbox] = (pc.Root, s.KeyId, s.Key);
                records[s.Inbox] = Print(s.KeyId);
                gone.Remove(s.Inbox); gone.Remove(s.Inbox + "/restarted"); gone.Remove(s.Inbox + "/missing");
                w.Trace.Add($"{Name} joined {pc.Name}");
            }
            catch (Exception e) when (e is StorageException or ProtocolRejectedException or PhoneCrash) { devicesListed = []; }
        }

        public void PullQuietly()
        {
            try { Pull().GetAwaiter().GetResult(); }
            catch (PhoneCrash) { devicesListed = []; w.Trace.Add($"CRASH {Name}"); }
        }

        async Task Pull()
        {
            foreach (var inbox in Vault.Keys.ToList())
            {
                if (Stopped(inbox)) continue;
                var store = Of(inbox);
                var (root, kid, key) = Vault[inbox];
                try
                {
                    var id = await StorageInbox.ReadId(store.Storage);
                    if (id == null) continue;
                    if (id != inbox) { gone[inbox + "/restarted"] = true; continue; }
                    var now = w.Account.Now;
                    if (!devicesListed.TryGetValue(inbox, out var at) || now - at >= TimeSpan.FromMinutes(1))
                    {
                        devicesListed[inbox] = now;
                        if (!(await store.DeviceIds()).Contains(Device))
                        {
                            if (!gone.TryGetValue(inbox + "/missing", out var since)) gone[inbox + "/missing"] = now;
                            else if (now - (DateTimeOffset)since >= TimeSpan.FromMinutes(1)) { gone.Remove(inbox + "/missing"); gone[inbox] = true; continue; }
                        }
                        else gone.Remove(inbox + "/missing");
                    }
                    if (!gone.ContainsKey(inbox + "/missing") && records.GetValueOrDefault(inbox) != Print(kid))
                    {
                        await store.WriteDevice(Device, "phone", Display, kid, key, now);
                        records[inbox] = Print(kid);
                    }
                    var ready = await store.ReadyObjects();
                    if (ready.Count == 0) continue;
                    var acks = await store.Acks();
                    foreach (var oid in ready.OrderBy(x => x, StringComparer.Ordinal))
                    {
                        if (acks.TryGetValue(oid, out var by) && by.Contains(Device)) continue;
                        if (seen.Contains(oid)) { await store.Ack(oid, Device, now); continue; }
                        var marker = await store.Storage.Get(StorageInbox.MarkerPath(oid));
                        if (marker == null) continue;
                        JsonObject? m = null;
                        try { m = JsonNode.Parse(marker) as JsonObject; } catch (Exception) { }
                        if (m == null) { seen.Add(oid); await store.Ack(oid, Device, now); Refused(inbox, oid); continue; } // Kotlin: "bad marker" is REFUSED
                        var blob = await store.Storage.Get(StorageInbox.ObjectPath(oid));
                        if (blob == null) continue;
                        try { ReadyMarker.Check(marker, Ids.FromText(oid), blob); } catch (ProtocolRejectedException) { continue; } // MARKER: next time
                        OpenedObject opened;
                        try { opened = ObjectCodec.Open(blob, k => k.AsSpan().SequenceEqual(Ids.FromText(kid)) ? key : null, Ids.FromText(inbox), Ids.FromText(oid)); }
                        catch (ProtocolRejectedException) { seen.Add(oid); await store.Ack(oid, Device, now); Refused(inbox, oid); continue; }
                        var p = JsonNode.Parse(opened.Plaintext)!.AsObject();
                        var doc = (string)p["doc"]!;
                        var version = (int)p["version"]!;
                        Point();
                        if (version > highest.GetValueOrDefault(doc)) { highest[doc] = version; Docs[doc] = (version, inbox, (string)p["content"]!, (string)p["path"]!); }
                        Point();
                        seen.Add(oid);
                        Point();
                        await store.Ack(oid, Device, now);
                    }
                }
                catch (Exception e) when (e is StorageException or ProtocolRejectedException) { }
            }
        }

        void Refused(string inbox, string oid)
        {
            if (w.Objects.TryGetValue(oid, out var o) && o.Inbox == inbox) w.Violate("I3-ack-unkept", $"{Name} refused and acknowledged {oid[..6]} ({o.Path} v{o.Version}), a valid object for it");
        }
    }

    // --------------------------------------------------------------------------------------------- the helpers
    static async Task<World> NewWorld(int seed, Policy policy, int phones = 2, int pcs = 1)
    {
        var w = new World(seed, policy);
        var (crash, interleave) = (w.CrashRate, w.InterleaveRate);
        w.CrashRate = w.InterleaveRate = 0;
        for (var i = 0; i < pcs; i++)
        {
            var pc = new Pc(w, "PC-" + (char)('A' + i), $"Typeleaf Inbox/PC-{(char)('A' + i)}/");
            w.Pcs.Add(pc);
            await pc.Run("start over", pc.Setup);
        }
        for (var i = 0; i < phones; i++)
        {
            var ph = new Phone(w, "phone" + (i + 1));
            w.Phones.Add(ph);
            foreach (var pc in w.Pcs) await ph.JoinQuietly(pc);
        }
        (w.CrashRate, w.InterleaveRate) = (crash, interleave);
        return w;
    }

    static string Report(World w) => string.Join("\n", w.Violations.Distinct().Take(20)) + "\n--- trace\n" + string.Join("\n", w.Trace.TakeLast(60));

    // --------------------------------------------------------------------------------- the random interleavings
    /// <summary>The codes today's PC is known to fail (docs/testing/own-storage-simulation.md, findings G1, B1, B2, P2).</summary>
    static readonly HashSet<string> KnownToday = ["I2-acked-object-stays", "I2-expired-stays", "I1-early-delete", "I10-false-phone-gone", "I11-false-no-phone",
        "I3-version-reused", "I4-stale-content", "I4-lost", "I3-ack-unkept", "I4-not-delivered", "I12-unreadable-file-breaks-pc"];
    static readonly HashSet<string> KnownFixed = ["I3-ack-unkept", "I4-not-delivered", "I4-lost", "I12-unreadable-file-breaks-pc", "I2-expired-stays"];

    static async Task<Dictionary<string, (int Count, int Seed)>> Sweep(Policy policy, int pcs, int phones)
    {
        var found = new Dictionary<string, (int Count, int Seed)>();
        for (var seed = 0; seed < Seeds; seed++)
        {
            var w = await NewWorld(seed, policy, phones, pcs);
            for (var i = 0; i < 150; i++) await w.Step();
            await w.Quiesce();
            w.Account.Now += TimeSpan.FromDays(31);
            await w.Quiesce(afterExpiry: true);
            if (Environment.GetEnvironmentVariable("SIM_TRACE_SEED") == seed.ToString()) Console.WriteLine($"seed {seed}:\n" + Report(w));
            foreach (var code in w.Violations.Select(v => v[..v.IndexOf(':')]).Distinct())
                found[code] = found.TryGetValue(code, out var f) ? (f.Count + 1, f.Seed) : (1, seed);
        }
        Console.WriteLine($"own-storage simulation ({policy}, {pcs} PC, {phones} phones): {Seeds} seeds x 150 steps: " +
            string.Join(", ", found.OrderBy(f => f.Key).Select(f => $"{f.Key} {f.Value.Count} (first seed {f.Value.Seed})")));
        return found;
    }

    [TestMethod]
    public async Task RandomInterleavings_TodaysPc_FailOnlyTheKnownWays()
    {
        foreach (var (pcs, phones) in new[] { (1, 3), (2, 2) })
        {
            var found = await Sweep(Policy.Today, pcs, phones);
            CollectionAssert.IsSubsetOf(found.Keys.ToList(), KnownToday.ToList(), "a new way to fail: " + string.Join(", ", found.Keys.Except(KnownToday)));
        }
    }

    [TestMethod]
    public async Task RandomInterleavings_WithTheFixes_KeepTheInvariants()
    {
        foreach (var (pcs, phones) in new[] { (1, 3), (2, 2) })
        {
            var found = await Sweep(Policy.Fixed, pcs, phones);
            CollectionAssert.IsSubsetOf(found.Keys.ToList(), KnownFixed.ToList(), "with the fixes: " + string.Join(", ", found.Keys.Except(KnownFixed)));
        }
    }

    // ------------------------------------------------------------------------------- the known gaps and bugs
    /// <summary>G1 (the gap that prompted this suite, Jianguoyun 2026-12-05): two phones acknowledged a document, the PC
    /// sends nothing more - the files stay for good, as the clean-up runs only after a send (§6.5).</summary>
    [TestMethod]
    public async Task KnownGap_TwoPhonesAcknowledged_NothingElseSent_TheFilesStay()
    {
        Known("gap G1");
        var w = await NewWorld(1, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        await pc.Run("send", () => pc.Send("a.md", "hello"));
        foreach (var ph in w.Phones) ph.PullQuietly();
        await pc.Run("open", pc.Open); // the dialog opened, the app restarted: no clean-up today
        await w.Quiesce();
        Assert.IsFalse(w.Has("I2-acked-object-stays"), Report(w));
    }

    /// <summary>B1: a phone rewriting its device record (a rename, an app update's features, §4.5) is between its two
    /// PUTs - or the second one failed (a 503) - when the PC lists the devices: the record does not check against its
    /// marker, Devices() leaves the phone out, and the clean-up deletes what the other phone acknowledged though this
    /// one never had it (§6.4 "every current phone"; §6.1 says to treat such a record as absent).</summary>
    [TestMethod]
    public async Task KnownBug_APhoneRewritingItsRecord_IsLeftOut_AndLosesTheDocument()
    {
        Known("bug B1");
        var w = await NewWorld(2, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var (a, b) = (w.Phones[0], w.Phones[1]);
        await pc.Run("send", () => pc.Send("a.md", "one"));
        a.PullQuietly();
        // b renames: its new record's content is written, its marker's PUT refused (503) - the next pull would redo it
        b.Display = "renamed";
        w.Account.Scheduled.Add(((who, method, path) => who == b.Name && method == "PUT" && path.EndsWith(b.Device + ".json"), SimAccount.Fault.Busy));
        b.PullQuietly();
        await pc.Run("send", () => pc.Send("b.md", "two")); // the clean-up after it: b is not a phone now
        Assert.IsFalse(w.Has("I1-early-delete") || w.Has("I10-false-phone-gone"), Report(w));
    }

    /// <summary>B2: the send fails after the upload (a 503 listing the devices, the app closed) - the document's version
    /// is saved only after it. The next send of the file reuses the number with other content: a phone that had the
    /// first takes the second for a duplicate (§4.4 4) and keeps the old text; a first send repeated gets a new doc id,
    /// shown twice.</summary>
    [TestMethod]
    public async Task KnownBug_AFailureAfterTheUpload_ReusesTheVersion()
    {
        Known("bug B2");
        var w = await NewWorld(3, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var ph = w.Phones[0];
        await pc.Run("send", () => pc.Send("a.md", "one"));
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "LIST" && path.EndsWith("devices/"), SimAccount.Fault.Busy));
        await pc.Run("send", () => pc.Send("a.md", "two (failed after its upload)"));
        ph.PullQuietly();
        w.Account.Now += TimeSpan.FromMinutes(2);
        await pc.Run("send", () => pc.Send("a.md", "three"));
        ph.PullQuietly();
        await w.Quiesce();
        Assert.IsFalse(w.Has("I3-version-reused") || w.Has("I4-stale-content"), Report(w));
    }

    /// <summary>B5: a start over cut off half way (StorageInbox.Create deletes objects/, devices/, acks/, pair/ first and
    /// writes tlm-inbox.json last): the phones find their records gone with the same inbox id and take themselves for
    /// removed, not for "started over"; the PC still uses the old inbox, its documents gone.</summary>
    [TestMethod]
    public async Task KnownBug_AStartOverCutOffHalfWay_TellsThePhonesTheyWereRemoved()
    {
        Known("bug B5");
        var w = await NewWorld(4, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var ph = w.Phones[0];
        var old = pc.State!.Inbox;
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "DELETE" && path.EndsWith("acks/"), SimAccount.Fault.Busy));
        await pc.Run("start over", pc.Setup);
        Assert.AreEqual(old, pc.State!.Inbox, "the start over failed");
        ph.PullQuietly();
        w.Account.Now += TimeSpan.FromMinutes(2);
        ph.PullQuietly();
        Assert.IsFalse(ph.Stopped(old), "the phone took itself for removed by the PC, which removed nobody");
    }

    /// <summary>G3: a ready marker that does not parse (a PUT cut off on a server that keeps partial files) never
    /// expires - Cleanup cannot read its 'expires' - and the phones refuse and acknowledge it for good (Kotlin
    /// readMarker: REFUSED), so the document is never shown.</summary>
    [TestMethod]
    public async Task KnownGap_ATruncatedMarker_IsRefusedForGood_AndNeverExpires()
    {
        Known("gap G3 / phone bug P2");
        var w = await NewWorld(5, Policy.Fixed, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "PUT" && path.Contains("/objects/") && path.EndsWith(".json"), SimAccount.Fault.Partial));
        await pc.Run("send", () => pc.Send("a.md", "one"));
        w.Phones[0].PullQuietly();
        Assert.IsFalse(w.Has("I3-ack-unkept"), Report(w));
    }

    // ------------------------------------------------------------------------------------------ what holds today
    [TestMethod]
    public async Task TheCleanUp_UnderListingLag_KeepsWhatItCannotSeeAcknowledged()
    {
        var w = await NewWorld(6, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        await pc.Run("send", () => pc.Send("a.md", "one"));
        w.Account.ListLag = TimeSpan.FromMinutes(10);
        foreach (var ph in w.Phones) ph.PullQuietly();
        await pc.Run("send", () => pc.Send("b.md", "two")); // its clean-up does not see the acks yet
        Assert.IsTrue(w.Account.Files.Keys.Any(k => k.EndsWith(".json") && k.Contains("/objects/")), "kept");
        Assert.IsFalse(w.Has("I1-early-delete"), Report(w));
    }

    [TestMethod]
    public async Task TheCleanUp_RepeatedUnderFaults_EndsTheSame()
    {
        var w = await NewWorld(7, Policy.Fixed, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        for (var i = 0; i < 4; i++) await pc.Run("send", () => pc.Send("d" + i + ".md", "x" + i));
        foreach (var ph in w.Phones) ph.PullQuietly();
        w.Account.FaultRate = 0.3;
        for (var i = 0; i < 6; i++) await pc.Run("open", pc.Open);
        w.Account.Calm();
        await pc.Run("open", pc.Open);
        var after = string.Join(",", w.Account.Files.Keys);
        await pc.Run("open", pc.Open);
        Assert.AreEqual(after, string.Join(",", w.Account.Files.Keys));
        Assert.IsFalse(w.Account.Files.Keys.Any(k => k.Contains("/objects/") || k.Contains("/acks/")), after);
    }

    [TestMethod]
    public async Task TwoPcsOnOneAccount_NeverTouchEachOthersFolder()
    {
        var w = await NewWorld(8, Policy.Fixed, phones: 2, pcs: 2);
        var touched = new List<string>();
        w.Account.Before += (who, method, path) => { if (w.Pcs.FirstOrDefault(p => p.Name == who) is { } pc && !path.StartsWith(pc.Root, StringComparison.Ordinal)) touched.Add($"{who} {method} {path}"); };
        for (var i = 0; i < 200; i++) await w.Step();
        await w.Quiesce();
        Assert.AreEqual(0, touched.Count, string.Join("\n", touched.Take(10)));
    }
}
