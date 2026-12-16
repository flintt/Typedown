using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Typedown.Storage;

namespace Typedown.MobileProtocol;

/// <summary>A device of an inbox on own storage, from its sealed record (protocol §4.3, §6.3); its "features" (§4.5, the
/// second revision: what its reader honours, "to" - it skips what is not for it) and the SHA-256 of the record the
/// marker names (a record read again only when that changes).</summary>
public sealed record StorageDevice(string Device, string Kind, string Name, string Added, IReadOnlySet<string>? Features = null, string? RecordSha = null);

/// <summary>What one clean-up removed (protocol §6.5); <paramref name="Left"/> objects still waiting (for a phone, or
/// their expiry); <paramref name="NotOurs"/>: the folder holds another inbox now, nothing was touched.</summary>
/// <param name="Seen">What the round found (the objects, their acks, the devices), as one string: the same in two
/// rounds - nothing changed between them (CleanupBackoff).</param>
public sealed record CleanupResult(int Objects, int Partial, int Acks, int Slots, int Left = 0, bool NotOurs = false, string Seen = "")
{
    /// <summary>The round deleted something (an object, a half-written one, an ack, a pairing slot).</summary>
    public bool Removed => Objects + Partial + Acks + Slots > 0;
}

/// <summary>
/// How long the PC waits before the next clean-up round while objects wait on own storage (network measurement,
/// 2026-12-06: a round is five requests or more, every 30 minutes for as long as a phone does not read): 30 minutes,
/// then - each round that found the same as the one before and removed nothing - 1 h, 2 h, 4 h, 6 h at most. Back to
/// 30 minutes after a send, when the dialog opens, or a round that removed something or saw anything new (an ack, a
/// phone). Expired objects still go, at the round after their expiry.
/// </summary>
public static class CleanupBackoff
{
    public static readonly TimeSpan First = TimeSpan.FromMinutes(30);
    static readonly TimeSpan[] Steps = { First, TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), TimeSpan.FromHours(6) };

    /// <summary>The wait after a round: [current] the wait before it; [changed] it removed something or saw something
    /// new (or it was not the loop's own round: a send, the dialog).</summary>
    public static TimeSpan Next(TimeSpan current, bool changed)
    {
        if (changed) return First;
        foreach (var step in Steps)
            if (step > current) return step;
        return Steps[^1];
    }

    /// <summary>Whether a round saw anything other than the one before (null: no round before).</summary>
    public static bool Changed(CleanupResult round, string? before) => round.Removed || before == null || round.Seen != before;
}

/// <summary>
/// An inbox in a folder of the user's WebDAV or S3 (protocol §6): the relay's operations as PhoneReading uses them -
/// devices, uploading an object with its ready marker, deleting one, removing a phone - plus what the relay's server
/// does by itself there and nobody does here: deleting what every phone has, and cleaning up (the PC, after each send).
/// The phone's side (acks, reading) is here too, for the tests and the stand-in.
/// </summary>
public sealed partial class StorageInbox(StorageClient storage, string inbox)
{
    public StorageClient Storage { get; } = storage;
    public string Id { get; } = inbox;

    public const string InboxFile = "tlm-inbox.json";
    /// <summary>How long an object no phone acknowledged stays (protocol §6.5): no quota on one's own storage.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    static readonly TimeSpan PartialAge = TimeSpan.FromDays(1), SlotAge = TimeSpan.FromMinutes(10);

    [GeneratedRegex("^([a-z2-7]{26})\\.(tlm|json)$")] private static partial Regex FileName();
    [GeneratedRegex("^([a-z2-7]{26})\\.([a-z2-7]{26})\\.json$")] private static partial Regex AckName();

    public static string ObjectPath(string id) => $"objects/{id}.tlm";
    public static string MarkerPath(string id) => $"objects/{id}.json";
    public static string DevicePath(string id) => $"devices/{id}.tlm";
    public static string DeviceMarkerPath(string id) => $"devices/{id}.json";
    public static string AckPath(string objectId, string device) => $"acks/{objectId}.{device}.json";

