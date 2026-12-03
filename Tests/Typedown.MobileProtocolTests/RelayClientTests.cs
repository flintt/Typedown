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
}
