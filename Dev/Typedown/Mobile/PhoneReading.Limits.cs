using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.MobileProtocol;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// The relay's limits (protocol §9, "limits"; the relay sends them since 2026-12-05): the latest the relay told this
    /// inbox are kept in the state ("limits", no secret; an older build ignores the field), a document over the limit per
    /// document has its pictures packed smaller in steps (RelayFit) and is said plainly when it still does not fit, the
    /// relay's refusals of a limit are said with its numbers, and the Phone reading dialog says the allowance. A relay that
    /// says none (older): as before - the pictures within a fixed budget, the refusals in general words.
    /// What Typedown says names no tier and no end date (the relay gives Typedown its free limits, with no end): only
    /// the numbers.
    /// </summary>
    internal static partial class PhoneReading
    {
        private static bool IsTypedown => Typedown.Automation.Brand.Name == "Typedown"; // brand-ok

#if AUTOMATION_TEST_HOST
        // The limits the relay is taken to have said (phone.limits): small ones for the cases, which the relay's own
        // never are. Null: the relay's.
        private static RelayLimits testLimits;
        // The test phone's token and the object last sent, for phone.fetchSent (the stand-in phone's download).
        private static string testPhoneToken;
        private static string lastSentObject;
        // Every test phone's token, by device (PR46-PR48: two phones, each looking with its own).
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> testPhoneTokens = new();
        // phone.relay: new inboxes on this relay rather than the build's (the second revision is on the staging relay).
        private static Uri testRelay;

        /// <summary>A test phone's device record (protocol §4.5), sealed with the inbox's key and uploaded with its token.</summary>
        private static async Task PutTestRecordAsync(Inbox inbox, string device, string name)
        {
            var body = DeviceRecord.Body(device, "phone", name, PackageWriter.Time(DateTimeOffset.UtcNow), new[] { Features.To });
            var blob = ObjectCodec.Seal(ObjectType.Device, Ids.FromText(inbox.Id), Ids.FromText(device), Ids.FromText(inbox.KeyId), inbox.Key, body);
            await new RelayClient(http, new Uri(inbox.Url)).PutRecord(inbox.Id, testPhoneTokens[device], blob);
        }

        private static async Task<string> TestRecordAsync(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("not a JSON object");
            await PutTestRecordAsync(await EnsureInboxAsync(), Str(o["device"]), Str(o["name"]) ?? "");
            return "recorded";
        }

        // The relay QR code the dialog showed last (its payload), for phone.joinShown (PR54).
        private static JsonObject lastRelayQr;

        /// <summary>A test phone joins by the relay QR code the dialog shows, as a phone scanning it does - with the device
        /// id given (one removed before, pairing again: PR54) or a new one - and uploads its record. Returns its id.</summary>
        private static async Task<string> JoinShownAsync(string json)
        {
            var o = (string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json) as JsonObject) ?? new JsonObject();
            return await JoinByPayloadAsync(lastRelayQr ?? throw new InvalidOperationException("no relay QR code shown"), o);
        }

        /// <summary>Someone without the code writes into a pairing code's slot first (JSON {"code"}, the code as shown): 65
        /// bytes that are no point, as anyone may (audit L1, PR58). "written", or the relay's refusal.</summary>
        private static async Task<string> SpoilCodeAsync(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("not a JSON object");
            var (slot, _) = PairingCode.Parse(Str(o["code"]));
            var inbox = await EnsureInboxAsync();
            await new RelayClient(http, new Uri(inbox.Url)).PutSlot(slot, "a", new byte[65], null);
            return "written";
        }

        /// <summary>A test phone pairs by the 8-letter code (JSON {"code","name"}), as the app does (protocol §8.3): the
        /// handshake, the key bundle opened, its registration code redeemed, its record uploaded with the name. Its device
        /// id (PR58).</summary>
        private static async Task<string> JoinByCodeAsync(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("not a JSON object");
            var (slot, secret) = PairingCode.Parse(Str(o["code"]));
            var inbox = await EnsureInboxAsync();
            var relay = new RelayClient(http, new Uri(inbox.Url));
            var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
            var until = DateTimeOffset.Now.AddMinutes(3);
            await relay.PutSlot(slot, "a", phone.Message, null);
            var keys = phone.Finish(await relay.WaitSlot(slot, "b", until));
            await relay.PutSlot(slot, "ca", phone.MyConfirmation(keys), null);
            if (!phone.CheckPeer(keys, await relay.WaitSlot(slot, "cb", until))) throw new InvalidOperationException("the PC's confirmation does not match");
            return await JoinByPayloadAsync(KeyBundle.Open(keys.Ke, slot, await relay.WaitSlot(slot, "k", until)), new JsonObject { ["name"] = Str(o["name"]) });
        }

        /// <summary>A test phone joins by a relay QR code's payload (or a pairing code's bundle, the same), its record
        /// uploaded when <paramref name="o"/> names it. Its device id.</summary>
        private static async Task<string> JoinByPayloadAsync(JsonObject qr, JsonObject o)
        {
            var device = Str(o["device"]) ?? Ids.ToText(Ids.New());
            var body = new JsonObject { ["code"] = Str(qr["code"]), ["device"] = device, ["kind"] = "phone" };
            using var content = new System.Net.Http.StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(new Uri(new Uri(Str(qr["url"])), $"v1/inboxes/{Str(qr["inbox"])}/redeem"), content);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("redeem: " + (int)response.StatusCode);
            testPhoneToken = Str((JsonNode.Parse(await response.Content.ReadAsStringAsync()) as JsonObject)?["token"]);
            testPhoneTokens[device] = testPhoneToken;
            // Sealed with the key the code gave (the one after a removal's change).
            var name = Str(o["name"]) ?? "";
            if (name.Length > 0)
            {
                var record = DeviceRecord.Body(device, "phone", name, PackageWriter.Time(DateTimeOffset.UtcNow), new[] { Features.To });
                var blob = ObjectCodec.Seal(ObjectType.Device, Ids.FromText(Str(qr["inbox"])), Ids.FromText(device), Ids.FromText(Str(qr["kid"])),
                    System.Buffers.Text.Base64Url.DecodeFromChars(Str(qr["key"])), record);
                await new RelayClient(http, new Uri(Str(qr["url"]))).PutRecord(Str(qr["inbox"]), testPhoneToken, blob);
            }
            return device;
        }

        /// <summary>A registration code redeemed by a new test device (JSON {"code","kind"}; the code the dialog showed last
        /// and "phone" by default): {"status", "device"} - 200 with the device now in the inbox, else the relay's refusal
        /// (PR57: a code shown before the QR code was put away or replaced is void).</summary>
        private static async Task<string> RedeemCodeAsync(string json)
        {
            var o = (string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json) as JsonObject) ?? new JsonObject();
            var inbox = await EnsureInboxAsync();
            var device = Ids.ToText(Ids.New());
            var body = new JsonObject { ["code"] = Str(o["code"]) ?? Str(lastRelayQr?["code"]), ["device"] = device, ["kind"] = Str(o["kind"]) ?? "phone" };
            using var content = new System.Net.Http.StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(new Uri(new Uri(inbox.Url), $"v1/inboxes/{inbox.Id}/redeem"), content);
            if (response.IsSuccessStatusCode)
                testPhoneTokens[device] = Str((JsonNode.Parse(await response.Content.ReadAsStringAsync()) as JsonObject)?["token"]);
            return new JsonObject { ["status"] = (int)response.StatusCode, ["device"] = device }.ToJsonString();
        }

        /// <summary>A device joins the inbox as a PC, by a code this PC asks for a PC (the relay's {"kind":"pc"}, audit M1):
        /// what a code redeemed as a PC by whoever saw it left before the relay checked the kind. Its id (PR57).</summary>
        private static async Task<string> JoinAsPcAsync()
        {
            var inbox = await EnsureInboxAsync();
            var (code, _) = await new RelayClient(http, new Uri(inbox.Url)).NewCode(inbox.Id, inbox.Token, default, "pc");
            var answer = JsonNode.Parse(await RedeemCodeAsync(new JsonObject { ["code"] = code, ["kind"] = "pc" }.ToJsonString())) as JsonObject;
            if ((int?)answer?["status"] != 200) throw new InvalidOperationException("redeem as a PC: " + answer?["status"]);
            return Str(answer["device"]);
        }

        /// <summary>What the relay answers a test phone listing an inbox (JSON {"url","inbox","device"}): "200", or the
        /// refusal's status (PR55: the inbox a start over left, its phones removed - 401).</summary>
        private static async Task<string> StatusInAsync(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("not a JSON object");
            try { await new RelayClient(http, new Uri(Str(o["url"]))).Objects(Str(o["inbox"]), testPhoneTokens[Str(o["device"])]); return "200"; }
            catch (RelayException ex) { return ((int)ex.Status).ToString(System.Globalization.CultureInfo.InvariantCulture); }
        }

        /// <summary>The ids of the objects the relay lists to a test phone, with its own token (JSON array).</summary>
        private static async Task<string> VisibleToAsync(string device)
        {
            var inbox = await EnsureInboxAsync();
            var objects = await new RelayClient(http, new Uri(inbox.Url)).Objects(inbox.Id, testPhoneTokens[device]);
            return new JsonArray(objects.Select(o => (JsonNode)Str(o["id"])).ToArray()).ToJsonString();
        }