    /// <summary>
    /// The folder an inbox is suggested in, one per PC and install: "&lt;brand&gt; Inbox/&lt;PC name&gt;/", the PC's name
    /// kept to letters, digits, spaces, "-", "_" and "."; <paramref name="install"/> ("exe", "test"; null for the Store's
    /// package) added in brackets, as two installs of one app on a PC keep their own credentials too (the user,
    /// 2026-12-04: two PCs, or Typeleaf and Typedown, or the exe and the MSIX, on one account must not take each other's
    /// inbox - the second one's setup replaced the first's, and its phones stopped receiving).
    /// </summary>
    public static string DefaultFolder(string brand, string? machine, string? install = null)
    {
        var name = new string((machine ?? "").Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '_' or '.' ? ch : '-').ToArray()).Trim(' ', '.', '-');
        if (name.Length > 40) name = name[..40].TrimEnd(' ', '.', '-');
        if (name.Length == 0) name = "PC";
        if (!string.IsNullOrWhiteSpace(install)) name += $" ({install.Trim()})";
        return $"{brand} Inbox/{name}/";
    }

    /// <summary>The inbox id tlm-inbox.json names, or null when the folder has none (protocol §6).</summary>
    public static async Task<string?> ReadId(StorageClient storage, CancellationToken ct = default)
    {
        var raw = await storage.Get(InboxFile, ct);
        if (raw == null) return null;
        JsonObject o;
        try { o = CanonicalJson.ParseObject(raw); }
        catch (Exception) { throw new ProtocolRejectedException("tlm-inbox.json is not the protocol's"); }
        if (!(o["v"] is JsonValue v && v.TryGetValue<int>(out var version))) throw new ProtocolRejectedException("tlm-inbox.json is not the protocol's");
        if (version != 1) throw new ProtocolRejectedException("inbox file version: update the app");
        var id = o["inbox"] is JsonValue i && i.TryGetValue<string>(out var text) ? text : throw new ProtocolRejectedException("tlm-inbox.json names no inbox");
        Ids.FromText(id);
        return id;
    }

    /// <summary>
    /// A new inbox in the folder (the first one, or a start over): tlm-inbox.json written with the new id FIRST, then
    /// whatever an earlier inbox left there - objects, devices, acks, pairing slots - deleted. In that order a start over
    /// cut off half way (a 503, the PC closed) still tells the phones "started over, pair again" (another inbox id), not
    /// "removed" (their records gone under the same id) - the own-storage simulation's B5; and the old inbox's PC, which
    /// checks the id before it cleans up, leaves the folder alone from the first request on.
    /// </summary>
    public static async Task<StorageInbox> Create(StorageClient storage, string inbox, DateTimeOffset now, CancellationToken ct = default)
    {
        await storage.EnsureFolder("", ct);
        await storage.Put(InboxFile, CanonicalJson.Serialize(new JsonObject { ["v"] = 1, ["inbox"] = inbox, ["created"] = PackageWriter.Time(now) }), ct);
        foreach (var folder in new[] { "objects/", "devices/", "acks/", "pair/" })
            await storage.DeleteFolder(folder, ct);
        // acks/ made now (WebDAV): a phone's first acknowledgement is one PUT, not a 409, MKCOLs and the PUT again.
        try { await storage.CreateFolder("acks/", ct); }
        catch (StorageException) { }
        return new StorageInbox(storage, inbox);
    }

    /// <summary>Throws unless the folder's tlm-inbox.json still names this inbox (it was started over elsewhere).</summary>
    public async Task CheckId(CancellationToken ct = default)
    {
        var id = await ReadId(Storage, ct);
        if (id != Id) throw new InboxReplacedException(id);
    }

    /// <summary>This object and its ready marker: the content first, the marker last (protocol §6.1).</summary>
    public Task Upload(string objectId, byte[] blob, DateTimeOffset now, CancellationToken ct = default) => Upload(objectId, blob, now, null, ct);

    /// <summary>For these phones only (the marker's "to", protocol §4.6; none - every phone): write it only when every
    /// phone of the inbox reads "to" (their records' features), as one that does not takes it anyway.</summary>
    public async Task Upload(string objectId, byte[] blob, DateTimeOffset now, IEnumerable<string>? to, CancellationToken ct = default)
    {
        await Storage.Put(ObjectPath(objectId), blob, ct);
        await Storage.Put(MarkerPath(objectId), ReadyMarker.Create(Ids.FromText(objectId), blob, PackageWriter.Time(now), PackageWriter.Time(now + Retention), to), ct);
    }

    /// <summary>A device's record (protocol §6.3): sealed with the content key, its object id the device id.</summary>
    public Task WriteDevice(string device, string kind, string name, string keyId, byte[] key, DateTimeOffset now, CancellationToken ct = default) =>
        WriteDevice(device, kind, name, keyId, key, now, null, ct);

    /// <param name="features">What its reader honours (protocol §4.5): a phone's; none for the PC's own.</param>
    public async Task WriteDevice(string device, string kind, string name, string keyId, byte[] key, DateTimeOffset now, IEnumerable<string>? features, CancellationToken ct = default)
    {
        var body = DeviceRecord.Body(device, kind, name, PackageWriter.Time(now), features);
        var blob = ObjectCodec.Seal(ObjectType.Device, Ids.FromText(Id), Ids.FromText(device), Ids.FromText(keyId), key, body);
        await Storage.Put(DevicePath(device), blob, ct);
        await Storage.Put(DeviceMarkerPath(device), ReadyMarker.Create(Ids.FromText(device), blob, PackageWriter.Time(now), PackageWriter.Time(now.AddYears(10))), ct);
    }

    /// <summary>The ids of the devices with a ready record, by the listing alone (no download): the watcher's look.</summary>
    public async Task<HashSet<string>> DeviceIds(CancellationToken ct = default) =>
        (await Storage.List("devices/", ct)).Select(e => FileName().Match(e.Name)).Where(m => m.Success && m.Groups[2].Value == "json")
            .Select(m => m.Groups[1].Value).ToHashSet();

    /// <summary>
    /// The devices whose records open with a key of this inbox; any that do not (half written, another key, altered) left
    /// out. <paramref name="known"/>: what an earlier look read, by device - a record whose marker names the same SHA-256
    /// is not downloaded again (a request less a device, protocol §6.5 "requests are few").
    /// </summary>
    /// <param name="unreadable">Filled with the listed devices whose record does not open or check now (being rewritten,
    /// another key, cut off): still devices of the inbox - the PC waits for them (§6.4) - only not shown by their records.</param>
    public async Task<IReadOnlyList<StorageDevice>> Devices(Func<byte[], byte[]?> keyFor, CancellationToken ct = default,
        IReadOnlyDictionary<string, StorageDevice>? known = null, ICollection<string>? unreadable = null)
    {
        var list = new List<StorageDevice>();
        foreach (var id in await DeviceIds(ct))
        {
            try
            {
                var marker = await Storage.Get(DeviceMarkerPath(id), ct);
                if (marker == null) { unreadable?.Add(id); continue; }
                var sha = TryParse(marker)?["sha256"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
                if (sha != null && known != null && known.TryGetValue(id, out var before) && before.RecordSha == sha)
                {
                    list.Add(before);
                    continue;
                }
                var blob = await Storage.Get(DevicePath(id), ct);
                if (blob == null) { unreadable?.Add(id); continue; }
                ReadyMarker.Check(marker, Ids.FromText(id), blob);
                var r = DeviceRecord.Read(blob, keyFor, Ids.FromText(Id), id);
                list.Add(new StorageDevice(id, r.Kind, r.Name, r.Added, r.Features, sha));
            }
            catch (ProtocolRejectedException) { unreadable?.Add(id); }
        }
        return list;
    }

    /// <summary>The acks there are: object id to the devices that wrote one.</summary>
    public async Task<Dictionary<string, HashSet<string>>> Acks(CancellationToken ct = default)
    {
        var acks = new Dictionary<string, HashSet<string>>();
        foreach (var e in await Storage.List("acks/", ct))
        {
            var m = AckName().Match(e.Name);
            if (!m.Success) continue;
            if (!acks.TryGetValue(m.Groups[1].Value, out var set)) acks[m.Groups[1].Value] = set = [];
            set.Add(m.Groups[2].Value);
        }
        return acks;
    }

    /// <summary>An object deleted: its marker first (readers stop seeing it), the content, then its acks (protocol §6.4).</summary>
    public async Task DeleteObject(string objectId, IEnumerable<string>? ackedBy = null, CancellationToken ct = default)
    {
        await Storage.Delete(MarkerPath(objectId), ct);
        await Storage.Delete(ObjectPath(objectId), ct);
        var devices = ackedBy ?? ((await Acks(ct)).TryGetValue(objectId, out var set) ? set : []);
        foreach (var d in devices) await Storage.Delete(AckPath(objectId, d), ct);
    }

    /// <summary>A phone removed (protocol §6.3): its record and its acks gone, so nothing waits for it any more. It keeps
    /// what it has - the credentials and the key - so this does not cut it off; only a start over does.</summary>
    public async Task RemoveDevice(string device, CancellationToken ct = default)
    {
        await Storage.Delete(DeviceMarkerPath(device), ct);
        await Storage.Delete(DevicePath(device), ct);
        foreach (var (obj, by) in await Acks(ct))
            if (by.Contains(device)) await Storage.Delete(AckPath(obj, device), ct);
    }

    /// <summary>How long the PC remembers a phone it removed (§6.3): its record deleted again if it comes back meanwhile.</summary>
    public static readonly TimeSpan RemovedKept = TimeSpan.FromDays(180);

    /// <summary>A phone this PC removed (§6.3): when, and the "added" its record said then (null if not known).</summary>
    public sealed record RemovedPhone(DateTimeOffset At, string? Added);

    /// <summary>
    /// The phones this PC removed whose records are back in devices/ (protocol §6.3, 2026-12-05/06), decided by the record
    /// itself: one that opens and says it was added after the removal - another "added" than the one it had, or (that not
    /// known) later than the removal - paired again (Rejoined: the caller takes it off its list); any other (a rename
    /// that crossed the removal keeps its "added", §4.5; a record that does not open) is removed again (Again), so the
    /// phone finds itself missing and stops. Only while the folder's tlm-inbox.json still names this inbox: a folder
    /// another PC or install took over holds its own phones, perhaps the same one.
    /// </summary>
    public async Task<(IReadOnlyList<string> Again, IReadOnlyList<string> Rejoined)> RemoveAgain(IReadOnlyDictionary<string, RemovedPhone> removed,
        IEnumerable<string> listed, Func<byte[], byte[]?> keyFor, CancellationToken ct = default)
    {
        var again = new List<string>();
        var rejoined = new List<string>();
        var returned = listed.Where(removed.ContainsKey).Distinct().ToList();
        if (returned.Count == 0 || await ReadId(Storage, ct) != Id) return (again, rejoined);
        foreach (var id in returned)
        {
            string? added = null;
            try
            {
                var marker = await Storage.Get(DeviceMarkerPath(id), ct);
                var blob = await Storage.Get(DevicePath(id), ct);
                if (marker != null && blob != null)
                {
                    ReadyMarker.Check(marker, Ids.FromText(id), blob);
                    added = DeviceRecord.Read(blob, keyFor, Ids.FromText(Id), id).Added;
                }
            }
            catch (ProtocolRejectedException) { }
            catch (StorageException) { continue; }
            if (PairedAgain(removed[id], added)) { rejoined.Add(id); continue; }
            try { await RemoveDevice(id, ct); again.Add(id); }
            catch (StorageException) { }
        }
        return (again, rejoined);
    }

    /// <summary>A removed phone's record says it paired again: another "added" than the one it had when removed, or -
    /// that not known - one later than the removal.</summary>
    public static bool PairedAgain(RemovedPhone removed, string? added)
    {
        if (string.IsNullOrEmpty(added)) return false;
        if (removed.Added != null) return added != removed.Added;
        return DateTimeOffset.TryParse(added, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var t) && t > removed.At;
    }

    /// <summary>
    /// The PC's clean-up (protocol §6.5: after a send, when the Phone reading dialog opens, a minute after the app starts
    /// and every 30 minutes while objects wait): first tlm-inbox.json checked - a folder that holds another inbox now is
    /// not touched (NotOurs). Then objects every phone waited for acknowledged (<paramref name="phones"/>: every listed
    /// device but this PC's own, its record readable or not; those for some phones only: every one of them still here, or
    /// none of them left, §4.6) or past their expiry (a marker that does not parse: its file's time + 30 days), content
    /// left without a marker for a day (its marker looked for first: a send that stalled between the two), acks of objects
    /// or devices no longer there, pairing slots older than 10 minutes (but <paramref name="keepSlots"/>, this PC's own
    /// under way). With no phone at all only the expired and the leftovers go. A failure of one deletion is left for the
    /// next time.
    /// </summary>
    public async Task<CleanupResult> Cleanup(IReadOnlyCollection<string> phones, DateTimeOffset now, IReadOnlyCollection<string>? keepSlots = null,
        CancellationToken ct = default)
    {
        if (await ReadId(Storage, ct) != Id) return new CleanupResult(0, 0, 0, 0, NotOurs: true);
        int objects = 0, partial = 0, ackCount = 0, slots = 0;
        var entries = await Storage.List("objects/", ct);
        var markers = new HashSet<string>();
        var markerEntries = new Dictionary<string, StorageEntry>();
        var deleted = new HashSet<string>();
        var contents = new Dictionary<string, StorageEntry>();
        foreach (var e in entries)
        {
            var m = FileName().Match(e.Name);
            if (!m.Success) continue;
            if (m.Groups[2].Value == "json") { markers.Add(m.Groups[1].Value); markerEntries[m.Groups[1].Value] = e; }
            else contents[m.Groups[1].Value] = e;
        }
        var acks = await Acks(ct);
        var devices = await DeviceIds(ct);
        foreach (var id in markers)
        {
            acks.TryGetValue(id, out var by);
            var done = phones.Count > 0 && by != null && phones.All(by.Contains);
            if (!done)
            {
                var marker = await Try(() => Storage.Get(MarkerPath(id), ct));
                var parsed = marker == null ? null : TryParse(marker);
                // For some phones only (protocol §4.6): done when those still here have it, or none of them is left.
                List<string>? to = null;
                try { to = parsed == null ? null : Recipients.OfMarker(parsed); }
                catch (ProtocolRejectedException) { }
                if (to is { Count: > 0 }) done = Recipients.MayDelete(to, phones, (IEnumerable<string>?)by ?? []);
                var expires = parsed?["expires"] is System.Text.Json.Nodes.JsonValue e && e.TryGetValue<string>(out var et) ? et : null;
                done = done || expires != null && DateTimeOffset.TryParse(expires, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var until) && until < now;
                // A marker that does not parse (cut off on a server that keeps partial files) never says when it expires:
                // its file's time and the PC's retention instead (G3).
                if (!done && marker != null && parsed == null && markerEntries[id].Modified is { } written && written + Retention < now) done = true;
            }
            if (done && await Try(async () => { await DeleteObject(id, by ?? [], ct); return true; }))
            {
                objects++;
                acks.Remove(id);
                contents.Remove(id);
                deleted.Add(id);
            }
        }
        var gone = new HashSet<string>();
        foreach (var (id, e) in contents)
        {
            if (markers.Contains(id) || e.Modified is not { } t || now - t <= PartialAge) continue;
            // Its marker may be there and not listed yet (a send that stalled a day between the two, a listing that lags):
            // looked for first, so a ready object's content is never taken for half written (G5).
            try { if (await Storage.Get(MarkerPath(id), ct) != null) continue; }
            catch (StorageException) { continue; }
            if (await Try(async () => { await Storage.Delete(ObjectPath(id), ct); return true; })) { partial++; gone.Add(id); }
        }
        // Acks of what went just now (half written, its marker deleted before) go in the same round.
        var present = markers.Union(contents.Keys).Except(gone).ToHashSet();
        foreach (var (obj, by) in acks)
            foreach (var d in by)
                if ((!present.Contains(obj) || !devices.Contains(d)) && await Try(async () => { await Storage.Delete(AckPath(obj, d), ct); return true; }))
                    ackCount++;
        foreach (var slot in await Storage.List("pair/", ct))
        {
            if (!slot.IsFolder || keepSlots?.Contains(slot.Name) == true) continue;
            var files = await Storage.List($"pair/{slot.Name}/", ct);
            var newest = files.Select(f => f.Modified).Append(files.Count == 0 ? slot.Modified : null).Max();
            if ((newest == null || now - newest > SlotAge) && await Try(async () => { await Storage.DeleteFolder($"pair/{slot.Name}/", ct); return true; }))
                slots++;
        }
        // What this round saw (CleanupBackoff): the objects left, their acks and the devices.
        var seen = string.Join(";", markers.Except(deleted).Order(StringComparer.Ordinal)) + "|"
            + string.Join(";", acks.SelectMany(a => a.Value.Select(d => a.Key + "." + d)).Order(StringComparer.Ordinal)) + "|"
            + string.Join(";", devices.Order(StringComparer.Ordinal));
        return new CleanupResult(objects, partial, ackCount, slots, markers.Count - objects, Seen: seen);
    }

    static JsonObject? TryParse(byte[] raw)
    {
        try { return CanonicalJson.ParseObject(raw); } catch (Exception) { return null; }
    }

    static async Task<T?> Try<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (StorageException) { return default; }
    }

    // --------------------------------------------------------------------------------------- the phone's side (§6.2)

    /// <summary>The ids of the objects with a ready marker.</summary>
    public async Task<IReadOnlyList<string>> ReadyObjects(CancellationToken ct = default) =>
        (await Storage.List("objects/", ct)).Select(e => FileName().Match(e.Name)).Where(m => m.Success && m.Groups[2].Value == "json")
            .Select(m => m.Groups[1].Value).ToList();

    /// <summary>An object downloaded, checked against its marker and opened; null while it is not (or no longer) all there.</summary>
    public async Task<OpenedObject?> Read(string objectId, Func<byte[], byte[]?> keyFor, CancellationToken ct = default)
    {
        var marker = await Storage.Get(MarkerPath(objectId), ct);
        var blob = await Storage.Get(ObjectPath(objectId), ct);
        if (marker == null || blob == null) return null;
        ReadyMarker.Check(marker, Ids.FromText(objectId), blob);
        return ObjectCodec.Open(blob, keyFor, Ids.FromText(Id), Ids.FromText(objectId));
    }

    public Task Ack(string objectId, string device, DateTimeOffset now, CancellationToken ct = default) =>
        Storage.Put(AckPath(objectId, device), CanonicalJson.Serialize(new JsonObject { ["v"] = 1, ["at"] = PackageWriter.Time(now) }), ct);
}

