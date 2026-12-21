using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>Send to phone as a test double: two phones on the relay, what was asked for kept.</summary>
    internal sealed class FakePhoneHost : IPhoneHost
    {
        public const string Alpha = "01JALPHA0000000000000000AA", Beta = "01JBETA00000000000000000BB";
        public PhoneState State = new()
        {
            Enabled = true, SetUp = true, Transport = "relay", CanChoose = true, Fresh = true,
            Phones = new List<PhoneInfo>
            {
                new() { PhoneId = Alpha, Name = "Pixel 8", LastSeen = "2026-12-16T01:02:03Z", Added = "2026-12-01T00:00:00Z" },
                new() { PhoneId = Beta, Name = "Kitchen tablet", LastSeen = "2026-12-15T10:00:00Z" },
            },
        };
        public readonly List<PhoneSendRequest> Sent = new();
        public readonly List<bool> Refreshes = new();
        public Exception? Fail;
        public List<string> NotReached = new();

        public Task<PhoneState> GetPhonesAsync(bool refresh, CancellationToken ct)
        {
            Refreshes.Add(refresh);
            return Task.FromResult(State);
        }

        public Task<PhoneSendResult> SendAsync(PhoneSendRequest request, CancellationToken ct)
        {
            if (Fail != null) return Task.FromException<PhoneSendResult>(Fail);
            Sent.Add(request);
            return Task.FromResult(new PhoneSendResult { Title = "Title", Bytes = 1234, Transport = State.Transport ?? "relay", NotReached = NotReached, PicturesMadeSmaller = 1 });
        }
    }

    public class PhoneMethodsTests
    {
        private const string D1 = "0123456789abcdef0123456789abcdef";
        private static (Harness h, FakePhoneHost host, List<(string client, PhoneSendRequest request)> sends) Start()
        {
            var host = new FakePhoneHost();
            var sends = new List<(string, PhoneSendRequest)>();
            return (new Harness(PhoneMethods.AddTo(new MethodTable(BuildTypes.Application), host, (client, request, _) => sends.Add((client, request)))), host, sends);
        }

        private static void Valid(string def, JToken? instance)
        {
            var r = SchemaTests.EvaluateFor(def, instance);
            Assert.True(r.valid, $"{def}: {r.errors}\n{instance}");
        }

        private static string Kind(JObject reply) => (string)reply["error"]!["data"]!["kind"]!;

        [Fact]
        public async Task List_gives_the_phones_by_name_with_when_last_seen()
        {
            var (h, host, _) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneRead);
            var got = await h.CallAsync("phone.list", new JObject());
            Valid("phone.list.result", got["result"]);
            var r = got["result"]!;
            Assert.True((bool)r["enabled"]!);
            Assert.Equal("relay", (string)r["transport"]!);
            Assert.Equal(new[] { "Pixel 8", "Kitchen tablet" }, r["phones"]!.Select(p => (string)p["name"]!));
            Assert.NotEqual(JTokenType.Null, r["phones"]![0]!["lastSeen"]!.Type);
            Assert.Equal(JTokenType.Null, r["phones"]![1]!["added"]!.Type);
            Assert.True(host.Refreshes.Last());
            await h.CallAsync("phone.list", new JObject { ["refresh"] = false });
            Assert.False(host.Refreshes.Last());
        }

        [Fact]
        public async Task The_note_is_given_with_a_choice_too_naming_the_phones_that_take_everything()
        {
            var (h, host, _) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneRead);
            var plain = (await h.CallAsync("phone.list", new JObject()))["result"]!;
            Assert.Null(plain["chooseNote"]);
            // Own storage with an older phone among them: a choice still, and the note says which phone takes every document.
            host.State.CanChoose = true;
            host.State.ChooseNote = "Kitchen tablet cannot be left out yet";
            var got = await h.CallAsync("phone.list", new JObject());
            Valid("phone.list.result", got["result"]);
            Assert.True((bool)got["result"]!["canChoose"]!);
            Assert.Equal("Kitchen tablet cannot be left out yet", (string)got["result"]!["chooseNote"]!);
        }

        [Fact]
        public async Task Each_needs_its_own_scope()
        {
            var (h, _, _) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneRead);
            var send = await h.CallAsync("phone.send", new JObject { ["documentId"] = D1 });
            Assert.Equal("scope_required", Kind(send));
            Assert.Equal(Scopes.PhoneSend, (string)send["error"]!["data"]!["scope"]!);
        }

        [Fact]
        public async Task A_document_goes_to_every_phone_and_the_client_is_named()
        {
            var (h, host, sends) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneSend);
            var got = await h.CallAsync("phone.send", new JObject { ["documentId"] = D1 });
            Valid("phone.send.result", got["result"]);
            var r = got["result"]!;
            Assert.Equal("sent", (string)r["status"]!);
            Assert.True((bool)r["allPhones"]!);
            Assert.Equal(new[] { "Pixel 8", "Kitchen tablet" }, r["to"]!.Select(p => (string)p["name"]!));
            Assert.Equal(1, (int)r["picturesMadeSmaller"]!);
            Assert.Null(host.Sent[0].To);
            Assert.Equal(D1, host.Sent[0].DocumentId);
            Assert.Equal("tests", sends.Single().client);
            // The send itself reads the list as known: no network request before it.
            Assert.DoesNotContain(true, host.Refreshes);
        }

        [Fact]
        public async Task Phones_are_named_by_name_or_id_and_all_of_them_is_every_phone()
        {
            var (h, host, _) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneSend);
            var got = await h.CallAsync("phone.send", new JObject { ["path"] = "/home/a/notes.md", ["phones"] = new JArray("  kitchen TABLET ") });
            Valid("phone.send.result", got["result"]);
            Assert.Equal(new[] { FakePhoneHost.Beta }, host.Sent[0].To);
            Assert.False((bool)got["result"]!["allPhones"]!);
            Assert.Equal("/home/a/notes.md", (string)got["result"]!["path"]!);
            await h.CallAsync("phone.send", new JObject { ["documentId"] = D1, ["phones"] = new JArray(FakePhoneHost.Alpha.ToLowerInvariant(), "Kitchen tablet") });
            Assert.Null(host.Sent[1].To);
            // A chosen phone the relay no longer had: not reached, the rest sent to.
            host.NotReached = new List<string> { FakePhoneHost.Alpha };
            got = await h.CallAsync("phone.send", new JObject { ["documentId"] = D1, ["phones"] = new JArray("Pixel 8") });
            Assert.Empty((JArray)got["result"]!["to"]!);
            Assert.Equal("Pixel 8", (string)got["result"]!["notReached"]![0]!["name"]!);
        }

        [Fact]
        public async Task What_only_the_person_can_fix_is_refused_before_anything_is_sent()
        {
            var (h, host, sends) = Start();
            await using var _ = h;
            await h.InitializeAsync(Scopes.PhoneSend);
            async Task<JObject> Send(JObject p) { var r = await h.CallAsync("phone.send", p); Valid("error", r["error"]); return r; }

            var unknown = await Send(new JObject { ["documentId"] = D1, ["phones"] = new JArray("Nokia") });
            Assert.Equal("phone_not_found", Kind(unknown));
            Assert.Equal(-32033, (int)unknown["error"]!["code"]!);
            Assert.Equal(2, ((JArray)unknown["error"]!["data"]!["phones"]!).Count);
            host.State.Phones.Add(new PhoneInfo { PhoneId = "01JTWIN000000000000000000C", Name = "Pixel 8" });
            var twin = await Send(new JObject { ["documentId"] = D1, ["phones"] = new JArray("Pixel 8") });
            Assert.Equal("ambiguous", (string)twin["error"]!["data"]!["reason"]!);
            host.State.Phones.RemoveAt(2);

            host.State.CanChoose = false;
            host.State.ChooseNote = "The relay cannot";
            var noChoice = await Send(new JObject { ["documentId"] = D1, ["phones"] = new JArray("Pixel 8") });
            Assert.Equal("phone_send_failed", Kind(noChoice));
            Assert.Equal("choiceUnavailable", (string)noChoice["error"]!["data"]!["reason"]!);
            host.State.CanChoose = true;

            host.State.Enabled = false;
            Assert.Equal("send_to_phone_off", Kind(await Send(new JObject { ["documentId"] = D1 })));
            host.State.Enabled = true;
            host.State.SetUp = false;
            Assert.Equal("phone_setup_required", Kind(await Send(new JObject { ["documentId"] = D1 })));
            host.State.SetUp = true;
            var phones = host.State.Phones;
            host.State.Phones = new List<PhoneInfo>();
            Assert.Equal("no_phones", Kind(await Send(new JObject { ["documentId"] = D1 })));
            host.State.Phones = phones;

            Assert.Equal("invalid_params", Kind(await Send(new JObject())));
            Assert.Equal("invalid_params", Kind(await Send(new JObject { ["documentId"] = D1, ["path"] = "/a.md" })));
            Assert.Equal("notAbsolute", (string)(await Send(new JObject { ["path"] = "notes.md" }))["error"]!["data"]!["reason"]!);
            Assert.Equal("invalid_params", Kind(await Send(new JObject { ["documentId"] = D1, ["phones"] = new JArray() })));
            Assert.Empty(host.Sent);
            Assert.Empty(sends);

            // A failed send: its reason, and what the app said.
            host.Fail = PhoneMethods.Failed("rateLimited", "The relay is busy.", 12.2);
            var failed = await Send(new JObject { ["documentId"] = D1 });
            Assert.Equal("phone_send_failed", Kind(failed));
            Assert.Equal(13, (int)failed["error"]!["data"]!["retryAfterSeconds"]!);
            Assert.Equal("The relay is busy.", (string)failed["error"]!["data"]!["said"]!);
            Assert.Empty(sends);
        }

        [Fact]
        public void Paths_on_both_platforms_are_absolute()
        {
            // Through the method: a relative path is refused, Windows and Unix absolute ones go.
            foreach (var path in new[] { @"C:\Users\a\n.md", "C:/a/n.md", @"\\server\share\n.md", "/home/a/n.md" })
                Assert.True(Accepted(path), path);
            foreach (var path in new[] { "n.md", @"a\n.md", "C:n.md" })
                Assert.False(Accepted(path), path);

            static bool Accepted(string path)
            {
                var host = new FakePhoneHost();
                var table = PhoneMethods.AddTo(new MethodTable(BuildTypes.Application), host);
                var session = new AutomationSession(new ServerInfo(), table);
                session.HandleRequestAsync(new JsonRpcRequest("system.initialize", 1, Harness.InitParams(Scopes.PhoneSend)), CancellationToken.None).GetAwaiter().GetResult();
                try
                {
                    session.HandleRequestAsync(new JsonRpcRequest("phone.send", 2, new JObject { ["path"] = path }), CancellationToken.None).GetAwaiter().GetResult();
                    return true;
                }
                catch (AutomationException e) when (e.Kind == AutomationErrorKind.invalid_params) { return false; }
            }
        }
    }
}
