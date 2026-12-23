using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Typedown.Storage;

namespace Typedown.MobileProtocol;

public sealed class RelayException(HttpStatusCode status, string code, JsonObject? detail) : Exception($"{(int)status} {code}")
{
    public HttpStatusCode Status { get; } = status;
    /// <summary>The relay's error code (protocol §9): file_too_large, quota_exceeded, rate_limited, unauthorized, revoked,
    /// unavailable, …; http_NNN when the answer had none, unexpected_response when a success was not the relay's.</summary>
    public string Code { get; } = code;
    public JsonObject? Detail { get; } = detail;

    public const string Unexpected = "unexpected_response";
}

/// <summary>A pairing by code whose key bundle went to the slot but whose phone did not join in time: the phone may have
/// failed to redeem it (too many phones, say), which the PC cannot see.</summary>
public sealed class PhoneNotJoinedException() : Exception("no phone joined in time");

/// <summary>A pairing code spent before any phone could use it (audit L1): what came in the slot was not the phone that
/// has the code - a pA that is no point, a cA that does not match (a wrong code, or anyone who wrote into the slot), or no
/// cA in time after a pA. The slot is closed; the PC shows a new code.</summary>
public sealed class PairingCodeSpoiledException(string message) : Exception(message);

/// <param name="Record">Its device record as the relay lists it (protocol §9.1, the second revision): its SHA-256, size and
/// when it was written; null when it has none, or from a relay that keeps none.</param>
public sealed record RelayDevice(string Device, string Kind, string Added, string Seen, bool Revoked, RelayRecordInfo? Record = null);

/// <summary>A device record on the relay, as the list of devices describes it (protocol §9.1): fetched again only when its
/// SHA-256 changes.</summary>
public sealed record RelayRecordInfo(string Sha256, long Size, string Updated);

/// <summary>The PC's look at its inbox (GET …/devices, which writes nothing): the devices, the limits and what of the
/// second revision the relay does (none from an older relay).</summary>
public sealed record RelayLook(IReadOnlyList<RelayDevice> Devices, RelayLimits? Limits, IReadOnlySet<string> Features);

/// <summary>
/// The inbox's effective limits as the relay tells them (protocol §9, "limits"; relay since 2026-12-04): the largest
/// document (an object's bytes), all its documents together, the days one is kept, uploads a day (the relay's day ends at
/// UTC midnight), and when this allowance ends (null: no end known). Tier is the relay's name for it, for display and logs
/// only: the numbers are what count, whatever the name.
/// </summary>
public sealed record RelayLimits(string Tier, long DocumentBytes, long StoredBytes, int Days, int PerDay, DateTimeOffset? Until)
{
    /// <summary>The "limits" of a relay's answer (success or refusal), or null when it has none or not all of it (an older
    /// relay, a field of the wrong kind): the caller keeps its own defaults then.</summary>
    public static RelayLimits? From(JsonObject? answer)
    {
        if (answer?["limits"] is not JsonObject l) return null;
        static long? Number(JsonObject o, string key) =>
            o[key] is JsonValue v && v.TryGetValue<long>(out var n) && n > 0 ? n
            : o[key] is JsonValue d && d.TryGetValue<double>(out var x) && x >= 1 && x <= long.MaxValue && x == Math.Floor(x) ? (long)x : null;
        if (l["tier"] is not JsonValue t || !t.TryGetValue<string>(out var tier) || tier.Length == 0) return null;
        if (Number(l, "document_bytes") is not { } document || Number(l, "stored_bytes") is not { } stored
            || Number(l, "days") is not { } days || days > 3650 || Number(l, "per_day") is not { } perDay || perDay > int.MaxValue) return null;
        DateTimeOffset? until = l["until"] is JsonValue u && u.TryGetValue<string>(out var text)
            && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var when) ? when : null;
        return new RelayLimits(tier, document, stored, (int)days, (int)perDay, until);
    }

    /// <summary>These limits as still known at <paramref name="now"/>: null once their end has passed (a trial's or a
    /// degraded inbox's allowance ends and the relay's own takes over then; until it is told again, the PC does not know
    /// it and fits nothing to the old one - review 2026-12-23).</summary>
    public RelayLimits? Current(DateTimeOffset now) => Until is { } until && until <= now ? null : this;

    /// <summary>As the relay says them (its "limits" object): kept in the PC's state, read back by <see cref="From"/>
    /// (given an object with this under "limits").</summary>
    public JsonObject ToJson()
    {
        // All as longs: From reads a number built in memory (not parsed) only as the type it was given.
        var o = new JsonObject { ["tier"] = Tier, ["document_bytes"] = DocumentBytes, ["stored_bytes"] = StoredBytes, ["days"] = (long)Days, ["per_day"] = (long)PerDay };
        if (Until is { } until) o["until"] = PackageWriter.Time(until);
        return o;
    }
}

