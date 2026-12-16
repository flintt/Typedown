using System.Linq;
using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>typedownctl against a real pipe server and the fake host.</summary>
    public class CliTests : IAsyncLifetime
    {
        private readonly string endpoint = "td-cli-" + Guid.NewGuid().ToString("N");
        private readonly FakeHost host = new();
        private readonly FakeViewHost view = new();
        private readonly FakePhoneHost phones = new();
        private AutomationServer server = null!;
        private FakeDocument doc = null!;

        public Task InitializeAsync()
        {
            var info = new ServerInfo { Version = "1.2.30", Platform = "test" };
            server = new AutomationServer(() => new PlainPipeListener(endpoint),
                () => new AutomationSession(info, PhoneMethods.AddTo(ViewMethods.AddTo(DocumentMethods.AddTo(new MethodTable(BuildTypes.Application), host, info.InstanceId), view), phones)), info.MaxMessageBytes);
            doc = host.Add("# Title\n\nold text\n", "/tmp/a.md");
            server.Start();
            return Task.CompletedTask;
        }

        public Task DisposeAsync() => server.StopAsync();

        private Task<(int exit, string stdout, string stderr)> Run(string stdin, params string[] args) => RunWith(null, stdin, args);

        // As Run, with the environment variables the CLI reads given here (none set unless named).
        private async Task<(int exit, string stdout, string stderr)> RunWith(System.Collections.Generic.IDictionary<string, string>? environment, string stdin, params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var all = new System.Collections.Generic.List<string>(args) { "--endpoint", endpoint, "--client-id", "5c05cf79-35ef-4ff5-9dce-cf3fcb63b42c" };
            string? Variable(string name) => environment != null && environment.TryGetValue(name, out var v) ? v : null;
            var exit = await new Cli.Cli(new StringReader(stdin), output, error, environment: Variable).RunAsync(all.ToArray()).WaitAsync(TimeSpan.FromSeconds(20));
            return (exit, output.ToString(), error.ToString());
        }

        [Fact]
        public async Task Phones_and_send_to_phone()
        {
            var (exit, stdout, _) = await Run("", "--json", "phones");
            Assert.Equal(0, exit);
            Assert.Equal(2, JObject.Parse(stdout)["phones"]!.Count());
            Assert.True(phones.Refreshes.Last());
            (exit, _, _) = await Run("", "phones", "--known");
            Assert.False(phones.Refreshes.Last());
            (exit, stdout, _) = await Run("", "--json", "send-to-phone", doc.DocumentId, "--phones", "Kitchen tablet, Pixel 8");
            Assert.Equal(0, exit);
            Assert.True((bool)JObject.Parse(stdout)["allPhones"]!);
            (exit, stdout, _) = await Run("", "--json", "send-to-phone", "--path", "/tmp/notes.md", "--phones", "Pixel 8");
            Assert.Equal(0, exit);
            Assert.Equal(new[] { FakePhoneHost.Alpha }, phones.Sent.Last().To);
            Assert.EndsWith("notes.md", phones.Sent.Last().Path);
            (exit, _, _) = await Run("", "send-to-phone", doc.DocumentId, "--path", "/tmp/notes.md");
            Assert.Equal(Cli.Cli.Usage, exit);
            (exit, _, _) = await Run("", "send-to-phone", doc.DocumentId, "--phones", "Nokia");
            Assert.Equal(Cli.Cli.NotFound, exit);
            phones.State.Enabled = false;
            (exit, stdout, _) = await Run("", "--json", "send-to-phone", doc.DocumentId);
            Assert.Equal(Cli.Cli.NotSent, exit);
            Assert.Equal("send_to_phone_off", (string)JObject.Parse(stdout)["error"]!["data"]!["kind"]!);
        }

        [Fact]
        public async Task Reads_print_one_json_value()
        {
            var (exit, stdout, _) = await Run("", "--json", "documents");
            Assert.Equal(0, exit);
            var documents = JObject.Parse(stdout)["documents"]!;
            Assert.Equal(doc.DocumentId, (string)documents[0]!["documentId"]!);
            (exit, stdout, _) = await Run("", "get", doc.DocumentId, "--latest", "--text");
            Assert.Equal(0, exit);
            Assert.Equal("# Title\n\nold text\n", stdout);
            (exit, stdout, _) = await Run("", "--json", "status");
            Assert.Equal("1.2.30", (string)JObject.Parse(stdout)["version"]!);
        }

        [Fact]
        public async Task Replace_from_stdin_then_a_stale_revision_is_a_conflict()
        {
            var (exit, stdout, _) = await Run("# Title\n\nnew text\n", "--json", "replace", doc.DocumentId, "--base-revision", "0", "--stdin");
            Assert.Equal(0, exit);
            Assert.Equal(1, (int)JObject.Parse(stdout)["revision"]!);
            Assert.Equal("# Title\n\nnew text\n", doc.Text);
            (exit, stdout, var stderr) = await Run("x\n", "--json", "replace", doc.DocumentId, "--base-revision", "0", "--stdin");
            Assert.Equal(Cli.Cli.Conflict, exit);
            Assert.Equal("revision_conflict", (string)JObject.Parse(stdout)["error"]!["data"]!["kind"]!);
            Assert.Contains("revision_conflict", stderr);
        }

        [Fact]
        public async Task Reveal_change_asks_for_the_change_to_be_scrolled_into_view()
        {
            var (exit, _, _) = await Run("", "replace-text", doc.DocumentId, "--base-revision", "0", "--find", "old", "--replacement", "new", "--expected-count", "1", "--reveal-change");
            Assert.Equal(0, exit);
            Assert.True(doc.LastApply!.ScrollToChange);
            Assert.Equal(Reveal.Document, host.Reveals[^1]);
            (exit, _, _) = await Run("", "replace-text", doc.DocumentId, "--base-revision", "1", "--find", "new", "--replacement", "old", "--expected-count", "1", "--reveal");
            Assert.Equal(0, exit);
            Assert.False(doc.LastApply!.ScrollToChange);
            (exit, _, _) = await Run("", "replace-text", doc.DocumentId, "--base-revision", "2", "--find", "old", "--replacement", "new", "--expected-count", "1", "--reveal", "--reveal-change");
            Assert.Equal(Cli.Cli.Usage, exit);
            Assert.Equal(2, doc.Revision);
        }

        [Fact]
        public async Task Replace_text_counts_and_crlf_needs_lf()
        {
            var (exit, _, _) = await Run("", "replace-text", doc.DocumentId, "--base-revision", "0", "--find", "text", "--replacement", "words", "--expected-count", "2");
            Assert.Equal(Cli.Cli.Conflict, exit);
            (exit, _, _) = await Run("", "replace-text", doc.DocumentId, "--base-revision", "0", "--find", "text", "--replacement", "words", "--expected-count", "1");
            Assert.Equal(0, exit);
            Assert.Equal("# Title\n\nold words\n", doc.Text);
            (exit, _, _) = await Run("a\r\nb\r\n", "replace", doc.DocumentId, "--base-revision", "1", "--stdin");
            Assert.Equal(Cli.Cli.Usage, exit);
            (exit, _, _) = await Run("a\r\nb\r\n", "replace", doc.DocumentId, "--base-revision", "1", "--stdin", "--lf");
            Assert.Equal(0, exit);
            Assert.Equal("a\nb\n", doc.Text);
        }

        [Fact]
        public async Task Unknown_normalization_needs_the_explicit_flag()
        {
            doc.Page = c => FakeDocument.Classified(c, PendingNormalization.Unknown, "formatting-changed");
            var (exit, stdout, _) = await Run("* b\n", "--json", "replace", doc.DocumentId, "--base-revision", "0", "--stdin");
            Assert.Equal(Cli.Cli.Other, exit);
            Assert.Equal("normalization_unclassified", (string)JObject.Parse(stdout)["error"]!["data"]!["kind"]!);
            (exit, _, _) = await Run("* b\n", "replace", doc.DocumentId, "--base-revision", "0", "--stdin", "--allow-unknown-normalization");
            Assert.Equal(0, exit);
        }

        [Fact]
        public async Task Usage_errors_and_a_missing_app_have_their_own_exit_codes()
        {
            Assert.Equal(Cli.Cli.Usage, (await Run("", "replace", doc.DocumentId, "--stdin")).exit); // no --base-revision
            Assert.Equal(Cli.Cli.Usage, (await Run("", "documents", "--bogus", "1")).exit);
            Assert.Equal(Cli.Cli.Usage, (await Run("", "frobnicate")).exit);
            Assert.Equal(Cli.Cli.NotFound, (await Run("", "get", "00000000000000000000000000000000")).exit);
            var output = new StringWriter();
            var exit = await new Cli.Cli(new StringReader(""), output, new StringWriter()).RunAsync(new[] { "--json", "--endpoint", "td-nothing-" + Guid.NewGuid().ToString("N"), "status" });
            Assert.Equal(Cli.Cli.NotRunning, exit);
            Assert.Equal("cli_not_connected", (string)JObject.Parse(output.ToString())["error"]!["data"]!["kind"]!);
        }

        [Fact]
        public async Task Save_asks_only_for_the_save_scope_and_untitled_documents_need_a_path()
        {
            var (exit, stdout, _) = await Run("", "--json", "save", doc.DocumentId);
            Assert.Equal(0, exit);
            Assert.True((bool)JObject.Parse(stdout)["saved"]!);
            var untitled = host.Add("u\n", null, active: false);
            (exit, stdout, _) = await Run("", "--json", "save", untitled.DocumentId);
            Assert.Equal("path_required", (string)JObject.Parse(stdout)["error"]!["data"]!["kind"]!);
        }

        [Theory]
        [InlineData("appearance.theme", "{\"kind\":\"builtIn\",\"id\":\"dark\"}", "{\"kind\":\"builtIn\",\"id\":\"dark\"}")]
        [InlineData("appearance.theme", "{kind:builtIn,id:dark}", "{\"kind\":\"builtIn\",\"id\":\"dark\"}")]   // Windows PowerShell 5 dropped the quotes
        [InlineData("appearance.theme", "{ kind: custom, id: solarized-light }", "{\"kind\":\"custom\",\"id\":\"solarized-light\"}")]
        [InlineData("appearance.theme", "{kind:custom,id:My Theme}", "{\"kind\":\"custom\",\"id\":\"My Theme\"}")]   // a space in the id
        [InlineData("appearance.theme", "{kind:custom,id:\"My Theme\"}", "{\"kind\":\"custom\",\"id\":\"My Theme\"}")]   // quotes kept by another shell
        [InlineData("appearance.theme", "{kind:custom,id:2024}", "{\"kind\":\"custom\",\"id\":2024}")]
        [InlineData("appearance.theme", "dark", "{\"kind\":\"builtIn\",\"id\":\"dark\"}")]
        [InlineData("appearance.theme", "custom:sepia", "{\"kind\":\"custom\",\"id\":\"sepia\"}")]
        [InlineData("editor.textDirection", "rtl", "\"rtl\"")]
        [InlineData("editor.fontSize", "18", "18")]
        [InlineData("editor.autoPairQuotes", "false", "false")]
        [InlineData("status.wordCount", "dark", "\"dark\"")]   // the theme's short form is the theme's only
        public void Setting_values_take_json_bare_words_the_theme_short_form_and_json_without_its_quotes(string key, string typed, string sent) =>
            Assert.Equal(sent, Cli.Cli.SettingValue(key, typed).ToString(Newtonsoft.Json.Formatting.None));

        [Fact]
        public void Exit_codes_follow_the_spec_table()
        {
            Assert.Equal(4, Cli.Cli.ExitCodeFor("scope_required"));
            Assert.Equal(5, Cli.Cli.ExitCodeFor("document_not_found"));
            Assert.Equal(6, Cli.Cli.ExitCodeFor("match_count_mismatch"));
            Assert.Equal(7, Cli.Cli.ExitCodeFor("content_sync_timeout"));
            Assert.Equal(8, Cli.Cli.ExitCodeFor("save_failed"));
            Assert.Equal(9, Cli.Cli.ExitCodeFor("content_not_roundtrippable"));
        }

        [Fact]
        public async Task Close_closes_a_saved_document_and_refuses_an_unsaved_one_with_exit_6()
        {
            var other = host.Add("# Other\n", "/tmp/b.md");
            other.Saved = false;
            var (exit, _, stderr) = await Run("", "close", other.DocumentId);
            Assert.Equal(6, exit);
            Assert.Contains("unsaved_changes", stderr);
            (exit, _, _) = await Run("", "close", doc.DocumentId);
            Assert.Equal(0, exit);
            Assert.DoesNotContain(host.Docs, d => d.doc == doc);
        }

        [Fact]
        public async Task View_reads_without_options_and_sets_with_them()
        {
            var (exit, stdout, _) = await Run("", "view", FakeHost.WindowId);
            Assert.Equal(0, exit);
            Assert.Contains("mode visual  side pane closed  status bar on", stdout);
            Assert.Contains("bounds 10,20,1200,800", stdout);
            (exit, stdout, _) = await Run("", "--json", "view", FakeHost.WindowId, "--mode", "reading", "--side-pane", "outline", "--size", "1280x860");
            Assert.Equal(0, exit);
            var result = JObject.Parse(stdout);
            Assert.Equal("reading", (string)result["mode"]!);
            Assert.Equal(1280, (int)result["bounds"]!["width"]!);
            Assert.Equal(860, (int)view.State.Height);
            (exit, _, _) = await Run("", "view", FakeHost.WindowId, "--side-pane", "left");
            Assert.Equal(2, exit);
            (exit, _, _) = await Run("", "view", FakeHost.WindowId, "--bounds", "1,2,3");
            Assert.Equal(2, exit);
            (exit, _, _) = await Run("", "view", FakeHost.WindowId, "--size", "300x300");
            Assert.Equal(2, exit);
        }

        // ---- --as and TYPEDOWNCTL_AUTHOR: who the edits are by (the user, 2026-12-10) -------------------------------

        private static string Ctl => Brand.CliName;
        private static string AuthorVariable => Brand.CliName.ToUpperInvariant() + "_AUTHOR";

        private Task<(int exit, string stdout, string stderr)> Edit(System.Collections.Generic.IDictionary<string, string>? environment, params string[] before) =>
            RunWith(environment, "", before.Concat(new[] { "--json", "replace-text", doc.DocumentId, "--base-revision", "0", "--find", "old", "--replacement", "new", "--expected-count", "1" }).ToArray());

        [Fact]
        public async Task Without_a_name_the_edit_is_the_command_lines_own()
        {
            var (exit, _, _) = await Edit(null);
            Assert.Equal(0, exit);
            Assert.Equal(Ctl, doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task As_names_the_edit_trimmed_and_marked_as_the_command_lines()
        {
            var (exit, stdout, _) = await Edit(null, "--as", "  Agent A  ");
            Assert.Equal(0, exit);
            Assert.Equal(1, (int)JObject.Parse(stdout)["revision"]!);
            Assert.Equal($"Agent A ({Ctl})", doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task The_option_may_come_after_the_command()
        {
            var (exit, _, _) = await RunWith(null, "", "replace-text", doc.DocumentId, "--base-revision", "0", "--find", "old", "--replacement", "new", "--expected-count", "1", "--as", "审校助手");
            Assert.Equal(0, exit);
            Assert.Equal($"审校助手 ({Ctl})", doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task The_environment_names_the_edit_when_the_option_does_not()
        {
            var (exit, _, _) = await Edit(new System.Collections.Generic.Dictionary<string, string> { [AuthorVariable] = "Agent B" });
            Assert.Equal(0, exit);
            Assert.Equal($"Agent B ({Ctl})", doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task The_option_wins_over_the_environment()
        {
            var (exit, _, _) = await Edit(new System.Collections.Generic.Dictionary<string, string> { [AuthorVariable] = "Agent B" }, "--as", "Agent A");
            Assert.Equal(0, exit);
            Assert.Equal($"Agent A ({Ctl})", doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task A_blank_environment_variable_is_as_none()
        {
            var (exit, _, _) = await Edit(new System.Collections.Generic.Dictionary<string, string> { [AuthorVariable] = "  " });
            Assert.Equal(0, exit);
            Assert.Equal(Ctl, doc.LastApply!.Source!.Name);
        }

        [Fact]
        public async Task Forty_characters_are_taken()
        {
            var name = new string('n', 40);
            var (exit, _, _) = await Edit(null, "--as", name);
            Assert.Equal(0, exit);
            Assert.Equal($"{name} ({Ctl})", doc.LastApply!.Source!.Name);
        }

        public static TheoryData<string, string> BadNames => new()
        {
            { "", "empty" },
            { "   ", "empty" },
            { new string('n', 41), "40" },
            { "Agent\nB", "control" },
            { "Agent\tB", "control" },
            { "Agent\u0007B", "control" },
            { "Agent\u202EB", "control" },
            { "Agent\u2066B", "control" },
            { "Agent\u2028B", "control" },
        };

        [Theory]
        [MemberData(nameof(BadNames))]
        public async Task A_bad_name_is_refused_before_anything_is_sent(string name, string said)
        {
            var (exit, stdout, stderr) = await Edit(null, "--as", name);
            Assert.Equal(Cli.Cli.Usage, exit);
            Assert.Equal("cli_usage", (string)JObject.Parse(stdout)["error"]!["data"]!["kind"]!);
            Assert.Contains("--as", stderr);
            Assert.Contains(said, stderr);
            Assert.Null(doc.LastApply);
            Assert.Equal("# Title\n\nold text\n", doc.Text);
        }

        [Fact]
        public async Task A_bad_name_in_the_environment_is_refused_and_named()
        {
            var (exit, _, stderr) = await Edit(new System.Collections.Generic.Dictionary<string, string> { [AuthorVariable] = "bad\u001bname" });
            Assert.Equal(Cli.Cli.Usage, exit);
            Assert.Contains(AuthorVariable, stderr);
            Assert.Null(doc.LastApply);
        }

        // Last on the line, or followed by another option (the value forgotten): refused, not taken as the name.
        [Fact]
        public async Task As_without_a_value_is_a_usage_error()
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var exit = await new Cli.Cli(new StringReader(""), output, error).RunAsync(new[] { "status", "--as" }).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(Cli.Cli.Usage, exit);
            Assert.Contains("--as needs a value", error.ToString());
            var (exit2, _, stderr) = await RunWith(null, "", "status", "--as");
            Assert.Equal(Cli.Cli.Usage, exit2);
            Assert.Contains("--as needs a value", stderr);
            Assert.Contains("--endpoint", stderr);
        }

        [Fact]
        public void The_help_says_how_and_that_it_proves_nothing()
        {
            Assert.Contains("--as NAME", Cli.Cli.Help);
            Assert.Contains(AuthorVariable, Cli.Cli.Help);
            Assert.Contains($"NAME ({Ctl})", Cli.Cli.Help);
            Assert.Contains("not a proof", Cli.Cli.Help);
        }
    }
}

namespace Typedown.Automation.Tests
{
    public class CliSettingsTests : IAsyncLifetime
    {
        private readonly string endpoint = "td-cli-s-" + Guid.NewGuid().ToString("N");
        private readonly FakeSettingsHost host = new();
        private AutomationServer server = null!;

        public Task InitializeAsync()
        {
            var info = new ServerInfo();
            server = new AutomationServer(() => new PlainPipeListener(endpoint),
                () => new AutomationSession(info, SettingsMethods.AddTo(new MethodTable(BuildTypes.Application), host, SettingsCatalog.Load())), info.MaxMessageBytes);
            server.Start();
            return Task.CompletedTask;
        }

        public Task DisposeAsync() => server.StopAsync();

        private async Task<(int exit, string stdout)> Run(params string[] args)
        {
            var output = new System.IO.StringWriter();
            var all = new System.Collections.Generic.List<string>(args) { "--endpoint", endpoint, "--client-id", "5c05cf79-35ef-4ff5-9dce-cf3fcb63b42c" };
            var exit = await new Cli.Cli(new System.IO.StringReader(""), output, new System.IO.StringWriter()).RunAsync(all.ToArray()).WaitAsync(TimeSpan.FromSeconds(20));
            return (exit, output.ToString());
        }

        [Fact]
        public async Task Settings_commands_read_and_write()
        {
            var (exit, stdout) = await Run("--json", "settings", "get", "editor.fontSize");
            Assert.Equal(0, exit);
            Assert.Equal(16, (int)Newtonsoft.Json.Linq.JObject.Parse(stdout)["values"]!["editor.fontSize"]!);
            (exit, stdout) = await Run("--json", "settings", "set", "editor.textDirection", "rtl", "--base-revision", "7");
            Assert.Equal(0, exit);
            Assert.Equal("rtl", (string)host.Values["editor.textDirection"]);
            (exit, _) = await Run("settings", "set", "editor.fontSize", "99", "--base-revision", "8");
            Assert.Equal(Cli.Cli.Other, exit); // setting_invalid
            (exit, _) = await Run("settings", "set", "editor.fontSize", "20", "--base-revision", "1");
            Assert.Equal(Cli.Cli.Conflict, exit);
            (exit, stdout) = await Run("--json", "settings", "describe");
            Assert.Equal(SettingsCatalog.Load().Settings.Count(x => new FakeSettingsHost().Supports(x.Key)), ((Newtonsoft.Json.Linq.JArray)Newtonsoft.Json.Linq.JObject.Parse(stdout)["settings"]!).Count);
        }

        // The CLI talks only to a pipe the current user's process made (the audit of 2026-11-24, F3): with the app not
        // running, another account's process could take the name, and documents' text would go to it. On Windows it
        // checks the pipe's owner itself: .NET's CurrentUserOnly compared it with the token's default owner, which for an
        // elevated administrator (OpenSSH) is Administrators, and refused the user's own app (2026-12-02).
        [Fact]
        public void The_pipe_is_one_the_current_user_made()
        {
            const string user = "S-1-5-21-1-2-3-1001", other = "S-1-5-21-1-2-3-1002", admins = "S-1-5-32-544";
            Assert.True(Cli.Cli.IsOwnPipe(user, user, user)); // both ends as usual
            Assert.True(Cli.Cli.IsOwnPipe(user, user, admins)); // the app as usual, the CLI elevated: the regression
            Assert.True(Cli.Cli.IsOwnPipe(admins, user, admins)); // both elevated, as .NET accepted
            Assert.True(Cli.Cli.IsOwnPipe(user.ToLowerInvariant(), user, user));
            Assert.False(Cli.Cli.IsOwnPipe(other, user, user)); // another account's squatter
            Assert.False(Cli.Cli.IsOwnPipe(other, user, admins));
            Assert.False(Cli.Cli.IsOwnPipe(admins, user, user)); // an elevated process's pipe, the CLI not elevated
            Assert.False(Cli.Cli.IsOwnPipe("", user, user));
            Assert.True(Cli.Cli.ClientPipeOptions.HasFlag(PipeOptions.Asynchronous));
            // Off Windows the socket's peer is checked by uid, which has no elevated case.
            Assert.Equal(!OperatingSystem.IsWindows(), Cli.Cli.ClientPipeOptions.HasFlag(PipeOptions.CurrentUserOnly));
        }

        // On Windows, the owner read the way ConnectPipeAsync reads it: a pipe the current user's process made is owned
        // by the token's default owner (the user, or Administrators when elevated), and is accepted.
        [Fact]
        public void A_pipe_the_process_made_is_owned_as_its_token_says()
        {
            if (!OperatingSystem.IsWindows()) return;
            using var server = new NamedPipeServerStream("td-cli-test-" + Guid.NewGuid().ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var owner = WindowsUser.ObjectOwnerSid(server.SafePipeHandle);
            Assert.Equal(WindowsUser.CurrentOwnerSid(), owner, ignoreCase: true);
            Assert.True(Cli.Cli.IsOwnPipe(owner, WindowsUser.CurrentSid(), WindowsUser.CurrentOwnerSid()));
        }

        // On Windows, the way that must stay open: a pipe of the current user's, reached and its owner checked. (Another
        // account's pipe refused needs a second account: IsOwnPipe's cases above stand for it.)
        [Fact]
        public async Task A_pipe_of_the_current_users_is_reached()
        {
            if (!OperatingSystem.IsWindows()) return;
            var name = "td-cli-test-" + Guid.NewGuid().ToString("N");
            using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var accepted = server.WaitForConnectionAsync();
            using var client = await Cli.Cli.ConnectPipeAsync(name, CancellationToken.None);
            await accepted;
            Assert.True(server.IsConnected);
        }
    }
}
