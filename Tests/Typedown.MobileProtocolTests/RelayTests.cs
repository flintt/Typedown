using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>The PC's relay client against the real relay, with a phone simulated by plain HTTP. Network and an outside
/// service: runs only with TYPELEAF_RELAY_E2E=1 (TYPELEAF_RELAY_URL to point elsewhere).</summary>
[TestClass]
public class RelayTests
{
    [TestMethod]
    public void LimitsPastTheirEndAreNotKnown()
    {
        // A degraded inbox's or a trial's allowance ends at "until": past it the PC must not fit a document to the old one
        // (review 2026-12-23: 1 MB kept after the relay's own allowance was back).
        var now = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
        var degraded = new RelayLimits("free", 1 << 20, 1 << 20, 1, 5, now);
        Assert.IsNull(degraded.Current(now), "at its end");
        Assert.IsNull(degraded.Current(now.AddSeconds(1)), "after it");
        Assert.AreSame(degraded, degraded.Current(now.AddSeconds(-1)), "before it");
        var open = new RelayLimits("free", 2 << 20, 5 << 20, 3, 20, null);
        Assert.AreSame(open, open.Current(now.AddYears(5)), "no end: always known");
    }

    [TestMethod]
    public async Task SendToAPhoneThroughTheRelay()
    {
        if (Environment.GetEnvironmentVariable("TYPELEAF_RELAY_E2E") != "1") { Assert.Inconclusive("set TYPELEAF_RELAY_E2E=1"); return; }
        var baseUri = new Uri(Environment.GetEnvironmentVariable("TYPELEAF_RELAY_URL") ?? "https://send.typeleaf.uk/");
        using var http = new HttpClient();
        var relay = new RelayClient(http, baseUri);
        var inbox = Ids.New(); var pc = Ids.New(); var phone = Ids.New();
        var keyId = Ids.New(); var key = RandomNumberGenerator.GetBytes(32);
        var ib = Ids.ToText(inbox);

        var open = await relay.Open(ib, Ids.ToText(pc));
        var pcToken = open.Token;
        // The relay says the inbox's limits (2026-12-04): a document's at most what all may hold together.
        Assert.IsNotNull(open.Limits);
        Assert.IsTrue(open.Limits.DocumentBytes > 0 && open.Limits.DocumentBytes <= open.Limits.StoredBytes && open.Limits.Days > 0);
        var (code, _) = await relay.NewCode(ib, pcToken);
        var qr = PairingQr.Encode(new JsonObject { ["v"] = 1, ["t"] = "relay", ["name"] = "test", ["url"] = baseUri.ToString(), ["code"] = code,
            ["inbox"] = ib, ["kid"] = Ids.ToText(keyId), ["key"] = System.Buffers.Text.Base64Url.EncodeToString(key) });

        // The phone: decode the QR code and redeem.
        var p = PairingQr.Decode(qr);
        var redeem = await http.PostAsync(new Uri(baseUri, $"v1/inboxes/{ib}/redeem"), new StringContent(
            new JsonObject { ["code"] = (string)p["code"]!, ["device"] = Ids.ToText(phone), ["kind"] = "phone" }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.IsTrue(redeem.IsSuccessStatusCode);
        var phoneToken = (string)JsonNode.Parse(await redeem.Content.ReadAsStringAsync())!["token"]!;

        var (zip, meta) = PackageWriter.Build(new PackageInput(Ids.ToText(Ids.New()), 1, null, null, "标题", null, Ids.ToText(pc), "PC",
            DateTimeOffset.UtcNow, [(1, "标题", "h-1")], "<h1 id=\"h-1\">标题</h1><p>正文</p>", "# 标题\n\n正文\n", []));
        var objectId = Ids.New();
        var blob = ObjectCodec.Seal(ObjectType.Package, inbox, objectId, keyId, key, zip);
        var marker = await relay.Upload(ib, pcToken, Ids.ToText(objectId), blob);
        Assert.AreEqual(open.Limits, RelayLimits.From(marker), "the upload's answer has the same limits");

        using var get = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, $"v1/inboxes/{ib}/objects/{Ids.ToText(objectId)}"));
        get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", phoneToken);
        var downloaded = await (await http.SendAsync(get)).Content.ReadAsByteArrayAsync();
        ReadyMarker.Check(Encoding.UTF8.GetBytes(marker.ToJsonString()), objectId, downloaded);
        var opened = ObjectCodec.Open(downloaded, k => k.AsSpan().SequenceEqual(keyId) ? key : null, inbox, objectId);
        var contents = PackageReader.Read(opened.Plaintext);
        Assert.IsTrue(JsonNode.DeepEquals(meta, contents.Meta));
        Assert.AreEqual("<h1 id=\"h-1\">标题</h1><p>正文</p>", Encoding.UTF8.GetString(contents.Files["content.html"]));

        var devices = await relay.Devices(ib, pcToken);
        Assert.AreEqual(2, devices.Count);
        await relay.Revoke(ib, pcToken, Ids.ToText(phone));
        // A removed device is gone from the list (no tombstone, relay since 2026-12-02), not listed as revoked.
        Assert.IsFalse((await relay.Devices(ib, pcToken)).Any(d => d.Kind == "phone"));
    }