/// <summary>The folder's tlm-inbox.json names another inbox (or none): started over from another PC or app, or removed.</summary>
public sealed class InboxReplacedException(string? found) : Exception("the folder holds another inbox now: " + (found ?? "none"))
{
    public string? Found { get; } = found;
}

/// <summary>The QR code's and the key bundle's contents for an inbox on own storage (protocol §7.0, §8.3).</summary>
public static class OwnStorageQr
{
    static readonly string[] Credentials = ["user", "pass", "akid", "secret"];

    /// <param name="phone">Other credentials for the phones (recommended: limited to the inbox's folder), or null for the PC's own.</param>
    public static JsonObject Payload(StorageConnection pc, (string User, string Secret)? phone, string name, string inbox, string keyId, byte[] key)
    {
        var c = pc.Normalized();
        var (user, secret) = phone is { User.Length: > 0 } p ? (p.User, p.Secret) : (c.User, c.Secret);
        var o = new JsonObject { ["v"] = 1, ["name"] = name, ["url"] = c.Url, ["inbox"] = inbox, ["kid"] = keyId, ["key"] = System.Buffers.Text.Base64Url.EncodeToString(key) };
        if (c.Kind == StorageKind.WebDav)
        {
            o["t"] = "webdav"; o["dir"] = c.Folder; o["user"] = user; o["pass"] = secret;
        }
        else
        {
            o["t"] = "s3"; o["region"] = c.Region; o["bucket"] = c.Bucket; o["prefix"] = c.Folder; o["style"] = c.PathStyle ? "path" : "host";
            o["akid"] = user; o["secret"] = secret;
        }
        return o;
    }