/// <summary>An inbox opened: the PC's token and the inbox's limits (null from a relay that does not say them).</summary>
public sealed record RelayOpened(string Token, RelayLimits? Limits);

/// <summary>The PC's side of the relay (Tools/Relay, protocol §9).</summary>
public sealed class RelayClient(HttpClient http, Uri baseUri)
{
    public Uri BaseUri { get; } = baseUri;
    public static readonly Uri DefaultUri = new("https://send.typeleaf.uk/");

    Uri Inbox(string inbox, string rest = "") => new(BaseUri, $"v1/inboxes/{inbox}{rest}");

    /// <summary>What every request says it comes from (X-Typeleaf-Client, "pc/1.4.5.0"): the relay's least-version switch
    /// and the admin page's counts go by it. Set once by the app.</summary>
    public static string? ClientTag { get; set; }

    static long requests;

    /// <summary>Every request this process has sent a relay, counted as it goes out (each client's; a test asks that
    /// none went while Send to phone is off).</summary>
    public static long Requests => Interlocked.Read(ref requests);

    static void Tag(HttpRequestMessage request)
    {
        Interlocked.Increment(ref requests);
        if (ClientTag != null) request.Headers.TryAddWithoutValidation("X-Typeleaf-Client", ClientTag);
    }

    /// <summary>
    /// Inboxes (and "pair" for the pairing slots) the relay asked to wait (429), until when: asked nothing meanwhile, the
    /// refusal answered here - a client stuck in a loop stops at the first refusal, and the relay counts every request,
    /// refused or not. Removing is still sent. Shared by every client of the process; in memory only.
    /// </summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> holds = new();

