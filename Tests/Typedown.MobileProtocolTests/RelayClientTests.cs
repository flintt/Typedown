using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>The relay client against answers the relay never gives (a proxy's page, a captive portal's 200) and a small
/// relay in memory for the pairing by code: no network.</summary>
[TestClass]
public class RelayClientTests
{
    sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => answer(request);
    }

    static RelayClient Client(HttpStatusCode status, string body, string type = "text/html") =>
        new(new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, type) }))),
            new Uri("https://relay.test/"));

    static async Task<string> Code(Func<Task> call)
    {
        try { await call(); }
        catch (RelayException e) { return e.Code; }
        Assert.Fail("no RelayException");
        return null!;
    }

    [TestMethod]
    public async Task SecondRevisionAnswers()
    {
        // Protocol §9.1: the list of devices with each record's description and the relay's features; X-Recipients sent
        // with an upload for some phones only; a record fetched, none (404) as null; 409 unknown_recipients's ids.
        var inbox = Ids.ToText(Ids.New());
        var sha = new string('a', 64);
        HttpRequestMessage? seen = null;
        var answers = new Dictionary<string, (HttpStatusCode, string, string)>
        {
            ["GET /devices"] = (HttpStatusCode.OK, "{\"devices\":[{\"device\":\"p1\",\"kind\":\"phone\",\"revoked\":false,\"record\":{\"sha256\":\"" + sha + "\",\"size\":239,\"updated\":\"2026-12-05T08:00:00Z\"}},{\"device\":\"p2\",\"kind\":\"phone\",\"revoked\":false}],\"features\":[\"acks\",\"records\",\"to\"]}", "application/json"),
            ["PUT /objects/o"] = (HttpStatusCode.OK, "{\"id\":\"o\",\"to\":[\"p1\"],\"phones\":[\"p1\",\"p2\"]}", "application/json"),
            ["GET /devices/p1/record"] = (HttpStatusCode.OK, "TLM1", "application/octet-stream"),
            ["GET /devices/p2/record"] = (HttpStatusCode.NotFound, "{\"error\":\"not_found\"}", "application/json"),
            ["PUT /objects/x"] = (HttpStatusCode.Conflict, "{\"error\":\"unknown_recipients\",\"unknown\":[\"p9\"]}", "application/json"),
        };
        var relay = new RelayClient(new HttpClient(new Handler(r =>
        {
            seen = r;
            var key = r.Method.Method + " " + r.RequestUri!.AbsolutePath[("/v1/inboxes/" + inbox).Length..];
            var (status, body, type) = answers[key];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, type) });
        })), new Uri("https://relay.test/"));
        var look = await relay.Look(inbox, "t");
        Assert.IsTrue(look.Features.Contains(Features.To));
        Assert.AreEqual(sha, look.Devices[0].Record!.Sha256);
        Assert.AreEqual(239, look.Devices[0].Record!.Size);
        Assert.IsNull(look.Devices[1].Record);
        var p1 = Ids.ToText(Ids.New());
        var marker = await relay.Upload(inbox, "t", "o", [1, 2, 3], [p1]);
        Assert.AreEqual(p1, seen!.Headers.GetValues("X-Recipients").Single());
        CollectionAssert.AreEqual(new[] { "p1" }, Recipients.OfMarker(marker));
        await relay.Upload(inbox, "t", "o", [1, 2, 3]);
        Assert.IsFalse(seen!.Headers.Contains("X-Recipients"), "every phone: no header");
        CollectionAssert.AreEqual("TLM1"u8.ToArray(), await relay.Record(inbox, "t", "p1"));
        Assert.IsNull(await relay.Record(inbox, "t", "p2"));
        var conflict = await Assert.ThrowsExceptionAsync<RelayException>(() => relay.Upload(inbox, "t", "x", [1], [p1]));
        Assert.AreEqual("unknown_recipients", conflict.Code);
        CollectionAssert.AreEqual(new[] { "p9" }, RelayClient.UnknownRecipients(conflict).ToArray());
    }

    [TestMethod]
    public async Task APageInsteadOfTheRelaysAnswerIsAnUnexpectedResponse()
    {
        var portal = Client(HttpStatusCode.OK, "<html><body>Sign in to the Wi-Fi</body></html>");
        Assert.AreEqual("unexpected_response", await Code(() => portal.OpenInbox("i", "d")));
        Assert.AreEqual("unexpected_response", await Code(() => portal.Upload("i", "t", "o", [1, 2, 3])));
        Assert.AreEqual("unexpected_response", await Code(() => portal.Devices("i", "t")));
        Assert.AreEqual("unexpected_response", await Code(() => portal.NewCode("i", "t")));
        Assert.AreEqual("unexpected_response", await Code(() => portal.Revoke("i", "t", "d")));
        Assert.AreEqual("unexpected_response", await Code(() => portal.GetSlot("abc", "a")));
    }

    [TestMethod]
    public async Task JsonWithoutTheExpectedFieldsIsAnUnexpectedResponse()
    {
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "{}", "application/json").OpenInbox("i", "d")));
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "{\"token\":5}", "application/json").OpenInbox("i", "d")));
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "{\"ok\":true}", "application/json").Upload("i", "t", "o", [1])));
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "{\"devices\":[{\"device\":\"x\"}]}", "application/json").Devices("i", "t")));
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "[1]", "application/json").Objects("i", "t")));
    }

    [TestMethod]
    public async Task ErrorsKeepTheRelaysCodeOrTheStatus()
    {
        Assert.AreEqual("http_502", await Code(() => Client(HttpStatusCode.BadGateway, "<html>Bad gateway</html>").Devices("i", "t")));
        Assert.AreEqual("http_403", await Code(() => Client(HttpStatusCode.Forbidden, "{\"error\":{\"nested\":1}}", "application/json").Devices("i", "t")));
        Assert.AreEqual("revoked", await Code(() => Client(HttpStatusCode.Unauthorized, "{\"error\":\"revoked\"}", "application/json").Devices("i", "t")));
        // An inbox id of its own (26 letters): the client holds a refused inbox for the wait asked, 60 s, shared by every
        // client in the process - and an id it cannot read is held as "pair", which then held the pairing test after it.
        try { await Client((HttpStatusCode)429, "{\"error\":\"rate_limited\",\"retry_after\":60}", "application/json").NewCode("heldheldheldheldheldheld22", "t"); Assert.Fail(); }
        catch (RelayException e) { Assert.AreEqual(60, (int)e.Detail!["retry_after"]!); }
    }

    // Made-up numbers: an allowance with an end, and one without.
    const string WithEnd = "{\"tier\":\"other\",\"document_bytes\":8388608,\"stored_bytes\":16777216,\"days\":5,\"per_day\":50,\"until\":\"2030-01-01T00:00:00Z\"}";
    const string Free = "{\"tier\":\"free\",\"document_bytes\":2097152,\"stored_bytes\":5242880,\"days\":3,\"per_day\":20}";

    [TestMethod]
    public async Task OpeningUploadingAndListingDevicesGiveTheInboxsLimits()
    {
        var opened = await Client(HttpStatusCode.OK, "{\"token\":\"d.s\",\"limits\":" + WithEnd + "}", "application/json").Open("i", "d");
        Assert.AreEqual("d.s", opened.Token);
        Assert.AreEqual(new RelayLimits("other", 8 * 1024 * 1024, 16 * 1024 * 1024, 5, 50, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)), opened.Limits);

        var marker = await Client(HttpStatusCode.OK, "{\"id\":\"o\",\"phones\":[],\"limits\":" + Free + ",\"later\":1}", "application/json").Upload("i", "t", "o", [1]);
        Assert.AreEqual(new RelayLimits("free", 2 * 1024 * 1024, 5 * 1024 * 1024, 3, 20, null), RelayLimits.From(marker));

        var (devices, limits) = await Client(HttpStatusCode.OK, "{\"devices\":[],\"limits\":" + Free + "}", "application/json").DevicesAndLimits("i", "t");
        Assert.AreEqual(0, devices.Count);
        Assert.AreEqual(2 * 1024 * 1024, limits!.DocumentBytes);

        // A refusal of a limit carries them too.
        try { await Client((HttpStatusCode)413, "{\"error\":\"file_too_large\",\"limit\":2097152,\"limits\":" + Free + "}", "application/json").Upload("i", "t", "o", [1]); Assert.Fail(); }
        catch (RelayException e) { Assert.AreEqual(3, RelayLimits.From(e.Detail)!.Days); }
    }

    [TestMethod]
    public async Task LimitsMissingOrUnreadableAreNull()
    {
        // An older relay: the answer as before, no limits.
        Assert.IsNull((await Client(HttpStatusCode.OK, "{\"token\":\"d.s\"}", "application/json").Open("i", "d")).Limits);
        Assert.IsNull((await Client(HttpStatusCode.OK, "{\"devices\":[]}", "application/json").DevicesAndLimits("i", "t")).Limits);
        Assert.IsNull(RelayLimits.From(null));
        foreach (var limits in new[]
        {
            "5", "[]", "{}", "{\"tier\":\"free\"}",
            "{\"document_bytes\":1,\"stored_bytes\":1,\"days\":1,\"per_day\":1}",
            "{\"tier\":\"free\",\"document_bytes\":\"2097152\",\"stored_bytes\":5242880,\"days\":3,\"per_day\":20}",
            "{\"tier\":\"free\",\"document_bytes\":0,\"stored_bytes\":5242880,\"days\":3,\"per_day\":20}",
            "{\"tier\":\"free\",\"document_bytes\":2097152,\"stored_bytes\":5242880,\"days\":-3,\"per_day\":20}",
            "{\"tier\":\"free\",\"document_bytes\":2097152,\"stored_bytes\":5242880,\"days\":3.5,\"per_day\":20}",
        })
            Assert.IsNull(RelayLimits.From(JsonNode.Parse("{\"limits\":" + limits + "}") as JsonObject), limits);
        // A tier this client does not know is kept as it is (the numbers count); an end it cannot read is no end.
        var other = RelayLimits.From(JsonNode.Parse("{\"limits\":{\"tier\":\"later\",\"document_bytes\":3,\"stored_bytes\":4,\"days\":5,\"per_day\":6,\"until\":\"soon\",\"new\":true}}") as JsonObject);
        Assert.AreEqual(new RelayLimits("later", 3, 4, 5, 6, null), other);
        // The token still decides an open: limits do not make a bad answer good.
        Assert.AreEqual("unexpected_response", await Code(() => Client(HttpStatusCode.OK, "{\"limits\":" + Free + "}", "application/json").Open("i", "d")));
    }

    /// <summary>A relay in memory: the slot's files, the inbox's devices, registration codes.</summary>
    sealed class FakeRelay
    {
        public readonly ConcurrentDictionary<string, byte[]> Files = new();
        public readonly List<(string Device, string Kind, bool Revoked)> Devices = [];
        public bool SlotOpen;

        public HttpClient Http() => new(new Handler(Answer));

        static HttpResponseMessage Json(JsonObject o, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(o.ToJsonString(), Encoding.UTF8, "application/json") };

        async Task<HttpResponseMessage> Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (path[1] == "pair" && path.Length == 4)
            {
                if (!SlotOpen) return Json(new JsonObject { ["error"] = "gone" }, HttpStatusCode.Gone);
                if (request.Method == HttpMethod.Get)
                    return Files.TryGetValue(path[3], out var data)
                        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) { Headers = { ContentType = new("application/octet-stream") } } }
                        : Json(new JsonObject { ["error"] = "not_yet" }, HttpStatusCode.NotFound);
                Files[path[3]] = await request.Content!.ReadAsByteArrayAsync();
                return Json(new JsonObject { ["ok"] = true });
            }
            if (path[1] == "pair") { SlotOpen = false; return Json(new JsonObject { ["deleted"] = true }); }
            if (path.Length == 5 && path[3] == "pair") { SlotOpen = true; return Json(new JsonObject { ["expires"] = "x" }, HttpStatusCode.Created); }
            if (path.Length == 4 && path[3] == "codes") return Json(new JsonObject { ["code"] = "registration", ["expires"] = "x" });
            if (path.Length == 4 && path[3] == "devices")
            {
                lock (Devices)
                    return Json(new JsonObject
                    {
                        ["devices"] = new JsonArray(Devices.Select(d => (JsonNode)new JsonObject
                        { ["device"] = d.Device, ["kind"] = d.Kind, ["added"] = "", ["seen"] = "", ["revoked"] = d.Revoked }).ToArray()),
                    });
            }
            return Json(new JsonObject { ["error"] = "not_found" }, HttpStatusCode.NotFound);
        }
    }

    /// <summary>The phone's side up to the opened bundle, as the app does it.</summary>
    static async Task<JsonObject> PhoneSide(RelayClient relay, string code)
    {
        var (slot, secret) = PairingCode.Parse(code);
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
        var until = DateTimeOffset.Now.AddMinutes(1);
        await relay.PutSlot(slot, "a", phone.Message, null);
        var keys = phone.Finish(await relay.WaitSlot(slot, "b", until));
        await relay.PutSlot(slot, "ca", phone.MyConfirmation(keys), null);
        Assert.IsTrue(phone.CheckPeer(keys, await relay.WaitSlot(slot, "cb", until)));
        return KeyBundle.Open(keys.Ke, slot, await relay.WaitSlot(slot, "k", until));
    }

    [TestMethod]
    public async Task APhoneRemovedAndAddedAgainByCodeIsSeenAsJoined()
    {
        var fake = new FakeRelay();
        fake.Devices.Add(("pc", "pc", false));
        fake.Devices.Add(("phone-a", "phone", true));
        fake.Devices.Add(("phone-b", "phone", false));
        var relay = new RelayClient(fake.Http(), new Uri("https://relay.test/"));
        var code = (await RelayPairing.NewCodeAsync(relay, "inbox", "token"))!;
        var pcSide = RelayPairing.RunPcAsync(relay, "inbox", "token", code, registration => new JsonObject { ["code"] = registration });
        var bundle = await PhoneSide(relay, code);
        Assert.AreEqual("registration", (string)bundle["code"]!);
        // The removed phone redeems: its row is not revoked any more, and the number of rows is the same.
        lock (fake.Devices) fake.Devices[1] = ("phone-a", "phone", false);
        await pcSide.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsFalse(fake.SlotOpen, "the slot is closed");
    }

    [TestMethod]
    public async Task ACodeSpoiledInItsSlotIsSaidSoAndItsSlotClosed()
    {
        // Audit L1: anyone may write a slot's pA once. Not a point, a point without the code's cA, a cA that does not
        // match: each spends the code, said as spoiled (the dialog shows a new one), the slot closed. With no cA at all
        // the PC waited the code's 10 minutes, the phone that has the code refused at its pA (409).
        async Task<Exception> Spoiled(Func<RelayClient, string, Task> intruder)
        {
            var fake = new FakeRelay();
            var relay = new RelayClient(fake.Http(), new Uri("https://relay.test/"));
            var code = (await RelayPairing.NewCodeAsync(relay, "inbox", "token"))!;
            var pcSide = RelayPairing.RunPcAsync(relay, "inbox", "token", code, _ => new JsonObject(), default, TimeSpan.FromSeconds(3));
            await intruder(relay, code[..3]);
            var failed = await Assert.ThrowsExceptionAsync<PairingCodeSpoiledException>(() => pcSide.WaitAsync(TimeSpan.FromSeconds(20)));
            Assert.IsFalse(fake.SlotOpen, "the slot is closed");
            return failed;
        }
        await Spoiled((relay, slot) => relay.PutSlot(slot, "a", new byte[65], null));
        var someone = new Spake2(Spake2.Role.A, PairingCode.W("AAA", "BBBBB"), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad("AAA"));
        Assert.AreEqual("no confirmation in time", (await Spoiled((relay, slot) => relay.PutSlot(slot, "a", someone.Message, null))).Message);
        Assert.AreEqual("wrong pairing code", (await Spoiled(async (relay, slot) =>
        {
            var guess = new Spake2(Spake2.Role.A, PairingCode.W(slot, "BBBBB"), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
            await relay.PutSlot(slot, "a", guess.Message, null);
            var keys = guess.Finish(await relay.WaitSlot(slot, "b", DateTimeOffset.Now.AddSeconds(20)));
            await relay.PutSlot(slot, "ca", guess.MyConfirmation(keys), null);
        })).Message);
    }

    [TestMethod]
    public async Task APhoneSlowToConfirmWithinTheWaitIsAdded()
    {
        // Audit L1's wait for cA cuts off no phone that has the code and answers within it.
        var fake = new FakeRelay();
        fake.Devices.Add(("pc", "pc", false));
        var relay = new RelayClient(fake.Http(), new Uri("https://relay.test/"));
        var code = (await RelayPairing.NewCodeAsync(relay, "inbox", "token"))!;
        var pcSide = RelayPairing.RunPcAsync(relay, "inbox", "token", code, registration => new JsonObject { ["code"] = registration }, default, TimeSpan.FromSeconds(8));
        var (slot, secret) = PairingCode.Parse(code);
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
        var until = DateTimeOffset.Now.AddMinutes(1);
        await relay.PutSlot(slot, "a", phone.Message, null);
        var keys = phone.Finish(await relay.WaitSlot(slot, "b", until));
        await Task.Delay(TimeSpan.FromSeconds(4));
        await relay.PutSlot(slot, "ca", phone.MyConfirmation(keys), null);
        Assert.IsTrue(phone.CheckPeer(keys, await relay.WaitSlot(slot, "cb", until)));
        lock (fake.Devices) fake.Devices.Add(("phone-new", "phone", false));
        await pcSide.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsFalse(fake.SlotOpen, "the slot is closed");
    }

    [TestMethod]
    public async Task CodesAreVoidedAndAskedForAKind()
    {
        // Audit M1: DELETE …/codes with the PC's token, the number voided; POST …/codes with {"kind"} only when asked
        // (no body is a phone's code, as before); a relay from before refuses the DELETE (405), said as a RelayException.
        var seen = new List<(string Method, string Path, string? Auth, string Body)>();
        var oldRelay = false;
        var relay = new RelayClient(new HttpClient(new Handler(async r =>
        {
            seen.Add((r.Method.Method, r.RequestUri!.AbsolutePath, r.Headers.Authorization?.ToString(), r.Content == null ? "" : await r.Content.ReadAsStringAsync()));
            var (status, body) = r.Method == HttpMethod.Delete
                ? oldRelay ? (HttpStatusCode.MethodNotAllowed, "{\"error\":\"method_not_allowed\"}") : (HttpStatusCode.OK, "{\"deleted\":2}")
                : (HttpStatusCode.OK, "{\"code\":\"c1\",\"expires\":\"2026-12-23T10:00:00Z\",\"kind\":\"phone\"}");
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        })), new Uri("https://relay.test/"));
        var inbox = Ids.ToText(Ids.New());
        Assert.AreEqual(2, await relay.DeleteCodes(inbox, "t"));
        Assert.AreEqual(("DELETE", $"/v1/inboxes/{inbox}/codes", "Bearer t", ""), seen[^1]);
        Assert.AreEqual("c1", (await relay.NewCode(inbox, "t")).Code);
        Assert.AreEqual("", seen[^1].Body, "no kind asked: no body");
        await relay.NewCode(inbox, "t", default, "pc");
        Assert.AreEqual("{\"kind\":\"pc\"}", seen[^1].Body);
        oldRelay = true;
        var refused = await Assert.ThrowsExceptionAsync<RelayException>(() => relay.DeleteCodes(inbox, "t"));
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, refused.Status);
    }

    [TestMethod]
    public void EveryDeviceButThisPcIsListedAndAnotherPcToldApart()
    {
        // Audit M1: a device that joined as a PC was not listed (the dialog took the phones only), so it could not be removed.
        var devices = new[]
        {
            new RelayDevice("me", "pc", "", "", false),
            new RelayDevice("other", "pc", "", "", false),
            new RelayDevice("p1", "phone", "", "", false),
            new RelayDevice("gone", "pc", "", "", true),
            new RelayDevice("p2", "phone", "", "", true),
        };
        CollectionAssert.AreEqual(new[] { "p1", "other" }, InboxDevices.Listed(devices, "me").Select(d => d.Device).ToArray());
        CollectionAssert.AreEquivalent(new[] { "other" }, InboxDevices.OtherPcs(devices, "me").ToArray());
        Assert.IsTrue(InboxDevices.IsWhole(devices, "me"));
        // A send's answer names the phones only: it says nothing of other PCs.
        Assert.IsFalse(InboxDevices.IsWhole(new[] { new RelayDevice("p1", "phone", "", "", false) }, "me"));
    }
}
