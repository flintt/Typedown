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
/// The PC's gaps and bugs it found (G1, B1, B2, B5, B6, G3, G4, G5: docs/testing/own-storage-simulation.md §4) are
/// fixed (2026-12-05, branch feat/proto-v2-pc): their tests are plain tests now, and the PC below is the fixed code's
/// order (Policy.Today; Policy.Old keeps the former order for comparison). What is left known is the phone's (P2: a cut
/// off marker refused for good), skipped (Inconclusive) unless SIM_KNOWN=1. SIM_SEEDS sets the random runs' seeds
/// (default 150).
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
    /// <summary>What the PC does: the code as it is now (Today: clean-up also when the dialog opens and at the start, with
    /// no phone too; the phones waited for from the listing; the version saved before the upload; the documents' ids kept
    /// over a start over), or the order before the fixes (Old; the fixes inside StorageInbox - B5, B6, G3, G5 - apply to
    /// both).</summary>
    public sealed record Policy(bool CleanupOnOpen = false, bool PhonesFromListing = false, bool VersionFirst = false, bool CleanupWithoutPhones = false,
        bool KeepDocs = false)
    {
        public static readonly Policy Old = new();
        public static readonly Policy Today = new(true, true, true, true, true);
        public static readonly Policy Fixed = Today;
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
        /// <summary>The phone as it will be (P2 fixed: a marker that does not parse is skipped and tried again, as one not
        /// there); false: Typeleaf Markdown 0.9.19, which refuses and acknowledges it.</summary>
        public bool PhoneP2Fixed = true;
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
            if (o.Eligible == null || pc.Reason is "replaced" or "start-over" or "failed-send") return;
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
                // A start over cut off after its tlm-inbox.json (written first, B5): the folder holds an inbox this PC
                // does not have - it says so (Start over again) and touches nothing there meanwhile.
                if (Account.Files.TryGetValue(pc.Root + StorageInbox.InboxFile, out var id) && !System.Text.Encoding.UTF8.GetString(id.Data).Contains(pc.State.Inbox)) continue;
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
        /// <summary>The phones it removed (§6.3): when, and the "added" their record said - a record back with the same is
        /// removed again, one with another (paired again) kept.</summary>
        public Dictionary<string, StorageInbox.RemovedPhone> Removed { get; init; } = [];
    }

    sealed class Pc(World w, string name, string root)
    {
        public readonly string Name = name, Root = root;
        public PcState? State;
        public string? Reason;
        public bool Busy;
        public HashSet<string> Listed = [];
        public IReadOnlyList<StorageDevice> LastDevices = [];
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
            // CarriedDocs: the documents' ids and versions go on in the new inbox (G4), their objects stay with the old one.
            var docs = w.Policy.KeepDocs && State != null ? State.Docs.ToDictionary(d => d.Key, d => (d.Value.Doc, d.Value.Version, (string?)null)) : [];
            State = new PcState(inbox, pc, kid, key) { Docs = docs };
        }

        /// <summary>DevicesOf + NotePhones (the 'removed on the phone' notice, checked against the truth).</summary>
        async Task<HashSet<string>> PhonesNow()
        {
            var devices = await Inbox.Devices(KeyFor);
            Listed = await Inbox.DeviceIds();
            if (w.Policy.KeepDocs && State!.Removed.Count > 0)
            {
                // RemoveReturnedAsync: a removed phone's record back - paired again (another "added") kept, a rename that
                // crossed the removal (the same "added") removed again.
                var (again, rejoined) = await Inbox.RemoveAgain(State.Removed, Listed, KeyFor);
                foreach (var d in rejoined) State.Removed.Remove(d);
                Listed.ExceptWith(again);
                devices = devices.Where(d => !again.Contains(d.Device)).ToList();
            }
            LastDevices = devices;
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
            try { await store.Upload(oid, blob, Now); }
            catch (StorageException) when (w.Policy.KeepDocs)
            {
                // UploadOwnAsync: a send that failed deletes what it left (a cut-off marker no phone can read).
                Reason = "failed-send";
                try { await store.DeleteObject(oid, []); } catch (StorageException) { }
                throw;
            }
            w.MarkerWritten(this, oid);
            var phones = await PhonesNow();
            if (phones.Count == 0)
            {
                Reason = "no-phone";
                try { await store.DeleteObject(oid, []); } catch (StorageException) { }
                NoPhone();
                if (w.Policy.CleanupWithoutPhones)
                {
                    Reason = "cleanup";
                    try { await store.Cleanup(phones, Now, []); } catch (StorageException) { }
                }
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
            var then = LastDevices.FirstOrDefault(d => d.Device == device)?.Added;
            if (w.Policy.KeepDocs) await Inbox.CheckId();
            await Inbox.RemoveDevice(device);
            State = State! with { Phones = State.Phones.Where(d => d != device).ToHashSet() };
            if (w.Policy.KeepDocs) State.Removed[device] = new StorageInbox.RemovedPhone(Now, then);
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
        readonly Dictionary<string, DateTimeOffset> joinedAt = [];
        readonly HashSet<string> seen = [];
        readonly Dictionary<string, int> highest = [];
        public readonly Dictionary<string, (int Version, string Inbox, string Content, string Path)> Docs = [];
        Dictionary<string, DateTimeOffset> devicesListed = [];

        public bool Stopped(string inbox) => gone.ContainsKey(inbox) || gone.ContainsKey(inbox + "/restarted");
        /// <summary>Took itself for removed by the PC (its record gone twice a minute apart), not for an inbox started over.</summary>
        public bool Removed(string inbox) => gone.ContainsKey(inbox);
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
                joinedAt[s.Inbox] = w.Account.Now;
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
                        // A rewrite keeps the time it joined as "added" (§4.5, 2026-12-06).
                        await store.WriteDevice(Device, "phone", Display, kid, key, joinedAt.GetValueOrDefault(inbox, now));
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
                        if (m == null)
                        {
                            if (w.PhoneP2Fixed) continue; // as a marker not there yet: next time
                            seen.Add(oid); await store.Ack(oid, Device, now); Refused(inbox, oid); continue; // 0.9.19: "bad marker" is REFUSED (P2)
                        }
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
    /// <summary>The codes the PC before the fixes failed (docs/testing/own-storage-simulation.md: G1, B1, B2, B6, G3).</summary>
    static readonly HashSet<string> KnownOld = ["I2-acked-object-stays", "I2-expired-stays", "I1-early-delete", "I10-false-phone-gone", "I11-false-no-phone",
        "I3-version-reused", "I4-stale-content", "I4-lost", "I3-ack-unkept", "I4-not-delivered", "I12-unreadable-file-breaks-pc"];

    static async Task<Dictionary<string, (int Count, int Seed)>> Sweep(Policy policy, int pcs, int phones, bool phoneP2Fixed = true)
    {
        var found = new Dictionary<string, (int Count, int Seed)>();
        for (var seed = 0; seed < Seeds; seed++)
        {
            var w = await NewWorld(seed, policy, phones, pcs);
            w.PhoneP2Fixed = phoneP2Fixed;
            for (var i = 0; i < 150; i++) await w.Step();
            await w.Quiesce();
            w.Account.Now += TimeSpan.FromDays(31);
            await w.Quiesce(afterExpiry: true);
            if (Environment.GetEnvironmentVariable("SIM_TRACE_SEED") == seed.ToString()) Console.WriteLine($"seed {seed}:\n" + Report(w));
            foreach (var code in w.Violations.Select(v => v[..v.IndexOf(':')]).Distinct())
                found[code] = found.TryGetValue(code, out var f) ? (f.Count + 1, f.Seed) : (1, seed);
        }
        Console.WriteLine($"own-storage simulation ({policy}, phone P2 {(phoneP2Fixed ? "fixed" : "as 0.9.19")}, {pcs} PC, {phones} phones): {Seeds} seeds x 150 steps: " +
            (found.Count == 0 ? "no violation" : string.Join(", ", found.OrderBy(f => f.Key).Select(f => $"{f.Key} {f.Value.Count} (first seed {f.Value.Seed})"))));
        return found;
    }

    /// <summary>The PC as it is now, with the phone as it will be: no invariant broken in any seed.</summary>
    [TestMethod]
    public async Task RandomInterleavings_ThePc_KeepsTheInvariants()
    {
        foreach (var (pcs, phones) in new[] { (1, 3), (2, 2) })
        {
            var found = await Sweep(Policy.Today, pcs, phones);
            Assert.AreEqual(0, found.Count, "broken: " + string.Join(", ", found.Select(f => $"{f.Key} (seed {f.Value.Seed}, SIM_TRACE_SEED shows it)")));
        }
    }

    /// <summary>The PC as it is now with today's phone (0.9.19): only the phone's P2 codes (a cut-off marker refused and
    /// acknowledged: the document never shown, then deleted as acknowledged).</summary>
    [TestMethod]
    public async Task RandomInterleavings_WithTodaysPhone_FailOnlyThePhonesWay()
    {
        HashSet<string> phones2 = ["I3-ack-unkept", "I4-lost", "I4-not-delivered"];
        var found = await Sweep(Policy.Today, 1, 3, phoneP2Fixed: false);
        CollectionAssert.IsSubsetOf(found.Keys.ToList(), phones2.ToList(), "a PC failure: " + string.Join(", ", found.Keys.Except(phones2)));
    }

    /// <summary>The former order, for comparison (what the fixes in PhoneReading changed): fails only the known ways.</summary>
    [TestMethod]
    public async Task RandomInterleavings_TheFormerPc_FailedOnlyTheKnownWays()
    {
        var found = await Sweep(Policy.Old, 1, 3, phoneP2Fixed: false);
        CollectionAssert.IsSubsetOf(found.Keys.ToList(), KnownOld.ToList(), "a new way to fail: " + string.Join(", ", found.Keys.Except(KnownOld)));
    }

    // ---------------------------------------------------------------------------- the gaps and bugs found, fixed
    /// <summary>G1 (the gap that prompted this suite, Jianguoyun 2026-12-05): two phones acknowledged a document, the PC
    /// sends nothing more - the dialog opening (or the app's start, its 30-minute repeat) cleans up now (§6.5).</summary>
    [TestMethod]
    public async Task TwoPhonesAcknowledged_NothingElseSent_TheDialogCleansUp()
    {
        var w = await NewWorld(1, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        await pc.Run("send", () => pc.Send("a.md", "hello"));
        foreach (var ph in w.Phones) ph.PullQuietly();
        await pc.Run("open", pc.Open);
        Assert.IsFalse(w.Account.Files.Keys.Any(k => k.Contains("/objects/") || k.Contains("/acks/")), "gone at the dialog's opening: " + string.Join(", ", w.Account.Files.Keys));
        await w.Quiesce();
        Assert.IsFalse(w.Has("I2-acked-object-stays"), Report(w));
    }

    /// <summary>B1: a phone rewriting its device record (a rename, an app update's features, §4.5) is between its two
    /// PUTs - or the second one failed (a 503) - when the PC lists the devices: it is still a listed device, so the PC
    /// waits for it (§6.4: every listed device but the PC's own) and does not say it was removed.</summary>
    [TestMethod]
    public async Task APhoneRewritingItsRecord_IsStillWaitedFor()
    {
        var w = await NewWorld(2, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var (a, b) = (w.Phones[0], w.Phones[1]);
        await pc.Run("send", () => pc.Send("a.md", "one"));
        a.PullQuietly();
        b.Display = "renamed";
        w.Account.Scheduled.Add(((who, method, path) => who == b.Name && method == "PUT" && path.EndsWith(b.Device + ".json"), SimAccount.Fault.Busy));
        b.PullQuietly();
        await pc.Run("send", () => pc.Send("b.md", "two"));
        Assert.IsFalse(w.Has("I1-early-delete") || w.Has("I10-false-phone-gone"), Report(w));
    }

    /// <summary>B2: the send fails after the upload (a 503 listing the devices, the app closed): the version was saved
    /// before it, so the next send of the file takes the next number.</summary>
    [TestMethod]
    public async Task AFailureAfterTheUpload_DoesNotReuseTheVersion()
    {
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

    /// <summary>B5: a start over cut off half way: tlm-inbox.json is written first now, so the phones are told "started
    /// over" (pair again), never "removed".</summary>
    [TestMethod]
    public async Task AStartOverCutOffHalfWay_TellsThePhonesItStartedOver()
    {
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
        Assert.IsTrue(ph.Stopped(old), "the phone stops on the old inbox");
        Assert.IsFalse(ph.Removed(old), "told it was started over, not that it was removed");
        // The old PC's clean-up leaves the folder alone: it is another inbox's now.
        var files = string.Join(",", w.Account.Files.Keys.OrderBy(k => k));
        await pc.Run("open", pc.Open);
        Assert.AreEqual(files, string.Join(",", w.Account.Files.Keys.OrderBy(k => k)), "the PC of the old inbox touched the folder");
    }

    /// <summary>G3: a ready marker that does not parse (a PUT cut off on a server that keeps partial files, and the failed
    /// send's own deletion of it refused) goes at its file's time + 30 days; the phone as it will be skips it until then (P2), never acknowledging it.</summary>
    [TestMethod]
    public async Task ATruncatedMarker_ExpiresByItsFileTime()
    {
        var w = await NewWorld(5, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "PUT" && path.Contains("/objects/") && path.EndsWith(".json"), SimAccount.Fault.Partial));
        // ... and the failed send's own clean-up of it refused too (a 503): the leftover stays.
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "DELETE" && path.Contains("/objects/") && path.EndsWith(".json"), SimAccount.Fault.Busy));
        await pc.Run("send", () => pc.Send("a.md", "one"));
        w.Phones[0].PullQuietly();
        Assert.IsFalse(w.Has("I3-ack-unkept"), Report(w));
        await pc.Run("open", pc.Open);
        Assert.IsTrue(w.Account.Files.Keys.Any(k => k.Contains("/objects/") && k.EndsWith(".json")), "kept until it expires");
        w.Account.Now += TimeSpan.FromDays(31);
        await pc.Run("open", pc.Open);
        Assert.IsFalse(w.Account.Files.Keys.Any(k => k.Contains("/objects/")), "gone after 30 days: " + string.Join(", ", w.Account.Files.Keys));
    }

    /// <summary>P2 (the phone's, being fixed there): Typeleaf Markdown 0.9.19 refuses a cut-off marker and acknowledges
    /// it, so the document is never shown.</summary>
    [TestMethod]
    public async Task KnownPhoneBug_ATruncatedMarker_IsRefusedForGood()
    {
        Known("phone bug P2");
        var w = await NewWorld(5, Policy.Today, phones: 1);
        w.PhoneP2Fixed = false;
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "PUT" && path.Contains("/objects/") && path.EndsWith(".json"), SimAccount.Fault.Partial));
        await pc.Run("send", () => pc.Send("a.md", "one"));
        w.Phones[0].PullQuietly();
        Assert.IsFalse(w.Has("I3-ack-unkept"), Report(w));
    }

    /// <summary>G5: content whose marker is there but not listed yet (a send that stalled a day between the two, listing
    /// lag) is not taken for half written.</summary>
    [TestMethod]
    public async Task ContentWhoseMarkerIsNotListedYet_IsNotTakenForHalfWritten()
    {
        var w = await NewWorld(9, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        w.Account.ListLag = TimeSpan.FromDays(2);
        await pc.Run("send", () => pc.Send("a.md", "one"));
        var tlm = w.Account.Files.Keys.Single(k => k.Contains("/objects/") && k.EndsWith(".tlm"));
        w.Account.Now += TimeSpan.FromDays(1.5);
        foreach (var key in w.Account.Files.Keys.Where(k => k == tlm).ToList()) w.Account.Files[key].ListedFrom = w.Account.Now - TimeSpan.FromDays(1.5);
        await pc.Run("open", pc.Open);
        Assert.IsTrue(w.Account.Files.ContainsKey(tlm), "the content of a ready object was deleted as half written");
    }

    /// <summary>§6.3 (the race left once the phone was fixed): a phone renames itself in the moment the PC removes it -
    /// its GET found its marker, its PUT of the new record (with the "added" it had) came after the removal. The PC
    /// removes it again at its next look, and the phone, finding itself missing twice a minute apart, stops.</summary>
    [TestMethod]
    public async Task ARenameCrossingTheRemoval_IsRemovedAgain_AndThePhoneStops()
    {
        var w = await NewWorld(11, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var (a, b) = (w.Phones[0], w.Phones[1]);
        var inbox = pc.State!.Inbox;
        await pc.Run("open", pc.Open);
        var added = pc.LastDevices.Single(d => d.Device == b.Device).Added;
        w.Account.Now += TimeSpan.FromMinutes(5);
        await pc.Run("remove", () => pc.Remove(b.Device));
        // The rename's PUT lands after the removal: b's record is back, its "added" as it was.
        await new StorageInbox(new SimStorage(w.Account, pc.Root, b.Name), inbox).WriteDevice(b.Device, "phone", "b renamed", pc.State.KeyId, pc.State.Key,
            DateTimeOffset.Parse(added, System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsTrue(w.Present(pc.Root + StorageInbox.DeviceMarkerPath(b.Device)), "the record came back");
        await pc.Run("open", pc.Open);
        Assert.IsFalse(w.Present(pc.Root + StorageInbox.DeviceMarkerPath(b.Device)), "the returned record is removed again");
        Assert.IsFalse(pc.State!.Phones.Contains(b.Device));
        b.PullQuietly();
        w.Account.Now += TimeSpan.FromMinutes(2);
        b.PullQuietly();
        Assert.IsTrue(b.Removed(inbox), "the phone finds itself removed and stops");
        a.PullQuietly();
        Assert.IsFalse(a.Removed(inbox));
    }

    /// <summary>§6.3, the end-to-end check's BUG1: a removed phone that pairs again is kept, however it does - long after
    /// the QR code was shown (no dialog watching any more), or just as the QR code is shown again (the new watcher's first
    /// look already has it): its record says another "added".</summary>
    [DataTestMethod]
    [DataRow(30.0)]   // completes half an hour after the QR code was shown
    [DataRow(0.05)]   // three seconds: as the QR code is shown again
    public async Task ARemovedPhonePairingAgain_IsKept_HoweverLate(double minutes)
    {
        var w = await NewWorld(13, Policy.Today, phones: 2);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        var b = w.Phones[1];
        var inbox = pc.State!.Inbox;
        await pc.Run("open", pc.Open);
        await pc.Run("remove", () => pc.Remove(b.Device));
        b.PullQuietly();
        w.Account.Now += TimeSpan.FromMinutes(2);
        b.PullQuietly();
        Assert.IsTrue(b.Removed(inbox));
        w.Account.Now += TimeSpan.FromMinutes(minutes);
        await b.JoinQuietly(pc);
        await pc.Run("open", pc.Open);
        await pc.Run("open", pc.Open);
        Assert.IsTrue(w.Present(pc.Root + StorageInbox.DeviceMarkerPath(b.Device)), "a phone that paired again is not removed again");
        Assert.IsTrue(pc.State!.Phones.Contains(b.Device), "it is a phone of the inbox");
        Assert.IsFalse(pc.State.Removed.ContainsKey(b.Device), "off the removed list");
        // A rename afterwards (its "added" kept) does not take it out again.
        b.Display = "b renamed";
        w.Account.Now += TimeSpan.FromMinutes(2);
        b.PullQuietly();
        await pc.Run("open", pc.Open);
        Assert.IsTrue(w.Present(pc.Root + StorageInbox.DeviceMarkerPath(b.Device)));
    }

    /// <summary>A send whose marker PUT is cut off (the content written): the PC deletes what it left, so no marker no
    /// phone can read sits in the folder for 30 days.</summary>
    [TestMethod]
    public async Task AFailedSend_LeavesNothingBehind()
    {
        var w = await NewWorld(12, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        w.Account.Scheduled.Add(((who, method, path) => who == pc.Name && method == "PUT" && path.Contains("/objects/") && path.EndsWith(".json"), SimAccount.Fault.Partial));
        await pc.Run("send", () => pc.Send("a.md", "one"));
        Assert.IsFalse(w.Account.Files.Keys.Any(k => k.Contains("/objects/")), "left: " + string.Join(", ", w.Account.Files.Keys.Where(k => k.Contains("/objects/"))));
        await pc.Run("send", () => pc.Send("a.md", "two"));
        w.Phones[0].PullQuietly();
        Assert.IsTrue(w.Phones[0].Docs.Values.Any(d => d.Content == "two"), "the next send goes through");
    }

    /// <summary>G4: after a start over the documents' ids and versions go on, so a phone paired again takes the next
    /// version as the same document.</summary>
    [TestMethod]
    public async Task AStartOver_KeepsTheDocumentsIdsAndVersions()
    {
        var w = await NewWorld(10, Policy.Today, phones: 1);
        w.CrashRate = w.InterleaveRate = 0;
        var pc = w.Pcs[0];
        await pc.Run("send", () => pc.Send("a.md", "one"));
        var before = pc.State!.Docs["a.md"];
        await pc.Run("start over", pc.Setup);
        var after = pc.State!.Docs["a.md"];
        Assert.AreEqual(before.Doc, after.Doc);
        Assert.AreEqual(before.Version, after.Version);
        Assert.IsNull(after.Object, "its object stays with the old inbox");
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