#endif

        /// <summary>The relay a new inbox is opened on: the build's; in the test host, phone.relay's when set.</summary>
        private static Uri NewInboxRelay =>
#if AUTOMATION_TEST_HOST
            testRelay ??
#endif
            RelayUri;

        /// <summary>The relay inbox's limits as last told (the state, in memory on a window's thread); null on own storage,
        /// from a relay that has not said them, or past the end they were told with.</summary>
        private static RelayLimits KnownLimits()
        {
#if AUTOMATION_TEST_HOST
            if (testLimits != null) return testLimits.Current(DateTimeOffset.Now);
#endif
            // Past their end (a trial's or a degraded inbox's), not known any more: nothing fitted to them, nothing refused
            // by them before the relay is asked; its answer tells the new ones (NoteLimits).
            return StateLimits(ReadStateQuietly())?.Current(DateTimeOffset.Now);
        }

        private static RelayLimits StateLimits(JsonObject state) =>
            state == null || Str(state["t"]) is "webdav" or "s3" ? null : RelayLimits.From(state);

        /// <summary>Limits the relay said in an answer (or a refusal), kept in the state when they changed: in memory at
        /// once, the file written on the thread pool (not waited for).</summary>
        private static void NoteLimits(Inbox inbox, RelayLimits limits)
        {
            if (limits == null || inbox?.Own != null) return;
            var state = ReadStateQuietly();
            if (state != null && Str(state["inbox"]) == inbox.Id && StateLimits(state) == limits) return;
            Log.Debug($"phone reading: the relay's limits: {limits.Tier}, {limits.DocumentBytes} bytes a document, {limits.StoredBytes} in all, {limits.Days} days, {limits.PerDay} a day{(limits.Until is { } u ? ", until " + PackageWriter.Time(u) : "")}");
            var json = limits.ToJson();
            _ = UpdateStateAsync(inbox.Id, s => s["limits"] = json.DeepClone(), "the relay's limits");
        }

        // ------------------------------------------------------------------------------------------- the texts

        private static string Mb(long bytes, bool up = false) =>
            RelayFit.Megabytes(bytes, up).ToString("0.#", Locale.Culture);

        /// <summary>" (Pro)" after the limit, as the relay names the tier (Typedown: nothing - it has the one allowance).</summary>
        private static string TierPart(RelayLimits limits) =>
            IsTypedown || string.IsNullOrEmpty(limits.Tier) ? "" : string.Format(F("limitTier"), char.ToUpperInvariant(limits.Tier[0]) + limits.Tier[1..]);

        /// <summary>The dialog's line: "Relay: up to 10 MB per document, kept 7 days" (an edition: ", until 2027/1/1" when the
        /// allowance has an end).</summary>
        internal static string AllowanceText(RelayLimits limits) =>
            limits.Until is { } until && !IsTypedown
                ? string.Format(F("relayAllowanceUntil"), Mb(limits.DocumentBytes), limits.Days, FormatCulture.ShortDate(until, Locale.Culture))
                : string.Format(F("relayAllowance"), Mb(limits.DocumentBytes), limits.Days);

        private static string TooLargeText(long bytes, RelayLimits limits) =>
            string.Format(F("limitTooLarge"), Mb(bytes, up: true), Mb(limits.DocumentBytes), TierPart(limits));

        /// <summary>A refusal of a limit said with the relay's numbers (null: none in it - the general words then).</summary>
        private static string LimitRefusal(RelayException r)
        {
            if (RelayLimits.From(r.Detail) is not { } limits) return null;
            return r.Code switch
            {
                // (A send's own refusal is a DocumentTooLargeException by then, with the document's size.)
                "file_too_large" => string.Format(F("tooLarge"), Mb(limits.DocumentBytes)),
                "quota_exceeded" => string.Format(F("limitStorageFull"), Mb(Math.Max(0, Number(r.Detail?["left"]) ?? 0)), Mb(limits.StoredBytes), limits.Days),
                // The day's uploads (a burst says a number of seconds instead).
                "rate_limited" when Str(r.Detail?["retry_after"]) == "tomorrow" => string.Format(F("limitPerDay"), limits.PerDay),
                _ => null,
            };
        }

        /// <summary>The document does not fit the relay's limit, even with its pictures made smaller: said with both sizes.</summary>
        private sealed class DocumentTooLargeException(long bytes, RelayLimits limits)
            : Exception($"the document is {bytes} bytes sealed, the relay takes {limits.DocumentBytes}")
        {
            public long Bytes { get; } = bytes;
            public RelayLimits Limits { get; } = limits;
        }

        // ------------------------------------------------------------------------------------ fitting the document

        /// <summary>
        /// The document sealed to fit <paramref name="limits"/> (null: sealed as it is). Over the limit per document, its
        /// pictures are packed again from the originals at the next RelayFit step (smaller and more compressed each time)
        /// until it fits; the page, its text and formulas are never changed but for the pictures' names (a PNG written as
        /// a JPEG is assets/2.jpg). Throws DocumentTooLargeException when the last step is not enough. Off the window's
        /// thread. Returns the sealed object and how many pictures were made smaller.
        /// </summary>
        private static async Task<(byte[] Sealed, int Shrunk)> FitAsync(string html, IReadOnlyList<PackageResource> resources,
            RelayLimits limits, Func<string, IReadOnlyList<PackageResource>, byte[]> seal)
        {
            var sealedObject = seal(html, resources);
            var step = -1;
            var shrunk = 0;
            var current = resources;
            while (true)
            {
                var pictureBytes = current.Where(r => RelayFit.Shrinkable(r.Type)).Sum(r => (long)r.Body.Length);
                var (action, next) = RelayFit.Next(sealedObject.Length, limits?.DocumentBytes, pictureBytes, step);
                if (action == FitAction.Send) return (sealedObject, shrunk);
                if (action == FitAction.TooLarge)
                {
                    Log.Debug($"phone reading: {sealedObject.Length} bytes after step {step}, the relay takes {limits.DocumentBytes}: too large");
                    throw new DocumentTooLargeException(sealedObject.Length, limits);
                }
                step = next;
                var (pageHtml, smaller, count) = await ShrinkAsync(html, resources, RelayFit.Steps[step]);
                current = smaller;
                shrunk = count;
                var before = sealedObject.Length;
                sealedObject = seal(pageHtml, smaller);
                Log.Debug($"phone reading: pictures packed smaller (step {step}: {RelayFit.Steps[step].MaxSide} px, quality {RelayFit.Steps[step].Quality}): {before} -> {sealedObject.Length} bytes, {count} pictures, the relay takes {limits.DocumentBytes}");
            }
        }

        /// <summary>Every raster picture of the originals at this step (a picture that comes out no smaller kept as it
        /// is), the page's references renamed to match; how many were changed.</summary>
        private static async Task<(string Html, List<PackageResource> Resources, int Changed)> ShrinkAsync(string html, IReadOnlyList<PackageResource> originals, ShrinkStep step)
        {
            var result = new List<PackageResource>(originals.Count);
            var changed = 0;
            foreach (var r in originals)
            {
                if (!RelayFit.Shrinkable(r.Type)) { result.Add(r); continue; }
                (byte[] Body, string Type, string Ext)? smaller = null;
                try { smaller = await ReencodeAsync(r.Body, step); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", $"a picture not packed smaller ({r.Path}): {ex.Message}"); }
                if (smaller is not { } s || s.Body.Length >= r.Body.Length) { result.Add(r); continue; }
                var dot = r.Path.LastIndexOf('.');
                var path = (dot > r.Path.LastIndexOf('/') ? r.Path[..dot] : r.Path) + s.Ext;
                // Written by Prepare as src="assets/N.ext" (an XML attribute, double quotes): only those are renamed.
                if (path != r.Path) html = html.Replace("\"" + r.Path + "\"", "\"" + path + "\"", StringComparison.Ordinal);
                result.Add(new PackageResource(path, s.Body, s.Type, r.Variant));
                changed++;
            }
            return (html, result, changed);
        }

        /// <summary>A picture decoded and written again at the step's size and quality (its orientation as the camera
        /// said it, applied): a JPEG, or a PNG when it has see-through parts. Null when it cannot be read.</summary>
        private static async Task<(byte[] Body, string Type, string Ext)?> ReencodeAsync(byte[] body, ShrinkStep step)
        {
            using var input = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(input))
            {
                writer.WriteBytes(body);
                await writer.StoreAsync();
                writer.DetachStream();
            }
            input.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(input);
            if (decoder.FrameCount != 1) return null; // a picture that moves stays as it is
            var (w, h) = RelayFit.Scaled((int)decoder.PixelWidth, (int)decoder.PixelHeight, step);
            var transform = new BitmapTransform { ScaledWidth = (uint)w, ScaledHeight = (uint)h, InterpolationMode = BitmapInterpolationMode.Fant };
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform,
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
            var bytes = pixels.DetachPixelData();
            // Scaled first, then turned: a picture turned a quarter has its sides the other way round.
            var turned = decoder.OrientedPixelWidth != decoder.PixelWidth;
            var (outW, outH) = turned ? (h, w) : (w, h);
            if (bytes.Length != outW * outH * 4) return null;
            var seeThrough = false;
            for (var i = 3; i < bytes.Length; i += 4) if (bytes[i] != 255) { seeThrough = true; break; }

            using var output = new InMemoryRandomAccessStream();
            BitmapEncoder encoder;
            if (seeThrough)
            {
                encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, (uint)outW, (uint)outH, 96, 96, bytes);
            }
            else
            {
                var options = new BitmapPropertySet { { "ImageQuality", new BitmapTypedValue(step.Quality / 100.0f, global::Windows.Foundation.PropertyType.Single) } };
                encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output, options);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)outW, (uint)outH, 96, 96, bytes);
            }
            await encoder.FlushAsync();
            var result = new byte[output.Size];
            using (var reader = new DataReader(output.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)output.Size);
                reader.ReadBytes(result);
            }
            return seeThrough ? (result, "image/png", ".png") : (result, "image/jpeg", ".jpg");
        }

