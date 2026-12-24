using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// EL01 (a reader's PC, 2026-12-21: a .md double-clicked in a search tool that ran as administrator started the app elevated, and
/// an elevated window gets no drag and drop): running as administrator, the window says so at once in a notice - with
/// what to do, by the reason - closable and kept in the notices list. The hand-over to Explorer cannot run here (no
/// elevated start of the test host to hand over); its facts and every step up to Explorer's ShellExecute are probed on the
/// real desktop instead (test.elevated.probe), the COM chain included.
/// </summary>
internal static partial class Program
{
    private static async Task EL01(List<string> notes)
    {
        using var c = await Session("e2e EL01");
        var path = Fixture("el01.md", "# EL01\n\nRunning as administrator.\n");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            // The hand-over's pieces on this PC: the token, the shell's elevation, what opens .md, the steps to Explorer.
            var probe = (JObject)await c.Call("test.elevated.probe", new { windowId, path });
            notes.Add("probe: " + probe.ToString(Newtonsoft.Json.Formatting.None));
            Check(((string?)probe["token"])?.StartsWith("token ") == true, "the process token is read");
            Check((bool?)probe["shellReached"] == true, "Explorer's desktop view, its Application (IShellDispatch2) reached: " + (string?)probe["shellSaid"]);

            // Started as administrator: the notice, its text by the reason.
            var said = new Dictionary<string, string>();
            foreach (var kind in new[] { "full", "uac-off" })
            {
                var expected = (string?)(await c.Call("test.elevated.notice", new { windowId, kind }))["text"];
                Check(!string.IsNullOrEmpty(expected), $"{kind}: a text");
                string? shown = null;
                await Eventually(() => Task.FromResult((shown = FindIn(window, "ElevatedNoticeText")?.Current.Name) == expected), 6000);
                notes.Add($"{kind}: {shown}");
                Check(shown == expected, $"{kind}: the notice shows on the window");
                Check(shown!.Contains("管理员") || shown.Contains("administrator", StringComparison.OrdinalIgnoreCase), $"{kind}: it says running as administrator");
                said[kind] = shown;
            }
            Check(said["full"] != said["uac-off"], "each reason says its own way out");

            var close = FindIn(window, "ElevatedNoticeClose");
            Check(close != null, "the notice can be closed");
            Invoke(close!);
            await Eventually(() => Task.FromResult(FindIn(window, "ElevatedNoticeText") == null), 4000);
            Check(FindIn(window, "ElevatedNoticeText") == null, "closed, it is gone");
            var state = (JObject)await c.Call("test.notices.state", new { windowId });
            Check(((JArray)state["entries"]!).Any(e => (string?)e["key"] == "elevated"), "its line is kept in the notices list");
        }
        finally
        {
            try { await c.Call("test.elevated.notice", new { windowId, kind = "false" }); } catch { }
        }
    }
}