    /// <summary>The key bundle of a pairing by code: the QR code's contents without the credentials (the phone typed its own).</summary>
    public static JsonObject Bundle(JsonObject payload)
    {
        var o = (JsonObject)payload.DeepClone();
        foreach (var k in Credentials) o.Remove(k);
        return o;
    }

    /// <summary>The connection a QR code's contents describe (the phone's side; the tests).</summary>
    public static StorageConnection Connection(JsonObject payload) => (string?)payload["t"] switch
    {
        "webdav" => new StorageConnection
        {
            Kind = StorageKind.WebDav, Url = (string?)payload["url"] ?? "", Folder = (string?)payload["dir"] ?? "",
            User = (string?)payload["user"] ?? "", Secret = (string?)payload["pass"] ?? "",
        },
        "s3" => new StorageConnection
        {
            Kind = StorageKind.S3, Url = (string?)payload["url"] ?? "", Folder = (string?)payload["prefix"] ?? "",
            User = (string?)payload["akid"] ?? "", Secret = (string?)payload["secret"] ?? "", Bucket = (string?)payload["bucket"] ?? "",
            Region = (string?)payload["region"] ?? "", PathStyle = (string?)payload["style"] == "path",
        },
        _ => throw new ProtocolRejectedException("not own storage"),
    };
}