#if AUTOMATION_TEST_HOST
        /// <summary>phone.limits: the relay taken to have said these (its "limits" object as JSON); "" for the relay's own.</summary>
        private static void SetTestLimits(string json)
        {
            testLimits = string.IsNullOrEmpty(json) ? null : RelayLimits.From(new JsonObject { ["limits"] = JsonNode.Parse(json) });
            Log.Debug("phone reading: test limits " + (testLimits == null ? "off" : $"{testLimits.DocumentBytes} bytes a document"));
        }

        /// <summary>phone.fetchSent: the object last sent, downloaded with the test phone's token and opened with the inbox's
        /// key, as the phone does - its package's summary (JSON) in phone.testPhone.</summary>
        /// <param name="objectId">The object to fetch (a batch's, from phone.batch); none: the one sent last.</param>
        private static async Task FetchSentForTests(string objectId = null)
        {
            testPhone = null;
            try
            {
                var lastSentObject = string.IsNullOrEmpty(objectId) ? PhoneReading.lastSentObject : objectId;
                if (testPhoneToken == null || lastSentObject == null) throw new InvalidOperationException("no test phone or nothing sent");
                var inbox = await EnsureInboxAsync();
                using var get = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, new Uri(new Uri(inbox.Url), $"v1/inboxes/{inbox.Id}/objects/{lastSentObject}"));
                get.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", testPhoneToken);
                using var response = await http.SendAsync(get);
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException("download: " + (int)response.StatusCode);
                var blob = await response.Content.ReadAsByteArrayAsync();
                var opened = ObjectCodec.Open(blob, kid => Ids.ToText(kid) == inbox.KeyId ? inbox.Key : null, Ids.FromText(inbox.Id), Ids.FromText(lastSentObject));
                var package = PackageReader.Read(opened.Plaintext);
                var resources = new JsonArray();
                foreach (var r in package.Meta["resources"]?.AsArray() ?? new JsonArray())
                    resources.Add(new JsonObject { ["path"] = Str(r?["path"]), ["type"] = Str(r?["type"]), ["size"] = Number(r?["size"]) });
                testPhone = new JsonObject
                {
                    ["bytes"] = blob.Length, ["title"] = Str(package.Meta["title"]), ["resources"] = resources,
                    ["doc"] = Str(package.Meta["doc"]), ["version"] = Number(package.Meta["version"]),
                    ["html"] = System.Text.Encoding.UTF8.GetString(package.Files["content.html"]),
                    ["source"] = System.Text.Encoding.UTF8.GetString(package.Files["source.md"]),
                }.ToJsonString();
            }
            catch (Exception ex) { testPhone = "error: " + ex.Message; }
        }
#endif
    }
}
#endif