    static string HoldKey(Uri uri) =>
        System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, "/v1/inboxes/([a-z2-7]{26})") is { Success: true } m ? m.Groups[1].Value : "pair";

    /// <summary>The wait a 429 asked for: retry_after in seconds, "tomorrow" (the relay's day ends at UTC midnight), else
    /// the Retry-After header, else a minute.</summary>
    public static TimeSpan RetryAfter(JsonObject? body, HttpResponseMessage? response = null)
    {
        if (body?["retry_after"] is JsonValue v)
        {
            if (v.TryGetValue<long>(out var seconds)) return TimeSpan.FromSeconds(seconds);
            if (v.TryGetValue<string>(out var word) && word == "tomorrow") return DateTimeOffset.UtcNow.Date.AddDays(1) - DateTimeOffset.UtcNow.UtcDateTime;
        }
        return response?.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1);
    }

    /// <summary>The shorter of a pause and the time left, at least half a second.</summary>
    internal static TimeSpan Min(TimeSpan pause, TimeSpan left) =>
        left < TimeSpan.FromMilliseconds(500) ? TimeSpan.FromMilliseconds(500) : pause < left ? pause : left;

    /// <summary>Throws the held refusal when the relay asked this inbox to wait and the time is not up.</summary>
    static void CheckHold(Uri uri, HttpMethod method)
    {
        if (method == HttpMethod.Delete) return;
        var key = HoldKey(uri);
        if (!holds.TryGetValue(key, out var until)) return;
        var left = until - DateTimeOffset.UtcNow;
        if (left <= TimeSpan.Zero) { holds.TryRemove(key, out _); return; }
        throw new RelayException((HttpStatusCode)429, "rate_limited", new JsonObject { ["retry_after"] = (long)Math.Ceiling(left.TotalSeconds) });
    }

    /// <summary>A 429 noted: this inbox asks nothing for that long (at most an hour; a day's limit is asked again then).</summary>
    static void NoteHold(Uri uri, HttpResponseMessage response, JsonObject? body)
    {
        // Asked to wait: too many requests, or the relay under maintenance (it says how long too).
        var maintenance = (int)response.StatusCode == 503 && body?["error"] is JsonValue e && e.TryGetValue<string>(out var code) && code == "maintenance";
        if ((int)response.StatusCode != 429 && !maintenance) return;
        var wait = RetryAfter(body, response);
        if (wait < TimeSpan.FromSeconds(5)) wait = TimeSpan.FromSeconds(5);
        if (wait > TimeSpan.FromHours(1)) wait = TimeSpan.FromHours(1);
        holds[HoldKey(uri)] = DateTimeOffset.UtcNow + wait;
    }

    // Every answer the relay gives is a JSON object. Anything else (a proxy's or a captive portal's page, a 200 included)
    // is not the relay's: an error with a code the app can explain, never a parse error or a field read as null.
    async Task<JsonObject> Send(HttpMethod method, Uri uri, string? token, HttpContent? content, CancellationToken ct,
        Action<HttpRequestMessage>? prepare = null)
    {
        CheckHold(uri, method);
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        Tag(request);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        prepare?.Invoke(request);
        // From the thread pool, once more on a new connection when a GET or DELETE got no answer (StorageHttp.SendAsync).
        using var response = await StorageHttp.SendAsync(http, request, ct);
        var body = ParseObject(await response.Content.ReadAsStringAsync(ct));
        NoteHold(uri, response, body);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body);
        return body ?? throw new RelayException(response.StatusCode, RelayException.Unexpected, null);
    }

    static JsonObject? ParseObject(string text)
    {
        try { return JsonNode.Parse(text) as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    static RelayException Failure(HttpStatusCode status, JsonObject? body) =>
        new(status, body?["error"] is JsonValue v && v.TryGetValue<string>(out var code) && code.Length > 0 ? code : $"http_{(int)status}", body);

    static RelayException Unexpected() => new(HttpStatusCode.OK, RelayException.Unexpected, null);

    static string Text(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : throw Unexpected();

    static string? OptionalText(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static JsonArray Array(JsonObject o, string key) => o[key] as JsonArray ?? throw Unexpected();

    static StringContent Json(JsonObject o) => new(o.ToJsonString(), Encoding.UTF8, "application/json");

    /// <summary>Opens a new inbox on the relay with this PC as its first device; returns the PC's token.</summary>
    public async Task<string> OpenInbox(string inbox, string pcDevice, CancellationToken ct = default) =>
        (await Open(inbox, pcDevice, ct)).Token;

    /// <summary>Opens a new inbox on the relay with this PC as its first device; the PC's token and the inbox's limits.</summary>
    public async Task<RelayOpened> Open(string inbox, string pcDevice, CancellationToken ct = default)
    {
        var r = await Send(HttpMethod.Post, Inbox(inbox), null, Json(new JsonObject { ["device"] = pcDevice, ["kind"] = "pc" }), ct);
        return new RelayOpened(Text(r, "token"), RelayLimits.From(r));
    }

    /// <summary>A one-time registration code for the QR code (R19). <paramref name="kind"/>: the kind of device it is for
    /// ("phone" or "pc", audit M1; the relay redeems it for that kind only); null sends no body, which the relay takes for
    /// a phone's code, as every relay before it did.</summary>
    public async Task<(string Code, string Expires)> NewCode(string inbox, string token, CancellationToken ct = default, string? kind = null)
    {
        var r = await Send(HttpMethod.Post, Inbox(inbox, "/codes"), token, kind == null ? null : Json(new JsonObject { ["kind"] = kind }), ct);
        return (Text(r, "code"), OptionalText(r, "expires") ?? "");
    }

    /// <summary>Every registration code of the inbox not yet redeemed made void (DELETE …/codes, audit M1): a QR code put
    /// away or replaced can no longer be redeemed by whoever saw it. The number voided. A relay from before answers 404
    /// or 405 (a <see cref="RelayException"/>); the caller takes that as nothing to do.</summary>
    public async Task<int> DeleteCodes(string inbox, string token, CancellationToken ct = default)
    {
        var r = await Send(HttpMethod.Delete, Inbox(inbox, "/codes"), token, null, ct);
        return r["deleted"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;
    }

    /// <summary>Uploads a sealed object; returns its completion marker (with "phones" and "limits": see
    /// <see cref="Phones"/>, <see cref="RelayLimits.From"/>). A refusal of a limit (413, 429, 507) has the limits in its
    /// <see cref="RelayException.Detail"/>.</summary>
    public Task<JsonObject> Upload(string inbox, string token, string objectId, byte[] blob, CancellationToken ct = default) =>
        Upload(inbox, token, objectId, blob, null, ct);

    /// <summary>
    /// Uploads a sealed object for these phones only (protocol §4.6, §9.1: X-Recipients; null or none - every phone).
    /// Send recipients only to a relay whose "features" has "to": an older one takes the object for every phone, so the
    /// caller checks the answer's "to" (<see cref="Recipients.OfMarker"/>). A phone listed that is not in the inbox (any
    /// more) is 409 unknown_recipients, its ids in <see cref="UnknownRecipients"/>.
    /// </summary>
    public async Task<JsonObject> Upload(string inbox, string token, string objectId, byte[] blob, IEnumerable<string>? to, CancellationToken ct = default)
    {
        var content = new CountedContent(blob);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var recipients = Recipients.Header(to);
        JsonObject marker;
        try
        {
            marker = await Send(HttpMethod.Put, Inbox(inbox, "/objects/" + objectId), token, content, ct, request =>
            {
                request.Headers.Add("X-Content-SHA256", Convert.ToHexStringLower(SHA256.HashData(blob)));
                if (recipients != null) request.Headers.Add("X-Recipients", recipients);
            });
        }
        // Reached, and cut off part way (reset, ended, the caller's time for it out while the body went): said as that,
        // with how far it got, not as the relay not reached (2026-12-05).
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
            && Transfer.Classify(ex, content.Sent) == TransferFailure.Interrupted)
        {
            throw new UploadInterruptedException(content.Sent, blob.Length, ex);
        }
        return OptionalText(marker, "id") != null ? marker : throw Unexpected();
    }

    /// <summary>The phones a 409 unknown_recipients named ("unknown"): not in the inbox, or not phones.</summary>
    public static IReadOnlyList<string> UnknownRecipients(RelayException e) =>
        e.Detail?["unknown"] is JsonArray a ? a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var d) ? d : null).OfType<string>().ToList() : [];

    /// <summary>The inbox's phones as an upload's answer lists them (relay since 2026-12-02), or null from an older relay.</summary>
    public static IReadOnlyList<string>? Phones(JsonObject marker) =>
        marker["phones"] is JsonArray a ? a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var d) ? d : null).OfType<string>().ToList() : null;

    /// <summary>Deletes an object of the inbox (the PC's own: one uploaded when no phone was left to read it).</summary>
    public async Task DeleteObject(string inbox, string token, string objectId, CancellationToken ct = default)
    {
        try { await Send(HttpMethod.Delete, Inbox(inbox, "/objects/" + objectId), token, null, ct); }
        catch (RelayException e) when (e.Status == HttpStatusCode.Gone) { }
    }

    public async Task<IReadOnlyList<JsonObject>> Objects(string inbox, string token, CancellationToken ct = default) =>
        Array(await Send(HttpMethod.Get, Inbox(inbox, "/objects"), token, null, ct), "objects").Select(o => o as JsonObject ?? throw Unexpected()).ToList();

    public async Task<IReadOnlyList<RelayDevice>> Devices(string inbox, string token, CancellationToken ct = default) =>
        (await DevicesAndLimits(inbox, token, ct)).Devices;

    /// <summary>The inbox's devices and its limits (null from a relay that does not say them): the PC's look when its dialog
    /// opens, which writes nothing on the relay.</summary>
    public async Task<(IReadOnlyList<RelayDevice> Devices, RelayLimits? Limits)> DevicesAndLimits(string inbox, string token, CancellationToken ct = default)
    {
        var look = await Look(inbox, token, ct);
        return (look.Devices, look.Limits);
    }

    /// <summary>The inbox's devices (each with its record's description when it has one), its limits and the relay's
    /// "features" (protocol §9.1): what the PC's dialog and its sends go by. Writes nothing on the relay.</summary>
    public async Task<RelayLook> Look(string inbox, string token, CancellationToken ct = default)
    {
        var answer = await Send(HttpMethod.Get, Inbox(inbox, "/devices"), token, null, ct);
        var devices = Array(answer, "devices").Select(n =>
        {
            var d = n as JsonObject ?? throw Unexpected();
            var revoked = d["revoked"] is JsonValue r && r.TryGetValue<bool>(out var b) ? b : throw Unexpected();
            // A record's description, or nothing (none, or a relay of the first revision; an older relay of the second
            // said only "record": true there - ignored, as anything not understood).
            RelayRecordInfo? record = d["record"] is JsonObject rec && OptionalText(rec, "sha256") is { Length: 64 } sha
                ? new RelayRecordInfo(sha, rec["size"] is JsonValue sv && sv.TryGetValue<long>(out var size) ? size : 0, OptionalText(rec, "updated") ?? "")
                : null;
            return new RelayDevice(Text(d, "device"), Text(d, "kind"), OptionalText(d, "added") ?? "", OptionalText(d, "seen") ?? "", revoked, record);
        }).ToList();
        return new RelayLook(devices, RelayLimits.From(answer), Features.Of(answer));
    }

    /// <summary>A device's record (protocol §4.5, §9.1): the sealed object as it uploaded it, or null when it has none
    /// (404 not_found: none written yet, an old phone, or a relay that keeps none).</summary>
    public async Task<byte[]?> Record(string inbox, string token, string device, CancellationToken ct = default)
    {
        var uri = Inbox(inbox, $"/devices/{device}/record");
        CheckHold(uri, HttpMethod.Get);
        using var get = new HttpRequestMessage(HttpMethod.Get, uri);
        Tag(get);
        get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await StorageHttp.SendAsync(http, get, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
        {
            var refused = ParseObject(await response.Content.ReadAsStringAsync(ct));
            NoteHold(uri, response, refused);
            throw Failure(response.StatusCode, refused);
        }
        if (response.Content.Headers.ContentType?.MediaType is { } type && type != "application/octet-stream") throw Unexpected();
        var blob = await response.Content.ReadAsByteArrayAsync(ct);
        return blob.Length <= DeviceRecord.RelayMax ? blob : throw Unexpected();
    }

    /// <summary>This device's own record uploaded (PUT …/devices/me/record): {"sha256","size","updated"}. The phones' (and the
    /// E2E cases' stand-in phone's); the PC need not write its own on the relay (protocol §4.5).</summary>
    public async Task<JsonObject> PutRecord(string inbox, string token, byte[] blob, CancellationToken ct = default)
    {
        var content = new ByteArrayContent(blob);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await Send(HttpMethod.Put, Inbox(inbox, "/devices/me/record"), token, content, ct,
            request => request.Headers.Add("X-Content-SHA256", Convert.ToHexStringLower(SHA256.HashData(blob))));
    }

    /// <summary>A phone's batch acknowledgement (POST …/acks, protocol §9.1): each id and whether it is deleted now. An
    /// older relay answers 404 not_found (acknowledge one by one then).</summary>
    public async Task<IReadOnlyList<(string Id, bool Deleted)>> Ack(string inbox, string token, IEnumerable<string> ids, CancellationToken ct = default) =>
        BatchAck.Results(await Send(HttpMethod.Post, Inbox(inbox, "/acks"), token,
            new StringContent(BatchAck.Body(ids), Encoding.UTF8, "application/json"), ct));

    public Task Revoke(string inbox, string token, string device, CancellationToken ct = default) =>
        Send(HttpMethod.Delete, Inbox(inbox, "/devices/" + device), token, null, ct);

    public Task Delete(string inbox, string token, string objectId, CancellationToken ct = default) =>
        Send(HttpMethod.Delete, Inbox(inbox, "/objects/" + objectId), token, null, ct);

    // The pairing slot of an 8-letter code (protocol §8.3; relay: POST /v1/inboxes/:inbox/pair/:slot, /v1/pair/:slot/:file).

    /// <summary>Opens the slot for this PC; false when another code holds it (choose another code).</summary>
    public async Task<bool> OpenSlot(string inbox, string token, string slot, CancellationToken ct = default)
    {
        try { await Send(HttpMethod.Post, Inbox(inbox, "/pair/" + slot), token, null, ct); return true; }
        catch (RelayException e) when (e.Status == HttpStatusCode.Conflict) { return false; }
    }

    public async Task PutSlot(string slot, string file, byte[] data, string? token, CancellationToken ct = default)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        await Send(HttpMethod.Put, new Uri(BaseUri, $"v1/pair/{slot}/{file}"), token, content, ct);
    }

    /// <summary>A slot's file, or null while it is not written yet. A slot gone (closed, expired) throws (410 gone).</summary>
    public async Task<byte[]?> GetSlot(string slot, string file, CancellationToken ct = default)
    {
        var uri = new Uri(BaseUri, $"v1/pair/{slot}/{file}");
        CheckHold(uri, HttpMethod.Get);
        using var get = new HttpRequestMessage(HttpMethod.Get, uri);
        Tag(get);
        using var response = await StorageHttp.SendAsync(http, get, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if ((int)response.StatusCode == 429)
        {
            var refused = ParseObject(await response.Content.ReadAsStringAsync(ct));
            NoteHold(uri, response, refused);
            throw Failure(response.StatusCode, refused);
        }
        if (response.StatusCode == HttpStatusCode.Gone) throw new RelayException(response.StatusCode, "gone", null);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, ParseObject(await response.Content.ReadAsStringAsync(ct)));
        // The relay sends a slot's bytes as such; a page in their place is a proxy's or a portal's, not the phone's.
        if (response.Content.Headers.ContentType?.MediaType is { } type && type != "application/octet-stream") throw Unexpected();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task CloseSlot(string slot, string token, CancellationToken ct = default)
    {
        try { await Send(HttpMethod.Delete, new Uri(BaseUri, $"v1/pair/{slot}"), token, null, ct); }
        catch (RelayException e) when (e.Status == HttpStatusCode.Gone) { }
    }

    /// <summary>A file of the slot, waited for: every 2 seconds until it comes or the code's time is up (each look is a
    /// request to the relay).</summary>
    public async Task<byte[]> WaitSlot(string slot, string file, DateTimeOffset until, CancellationToken ct = default)
    {
        while (true)
        {
            var pause = TimeSpan.FromSeconds(2);
            try { if (await GetSlot(slot, file, ct) is { } data) return data; }
            catch (RelayException e) when ((int)e.Status == 429) { pause = RetryAfter(e.Detail); }
            if (DateTimeOffset.Now > until) throw new ProtocolRejectedException("pairing code expired");
            await Task.Delay(Min(pause, until - DateTimeOffset.Now), ct);
        }
    }
}