/// <summary>
/// The PC's side (B) of a handshake by 8-letter code through an inbox on own storage (protocol §8.3): the slot is a folder
/// pair/&lt;slot&gt;/ of the inbox; the PC waits for the phone's pA, answers pB, checks cA, answers cB and the sealed key
/// bundle (without credentials: the phone typed its own), then waits for the phone's device record and deletes the slot.
/// Any failed check spends the code.
/// </summary>
public static class StoragePairing
{
    /// <summary>How often the PC looks (protocol §8.3, 2026-12-04): every 5 seconds while it waits for the phone to type the
    /// code or to register; every 2 for the first half minute after it wrote its own part (the phone answers at once
    /// then). It was every second, 600 requests in the 10 minutes a code is valid - a free Jianguoyun account's limit for
    /// half an hour.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromSeconds(5), QuickPoll = TimeSpan.FromSeconds(2), QuickFor = TimeSpan.FromSeconds(30),
        Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>The pause before the next look: quick for a while after the PC's own write (<paramref name="wrote"/>).</summary>
    public static TimeSpan PauseAfter(DateTimeOffset? wrote, DateTimeOffset now) =>
        wrote is { } w && now - w < QuickFor ? QuickPoll : Poll;

    /// <summary>A new code whose slot is free (nothing under pair/&lt;slot&gt;/), its folder made; null if none after a few tries.</summary>
    public static async Task<string?> NewCodeAsync(StorageInbox inbox, CancellationToken ct = default)
    {
        for (var i = 0; i < 5; i++)
        {
            var code = PairingCode.New();
            var slot = code[..3];
            if ((await inbox.Storage.List($"pair/{slot}/", ct)).Count > 0) continue;
            await inbox.Storage.CreateFolder($"pair/{slot}/", ct);
            return code;
        }
        return null;
    }

