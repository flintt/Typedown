using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Typedown.Automation;

/// <summary>
/// MC02 (the user's no. 67, 2026-12-16: "将文件发送到手机作为一个mcp能力"): Send to phone as an automation capability. On
/// the staging relay with two stand-in phones, through typedownctl mcp as an agent host runs it and through typedownctl:
/// the phones listed by name; a document sent by its id to every phone, a file not open sent by its path to one phone
/// named - the relay lists each object only to the phones it is for, the window's notice and the log name the client;
/// refused, with nothing uploaded: Send to phone switched off, the relay not agreed to, an unknown phone, a path that is
/// not a document.
/// </summary>
internal static partial class Program
{
    private static Task MC02(List<string> notes) => OnStaging("MC02", notes, new string?[] { "MC02 Alpha", "MC02 Beta" }, async (c, windowId, window, heading, phones, set) =>
    {
        var (alpha, beta) = (phones[0], phones[1]);
        var documents = (JArray)(await c.Call("document.list", new { }))["documents"]!;
        var documentId = (string)documents.First(d => ((string?)d["path"] ?? "").Contains("mc02-"))["documentId"]!;
        async Task<long> Requests() => long.Parse(await EditionGet(c, windowId, "phone.relayRequests"));
        async Task<string> LastSent() => await EditionGet(c, windowId, "phone.lastSent");

        using var mcp = new McpProcess(endpoint);
        await mcp.Send("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "E2E agent", version = "1" } });
        var tools = ((JArray)(await mcp.Send("tools/list", new { }))["result"]!["tools"]!).Select(t => (string)t["name"]!).ToList();
        notes.Add("tools: " + string.Join(", ", tools));
        Check(tools.Contains("typedown_list_phones") && tools.Contains("typedown_send_to_phone"), "the MCP server has typedown_list_phones and typedown_send_to_phone");

        // The phones, by the names their records give.
        var listed = await mcp.Tool("typedown_list_phones", new { }, 60000);
        notes.Add("list: " + listed["structuredContent"]);
        Check(!(bool)listed["isError"]!, "list_phones succeeds: " + listed["content"]?[0]?["text"]);
        var list = (JObject)listed["structuredContent"]!;
        var names = ((JArray)list["phones"]!).ToDictionary(p => (string)p["phoneId"]!, p => (string)p["name"]!);
        Check((bool)list["enabled"]! && (bool)list["setUp"]! && (string?)list["transport"] == "relay", "on, set up, through the relay: " + list);
        Check(names.Count == 2 && names.GetValueOrDefault(alpha) == "MC02 Alpha" && names.GetValueOrDefault(beta) == "MC02 Beta", "both phones listed by name");
        Check(((JArray)list["phones"]!).All(p => ((string?)p["lastSeen"] ?? "").Length > 0), "each phone says when the relay last saw it");

        // (1) The open document by its id, to every phone.
        var before = await LastSent();
        var sent = await mcp.Tool("typedown_send_to_phone", new { documentId }, 180000);
        notes.Add("send by id: " + sent["structuredContent"]);
        Check(!(bool)sent["isError"]!, "send by documentId succeeds: " + sent["content"]?[0]?["text"]);
        var result = (JObject)sent["structuredContent"]!;
        Check((string?)result["status"] == "sent" && (string?)result["title"] == heading, "sent, under the document's title: " + result);
        Check(((JArray)result["to"]!).Count == 2 && (bool)result["allPhones"]!, "to both phones");
        var first = await LastSent();
        Check(first.Length > 0 && first != before, "an object was uploaded");
        Check((await VisibleTo(c, windowId, alpha)).Contains(first) && (await VisibleTo(c, windowId, beta)).Contains(first), "the relay lists it to both phones");
        var notice = "";
        await Eventually(() => Task.FromResult((notice = FindIn(window, "PhoneAutomationSentNoticeText")?.Current.Name ?? "").Contains("E2E agent (MCP)")), 10000, 200);
        notes.Add("notice: " + notice);
        Check(notice.Contains("E2E agent (MCP)") && notice.Contains(heading), "the window's notice names the client and the document: " + notice);
        notes.Add("shot, the notice: " + Screenshot("MC02-1-notice"));
        await Eventually(() => Task.FromResult(LogLines("phone reading: automation: 'E2E agent (MCP)' sent").Count > 0), 15000, 500);
        Check(LogLines("phone reading: automation: 'E2E agent (MCP)' sent").Count > 0, "the log names the client");

        // (2) A file that is not open, by its path, to one phone named; it is not opened for it.
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var path = Fixture($"mc02-file-{run}.md", $"# MC02 file {run}\n\nonly for Beta\n");
        sent = await mcp.Tool("typedown_send_to_phone", new { path, phones = new[] { "mc02 beta" } }, 180000);
        notes.Add("send by path: " + sent["structuredContent"]);
        Check(!(bool)sent["isError"]!, "send by path succeeds: " + sent["content"]?[0]?["text"]);
        result = (JObject)sent["structuredContent"]!;
        Check((string?)result["title"] == $"MC02 file {run}" && !(bool)result["allPhones"]!
            && ((JArray)result["to"]!).Select(t => (string)t["phoneId"]!).SequenceEqual(new[] { beta }), "sent to Beta only: " + result);
        var second = await LastSent();
        Check(second != first, "a second object was uploaded");
        Check((await VisibleTo(c, windowId, beta)).Contains(second), "the relay lists it to Beta");
        Check(!(await VisibleTo(c, windowId, alpha)).Contains(second), "and not to Alpha");
        var open = (JArray)(await c.Call("document.list", new { }))["documents"]!;
        Check(!open.Any(d => string.Equals((string?)d["path"], path, StringComparison.OrdinalIgnoreCase)), "the file was not opened in a tab");

        // (3) typedownctl: the phones, and a send to one phone by name.
        var cli = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "cli", Brand.CliName + ".dll"));
        var phonesOut = RunTool("dotnet", cli, "--json", "--endpoint", endpoint, "phones");
        notes.Add($"ctl phones: exit {phonesOut.exit} {phonesOut.stdout.Trim()} {phonesOut.stderr.Trim()}");
        Check(phonesOut.exit == 0 && JObject.Parse(phonesOut.stdout)["phones"]!.Count() == 2, "typedownctl phones lists both");
        var ctlSend = RunTool("dotnet", cli, "--json", "--endpoint", endpoint, "send-to-phone", documentId, "--phones", "MC02 Alpha");
        notes.Add($"ctl send: exit {ctlSend.exit} {ctlSend.stdout.Trim()} {ctlSend.stderr.Trim()}");
        Check(ctlSend.exit == 0 && ((JArray)JObject.Parse(ctlSend.stdout)["to"]!).Select(t => (string)t["phoneId"]!).SequenceEqual(new[] { alpha }), "typedownctl send-to-phone sends to Alpha");
        var third = await LastSent();
        Check(third != second && (await VisibleTo(c, windowId, alpha)).Contains(third), "the relay lists the typedownctl send to Alpha");

        // (4) Refused, nothing uploaded.
        var requests = await Requests();
        var unknown = await mcp.Tool("typedown_send_to_phone", new { documentId, phones = new[] { "Nokia 3310" } }, 60000);
        notes.Add("unknown phone: " + unknown["content"]?[0]?["text"]);
        Check((bool)unknown["isError"]! && (string?)unknown["structuredContent"]?["error"]?["data"]?["kind"] == "phone_not_found", "an unknown phone is phone_not_found");
        var notDocument = await mcp.Tool("typedown_send_to_phone", new { path = Fixture($"mc02-{run}.png", "not a picture") }, 60000);
        Check((bool)notDocument["isError"]! && (string?)notDocument["structuredContent"]?["error"]?["data"]?["kind"] == "invalid_params", "a path that is not a Markdown or text file is refused: " + notDocument["content"]?[0]?["text"]);
        Check(await Requests() == requests && await LastSent() == third, "nothing reached the relay for them");

        await c.Call("test.settings.set", new { windowId, name = "SendToPhone", value = false });
        try
        {
            var off = await mcp.Tool("typedown_send_to_phone", new { documentId }, 60000);
            notes.Add("switched off: " + off["content"]?[0]?["text"]);
            Check((bool)off["isError"]! && (string?)off["structuredContent"]?["error"]?["data"]?["kind"] == "send_to_phone_off", "switched off: send_to_phone_off");
            Check(((string?)off["structuredContent"]?["next"] ?? "").Contains("person"), "the agent is told only the person can turn it on");
            var offList = await mcp.Tool("typedown_list_phones", new { }, 60000);
            Check(!(bool)offList["isError"]! && !(bool)offList["structuredContent"]!["enabled"]!, "list_phones says it is off");
            var ctlOff = RunTool("dotnet", cli, "--json", "--endpoint", endpoint, "send-to-phone", documentId);
            notes.Add($"ctl switched off: exit {ctlOff.exit} {ctlOff.stdout.Trim()}");
            Check(ctlOff.exit == 10, "typedownctl exits 10 when Send to phone is off");
            Check(await Requests() == requests, "switched off, nothing reached the relay");
        }
        finally { await c.Call("test.settings.set", new { windowId, name = "SendToPhone", value = true }); }

        await set("phone.consent", "ask");
        try
        {
            var notAgreed = await mcp.Tool("typedown_send_to_phone", new { documentId }, 60000);
            notes.Add("not agreed: " + notAgreed["content"]?[0]?["text"]);
            Check((bool)notAgreed["isError"]! && (string?)notAgreed["structuredContent"]?["error"]?["data"]?["kind"] == "phone_setup_required", "the relay not agreed to: phone_setup_required, no dialog");
            Check(FindIn(window, "PhoneConsent") == null, "no consent dialog was shown for it");
            Check(await Requests() == requests, "not agreed, nothing reached the relay");
        }
        finally { await set("phone.consent", "given"); }
        Check(mcp.CloseAndWait(), "typedownctl mcp exits when its input closes");
    });
}