/// <summary>
/// The PC's side (B) of a handshake by 8-letter code through the relay (protocol §8.3): waits for the phone's pA, answers
/// pB, checks cA, answers cB and the sealed key bundle (with a one-time registration code for the phone), then closes the
/// slot once the phone has joined. Any failed check spends the code: the slot is closed and it is not tried again.
/// </summary>
public static class RelayPairing
{
    /// <summary>
    /// How long cA may take after pA (audit L1). Anyone may write the slot's pA once (the relay cannot tell who has the
    /// code); one who has not the code never writes a cA that matches, and waiting the code's 10 minutes for it left the
    /// user with a code the phone could not use (its pA refused, 409). The phone writes cA as soon as it reads pB - it
    /// looks every 2 seconds, and gives the whole handshake 3 minutes - so a minute is for a slow network too.
    /// </summary>
    public static readonly TimeSpan ConfirmationWait = TimeSpan.FromMinutes(1);

    /// <summary>A new code with its slot opened; null if none was free after a few tries.</summary>
    public static async Task<string?> NewCodeAsync(RelayClient relay, string inbox, string token, CancellationToken ct = default)
    {
        for (var i = 0; i < 5; i++)
        {
            var code = PairingCode.New();
            if (await relay.OpenSlot(inbox, token, code[..3], ct)) return code;
        }
        return null;
    }