    static async Task<byte[]> Wait(StorageInbox inbox, string slot, string file, DateTimeOffset until, DateTimeOffset? wrote, CancellationToken ct)
    {
        while (true)
        {
            if (await inbox.Storage.Get($"pair/{slot}/{file}", ct) is { } data) return data;
            if (DateTimeOffset.Now > until) throw new ProtocolRejectedException("pairing code expired");
            await Task.Delay(PauseAfter(wrote, DateTimeOffset.Now), ct);
        }
    }

    /// <summary>Runs the PC's side to the end; returns the new phone's device id. Throws <see cref="PhoneNotJoinedException"/>
    /// when the bundle went out but no phone registered in time.</summary>
    public static async Task<string> RunPcAsync(StorageInbox inbox, string code, JsonObject bundle, CancellationToken ct = default)
    {
        var (slot, secret) = PairingCode.Parse(code);
        var until = DateTimeOffset.Now + Lifetime;
        try
        {
            var spake = new Spake2(Spake2.Role.B, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
            var pA = await Wait(inbox, slot, "a", until, null, ct);
            await inbox.Storage.Put($"pair/{slot}/b", spake.Message, ct);
            var wrote = DateTimeOffset.Now;
            var keys = spake.Finish(pA);
            var cA = await Wait(inbox, slot, "ca", until, wrote, ct);
            if (!spake.CheckPeer(keys, cA)) throw new ProtocolRejectedException("wrong pairing code");
            await inbox.Storage.Put($"pair/{slot}/cb", spake.MyConfirmation(keys), ct);
            var before = await inbox.DeviceIds(ct);
            await inbox.Storage.Put($"pair/{slot}/k", KeyBundle.Seal(keys.Ke, slot, bundle), ct);
            wrote = DateTimeOffset.Now;
            while (true)
            {
                var fresh = (await inbox.DeviceIds(ct)).Except(before).FirstOrDefault();
                if (fresh != null) return fresh;
                if (DateTimeOffset.Now > until) throw new PhoneNotJoinedException();
                await Task.Delay(PauseAfter(wrote, DateTimeOffset.Now), ct);
            }
        }
        finally
        {
            try { await inbox.Storage.DeleteFolder($"pair/{slot}/", CancellationToken.None); } catch (Exception) { }
        }
    }
}
