using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Typedown.Automation;
using Typedown.Cli;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>
    /// A1 (2026-12-07): a string that is an ISO date and time, sent by the editor page or a client, was read as a date
    /// value and came out as the machine's regional date format - in the clipboard, and in the host's copy of the
    /// document, which was then another length than the page's: the changes after it went to the wrong place or were
    /// dropped. Each test here failed before the readers stopped looking for dates.
    /// </summary>
    public class EditorMessagesTests
    {
        private static readonly string[] Timestamps =
        {
            "2026-12-07T10:30:00Z", "2026-12-07T10:30:00", "2026-12-07T10:30:00+08:00", "2026-12-07T10:30:00.123Z",
            "2026-12-07T02:30:00.0000000-05:00", "/Date(1765103400000)/",
        };

        private static readonly string[] Cultures = { "en-US", "zh-CN", "de-DE", "ja-JP", "" };

        private static void InEachCulture(Action test)
        {
            var before = CultureInfo.CurrentCulture;
            try
            {
                foreach (var name in Cultures)
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                    test();
                }
            }
            finally { CultureInfo.CurrentCulture = before; }
        }

        /// <summary>The page's side (services/transport.ts, postMessageDiff): each message as the change from the one before.</summary>
        private sealed class Page
        {
            private readonly Dictionary<string, string> previous = new();

            public string Send(string name, object arg)
            {
                var newArg = JsonConvert.SerializeObject(arg);
                if (!previous.TryGetValue(name, out var oldArg))
                {
                    previous[name] = newArg;
                    return JsonConvert.SerializeObject(new { type = "diffmsg", diff = false, name, args = newArg });
                }
                int start = 0, oldEnd = oldArg.Length, newEnd = newArg.Length, min = Math.Min(oldArg.Length, newArg.Length);
                for (; start < min; start++) if (oldArg[start] != newArg[start]) break;
                for (; oldEnd > start && newEnd > start; oldEnd--, newEnd--) if (oldArg[oldEnd - 1] != newArg[newEnd - 1]) break;
                previous[name] = newArg;
                return JsonConvert.SerializeObject(new { type = "diffmsg", diff = true, name, args = newArg.Substring(start, newEnd - start), start, end = oldEnd });
            }
        }

        /// <summary>The host's side, as Transport.Emit: the message read, its text brought up to date, the handler's view of it.</summary>
        private static string HostText(Dictionary<string, string> texts, string json)
        {
            var msg = EditorMessages.Read(json);
            Assert.True(EditorMessages.Apply(texts, msg, out var text), "the host asked for the message whole: out of step with the page");
            return (string)new EditorEventArgs(msg.Name, text).Args["text"];
        }

        [Fact]
        public void A_pasted_timestamp_keeps_the_hosts_text_in_step_with_the_pages()
        {
            InEachCulture(() =>
            {
                foreach (var stamp in Timestamps)
                {
                    var page = new Page();
                    var texts = new Dictionary<string, string>();
                    // The document as it is shown, then two pastes one after another (the same loadId, origin and edit
                    // after the text: the change is the timestamp alone), then typing on after it.
                    var steps = new[]
                    {
                        "Deployed at \n\nnext line\n",
                        "Deployed at x\n\nnext line\n",
                        "Deployed at x" + stamp + "\n\nnext line\n",
                        "Deployed at x" + stamp + "\n\nnext line, and more\n",
                        "Deployed at x" + stamp + " ok\n\nnext line, and more\n",
                        stamp,
                        stamp + "\n" + stamp + "\n",
                    };
                    foreach (var text in steps)
                    {
                        var json = page.Send("MarkdownChange", new { text, loadId = 3, origin = "paste", edit = 7 });
                        Assert.Equal(text, HostText(texts, json));
                    }
                }
            });
        }

        [Fact]
        public void A_change_that_is_only_a_timestamp_is_applied_as_written()
        {
            InEachCulture(() =>
            {
                foreach (var stamp in Timestamps)
                {
                    var texts = new Dictionary<string, string> { ["MarkdownChange"] = "{\"text\":\"at \"}" };
                    var json = JsonConvert.SerializeObject(new { type = "diffmsg", diff = true, name = "MarkdownChange", args = stamp, start = 12, end = 12 });
                    Assert.True(EditorMessages.Apply(texts, EditorMessages.Read(json), out var text));
                    Assert.Equal("{\"text\":\"at " + stamp + "\"}", text);
                }
            });
        }

        [Fact]
        public void A_copied_timestamp_reaches_the_clipboard_as_copied()
        {
            InEachCulture(() =>
            {
                foreach (var stamp in Timestamps)
                {
                    // SetClipboard's argument, read as EditorViewModel does: arg["data"].ToString().
                    var json = JsonConvert.SerializeObject(new { type = "invoke", id = "1", name = "SetClipboard", args = new { type = "text", data = stamp, nested = new[] { stamp } } });
                    var msg = EditorMessages.Read(json);
                    Assert.Equal(stamp, msg.Args["data"].ToString());
                    Assert.Equal(JTokenType.String, msg.Args["data"].Type);
                    Assert.Equal(stamp, msg.Args["nested"][0].ToString());
                    Assert.Equal(stamp, msg.Args.ToObject<Dictionary<string, JToken>>()["data"].ToString());
                    // A message that arrives as text (the state report, the selection): the same.
                    Assert.Equal(stamp, new EditorEventArgs("SelectionChange", JsonConvert.SerializeObject(new { selectedText = stamp })).Args["selectedText"].ToString());
                }
            });
        }

        [Fact]
        public void What_the_host_sends_the_page_is_written_as_before()
        {
            // The same settings write the host's messages: camel case, a date as ISO text.
            Assert.Equal("{\"name\":\"X\",\"args\":{\"filePath\":\"a\",\"at\":\"2026-12-07T10:30:00Z\"}}",
                JsonConvert.SerializeObject(new { name = "X", args = new { FilePath = "a", At = new DateTime(2026, 12, 7, 10, 30, 0, DateTimeKind.Utc) } }, EditorMessages.Settings));
        }

        [Fact]
        public void JsonText_reads_strings_as_written_and_refuses_what_JToken_Parse_refuses()
        {
            InEachCulture(() =>
            {
                foreach (var stamp in Timestamps)
                {
                    var json = JsonConvert.SerializeObject(new { text = stamp, list = new[] { stamp } });
                    Assert.Equal(stamp, JsonText.ParseObject(json)["text"]!.ToString());
                    Assert.Equal(stamp, JsonText.Parse(json)["list"]![0]!.ToString());
                    Assert.Equal(stamp, JsonText.Parse(JsonConvert.ToString(stamp)).ToString());
                    Assert.Equal(stamp, JsonConvert.DeserializeObject<Dictionary<string, JToken>>(json, JsonText.Settings)!["text"].ToString());
                    // A typed date is still read from its text.
                    Assert.Equal(new DateTime(2026, 12, 7, 10, 30, 0, DateTimeKind.Utc),
                        JsonText.ParseObject("{\"at\":\"2026-12-07T10:30:00Z\"}")["at"]!.ToObject<DateTime>().ToUniversalTime());
                }
            });
            Assert.ThrowsAny<JsonException>(() => JsonText.Parse("{\"a\":1} x"));
            Assert.ThrowsAny<JsonException>(() => JsonText.ParseObject("[1]"));
            Assert.ThrowsAny<JsonException>(() => JsonText.Parse(""));
            Assert.Equal(1, (int)JsonText.Parse("{\"a\":1} /* a comment */")["a"]!);
        }

        [Fact]
        public void A_timestamp_typed_as_a_settings_value_on_the_command_line_stays_text()
        {
            InEachCulture(() =>
            {
                foreach (var stamp in Timestamps)
                {
                    Assert.Equal(stamp, Typedown.Cli.Cli.SettingValue("some.key", JsonConvert.ToString(stamp)).ToString());
                    Assert.Equal(stamp, Typedown.Cli.Cli.SettingValue("some.key", "{\"a\":" + JsonConvert.ToString(stamp) + "}")["a"]!.ToString());
                }
            });
        }
    }
}