    /// <summary>Runs the PC's side to the end; the bundle's JSON from <paramref name="bundle"/> (given a fresh registration code).
    /// Returns when the phone has redeemed that code (or the time is up: throws).
    /// Throws <see cref="PairingCodeSpoiledException"/> when the slot held what the phone with the code would not write.</summary>
    public static async Task RunPcAsync(RelayClient relay, string inbox, string token, string code, Func<string, JsonObject> bundle,
        CancellationToken ct = default, TimeSpan? confirmationWait = null)
    {
        var (slot, secret) = PairingCode.Parse(code);
        var until = DateTimeOffset.Now.AddMinutes(10);
        try
        {
            var spake = new Spake2(Spake2.Role.B, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
            var pA = await relay.WaitSlot(slot, "a", until, ct);
            Spake2Keys keys;
            try { keys = spake.Finish(pA); }
            catch (ProtocolRejectedException e) { throw new PairingCodeSpoiledException(e.Message); }
            await relay.PutSlot(slot, "b", spake.Message, token, ct);
            var confirmBy = DateTimeOffset.Now + (confirmationWait ?? ConfirmationWait);
            byte[] cA;
            if (confirmBy >= until) cA = await relay.WaitSlot(slot, "ca", until, ct);
            else
            {
                try { cA = await relay.WaitSlot(slot, "ca", confirmBy, ct); }
                catch (ProtocolRejectedException) { throw new PairingCodeSpoiledException("no confirmation in time"); }
            }
            if (!spake.CheckPeer(keys, cA)) throw new PairingCodeSpoiledException("wrong pairing code");
            await relay.PutSlot(slot, "cb", spake.MyConfirmation(keys), token, ct);
            var (registration, _) = await relay.NewCode(inbox, token, ct);
            // The phones in the inbox now, by id: a new one is a phone not among them. Not a count - a phone removed and
            // added again keeps the count the same (its old row comes back from revoked).
            var before = ActivePhones(await relay.Devices(inbox, token, ct));
            await relay.PutSlot(slot, "k", KeyBundle.Seal(keys.Ke, slot, bundle(registration)), token, ct);
            while (true)
            {
                var pause = TimeSpan.FromSeconds(2);
                try { if (ActivePhones(await relay.Devices(inbox, token, ct)).Except(before).Any()) break; }
                catch (RelayException e) when ((int)e.Status == 429) { pause = RelayClient.RetryAfter(e.Detail); }
                // The phone redeems the registration code itself; when the relay refuses it (too many phones), only the
                // phone knows. All the PC can say is that none joined.
                if (DateTimeOffset.Now > until) throw new PhoneNotJoinedException();
                await Task.Delay(RelayClient.Min(pause, until - DateTimeOffset.Now), ct);
            }
        }
        finally
        {
            try { await relay.CloseSlot(slot, token, CancellationToken.None); } catch (Exception) { }
        }
    }

    static HashSet<string> ActivePhones(IEnumerable<RelayDevice> devices) =>
        devices.Where(d => d.Kind == "phone" && !d.Revoked).Select(d => d.Device).ToHashSet();
}

/// <summary>
/// The devices of an inbox as the PC shows them (audit M1): every device not revoked but this PC itself - the phones,
/// and any other PC. No app joins an inbox as a PC yet, so another PC is one this PC did not add (a code redeemed as a
/// PC by whoever saw it): shown as an unknown computer, to be removed like a phone.
/// </summary>
public static class InboxDevices
{
    /// <summary>The devices listed: the phones first, then the other PCs, each in the relay's order.</summary>
    public static List<RelayDevice> Listed(IEnumerable<RelayDevice> devices, string pcDevice)
    {
        var active = devices.Where(d => !d.Revoked && d.Device != pcDevice).ToList();
        return active.Where(d => d.Kind == "phone").Concat(active.Where(d => d.Kind != "phone")).ToList();
    }

    /// <summary>The devices of the inbox that are neither a phone nor this PC (not revoked), by id.</summary>
    public static HashSet<string> OtherPcs(IEnumerable<RelayDevice> devices, string pcDevice) =>
        devices.Where(d => !d.Revoked && d.Kind != "phone" && d.Device != pcDevice).Select(d => d.Device).ToHashSet();

    /// <summary>Whether this list is the inbox's whole list (it has this PC in it), not a send's answer that names the
    /// phones only: only a whole list says which other PCs there are.</summary>
    public static bool IsWhole(IEnumerable<RelayDevice> devices, string pcDevice) => devices.Any(d => d.Device == pcDevice);
}