    [TestMethod]
    public async Task PairByCodeThroughTheRelay()
    {
        if (Environment.GetEnvironmentVariable("TYPELEAF_RELAY_E2E") != "1") { Assert.Inconclusive("set TYPELEAF_RELAY_E2E=1"); return; }
        var baseUri = new Uri(Environment.GetEnvironmentVariable("TYPELEAF_RELAY_URL") ?? "https://send.typeleaf.uk/");
        using var http = new HttpClient();
        var relay = new RelayClient(http, baseUri);
        var ib = Ids.ToText(Ids.New());
        var pcToken = await relay.OpenInbox(ib, Ids.ToText(Ids.New()));
        var code = await RelayPairing.NewCodeAsync(relay, ib, pcToken);
        Assert.IsNotNull(code);
        var pcSide = RelayPairing.RunPcAsync(relay, ib, pcToken, code, registration => new JsonObject
        {
            ["v"] = 1, ["t"] = "relay", ["name"] = "test", ["url"] = baseUri.ToString(), ["code"] = registration, ["inbox"] = ib,
            ["kid"] = "k", ["key"] = "AAAA",
        });

        // The phone (A), as the app does it: typed code, pA, pB, cA, cB checked, the bundle opened, the code redeemed.
        var (slot, secret) = PairingCode.Parse(PairingCode.Display(code).ToLowerInvariant());
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
        var until = DateTimeOffset.Now.AddMinutes(2);
        await relay.PutSlot(slot, "a", phone.Message, null);
        var keys = phone.Finish(await relay.WaitSlot(slot, "b", until));
        await relay.PutSlot(slot, "ca", phone.MyConfirmation(keys), null);
        Assert.IsTrue(phone.CheckPeer(keys, await relay.WaitSlot(slot, "cb", until)));
        var bundle = KeyBundle.Open(keys.Ke, slot, await relay.WaitSlot(slot, "k", until));
        Assert.AreEqual(ib, (string)bundle["inbox"]!);
        var redeem = await http.PostAsync(new Uri(baseUri, $"v1/inboxes/{ib}/redeem"), new StringContent(
            new JsonObject { ["code"] = (string)bundle["code"]!, ["device"] = Ids.ToText(Ids.New()), ["kind"] = "phone" }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.IsTrue(redeem.IsSuccessStatusCode);
        await pcSide.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.IsNull(await GetGone(relay, slot), "the slot is closed");
    }

    static async Task<byte[]?> GetGone(RelayClient relay, string slot)
    {
        try { return await relay.GetSlot(slot, "a"); }
        catch (RelayException e) when (e.Code == "gone") { return null; }
    }

    [TestMethod]
    public async Task AWrongCodeSpendsTheSlot()
    {
        if (Environment.GetEnvironmentVariable("TYPELEAF_RELAY_E2E") != "1") { Assert.Inconclusive("set TYPELEAF_RELAY_E2E=1"); return; }
        var baseUri = new Uri(Environment.GetEnvironmentVariable("TYPELEAF_RELAY_URL") ?? "https://send.typeleaf.uk/");
        using var http = new HttpClient();
        var relay = new RelayClient(http, baseUri);
        var ib = Ids.ToText(Ids.New());
        var pcToken = await relay.OpenInbox(ib, Ids.ToText(Ids.New()));
        var code = (await RelayPairing.NewCodeAsync(relay, ib, pcToken))!;
        var pcSide = RelayPairing.RunPcAsync(relay, ib, pcToken, code, _ => new JsonObject());
        var slot = code[..3];
        var wrongSecret = code[3..] == "AAAAA" ? "BBBBB" : "AAAAA";
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, wrongSecret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
        await relay.PutSlot(slot, "a", phone.Message, null);
        var keys = phone.Finish(await relay.WaitSlot(slot, "b", DateTimeOffset.Now.AddMinutes(1)));
        await relay.PutSlot(slot, "ca", phone.MyConfirmation(keys), null);
        await Assert.ThrowsExceptionAsync<ProtocolRejectedException>(() => pcSide);
        Assert.IsNull(await GetGone(relay, slot), "the slot is closed");
    }
}
