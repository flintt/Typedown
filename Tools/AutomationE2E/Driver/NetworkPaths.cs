using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;
using Typedown.Automation;

/// <summary>
/// The audit review of 2026-12-23, 2.1 and 5.1. A path on another computer than the document's is not touched before the
/// reader says so: opening \\host\share\x, even to see whether it is there, signs in to that host with the reader's
/// Windows account. The hosts here end in .invalid: nothing answers, and a fault shows as the app having looked.
/// NP01: File > Check Document names a picture on another computer as one not shown, without looking for it, and leaves a
/// link to another computer alone; a PDF export's page does not load //host/... pictures (Markdown or raw HTML), and the
/// log says it refused them.
/// LK05: a link to another computer is not looked for before the question: it asks (Cancel the default); Cancel hands
/// nothing over, Open hands the path over.
/// SB11: a save that waits on the disk while another tab (untitled: CRLF on Windows) comes in writes nothing - it wrote
/// this LF file in the other tab's line endings; back on its tab, the save writes the file's own LF and asks nothing.
/// </summary>
internal static partial class Program
{
    private static async Task NP01(List<string> notes)
    {
        using var c = await Session("e2e NP01");
        var folder = FixtureFolder("np01");
        File.WriteAllBytes(Path.Combine(folder, "np01-near.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAAAE0lEQVR4nGPQqDhBEmIY1UALDQCJj7QBup2ubwAAAABJRU5ErkJggg=="));
        var doc = Path.Combine(folder, "np01.md");
        File.WriteAllText(doc, "# NP01\n\n![far](\\\\far-np01.invalid\\s\\np01-far.png)\n\n![near](np01-near.png)\n\n" +
            "![web form](//far-np01.invalid/s/np01-far2.png)\n\n<img src=\"//far-np01.invalid/s/np01-far3.png\">\n\n" +
            "[far link](\\\\far-np01.invalid\\s\\np01-link.pdf)\n");
        var pdf = Path.Combine(folder, "np01.pdf");
        if (File.Exists(pdf)) File.Delete(pdf);
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        List<string> Rows() => FindAnywhereInHost(window, "DocumentCheckList") is { } list
            ? list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().Select(e => e.Current.Name).ToList()
            : new List<string>();
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            await Task.Delay(1200);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await ClickViewMenuEntry(window, "CheckDocumentItem");
            var rows = new List<string>();
            await Eventually(() => Task.FromResult((rows = Rows()).Count >= 1 || FindAnywhereInHost(window, "DocumentCheckSummary") != null), 8000, 200);
            await Task.Delay(500);
            rows = Rows();
            notes.Add($"check: {clock.ElapsedMilliseconds} ms, rows: {string.Join(" | ", rows)}");
            Check(rows.Count == 1 && rows[0].Contains("np01-far.png"), $"one row, the picture on another computer ({rows.Count})");
            Check(!rows.Any(r => r.Contains("np01-link.pdf")), "the link to another computer is not looked for nor listed");
            Send(Key(0x1B, false), Key(0x1B, true));
            await Task.Delay(500);

            var refusedBefore = LogLines("export page: a file on another computer not loaded").Count;
            await c.Call("test.export.run", new { windowId, type = "pdf", path = pdf });
            Check(await Eventually(() => Task.FromResult(File.Exists(pdf) && new FileInfo(pdf).Length > 1000), 60000, 300), "the PDF is written");
            await Task.Delay(1500);
            var refused = LogLines("export page: a file on another computer not loaded").Skip(refusedBefore).ToList();
            notes.Add($"PDF {new FileInfo(pdf).Length} bytes; refused on its page: {refused.Count}");
            foreach (var line in refused.Take(4)) notes.Add("  " + line.Trim());
            Check(refused.Count >= 2, "the page asked for both //host pictures as file://host/... and was refused (the Markdown one and the raw HTML one)");
        }
        finally
        {
            await CloseMenus();
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    private static async Task LK05(List<string> notes)
    {
        using var c = await Session("e2e LK05");
        var far = @"\\far-lk05.invalid\s\lk05.pdf";
        var id = await Open(c, Fixture("lk05.md", "# LK05\n\n[Far file](file://far-lk05.invalid/s/lk05.pdf)\n\n[Far share](\\\\\\\\far-lk05.invalid\\s\\lk05.pdf)\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Dialog()
        {
            JToken? seen = null;
            await Eventually(async () => { try { seen = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, 4000, 100);
            return seen;
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "reading" });
            await Task.Delay(800);
            await Activate(window);
            foreach (var label in new[] { "Far file", "Far share" })
            {
                for (var round = 0; round < 2; round++)
                {
                    var open = round == 1;
                    var before = (await LinksOpened(c)).Count;
                    var href = await ClickLink(c, windowId, label, ctrl: false);
                    var asked = await Dialog();
                    notes.Add($"{label} ({href}) {(open ? "Open" : "Cancel")}: {asked?.ToString(Newtonsoft.Json.Formatting.None)}");
                    Check(asked != null, $"{label}: a link to another computer asks first");
                    Check(((string?)asked!["content"] ?? "").Contains(far, StringComparison.OrdinalIgnoreCase), $"{label}: the question shows the path on the other computer");
                    Check((string?)asked["defaultButton"] == "close", $"{label}: Cancel is the default (default: {asked["defaultButton"]})");
                    Check((await LinksOpened(c)).Count == before, $"{label}: nothing is handed over while it asks");
                    await c.Call("test.dialog.press", new { windowId, button = open ? "primary" : "close" });
                    var got = await OpenedSince(c, before, open ? 3000 : 1000);
                    if (open)
                        Check(got.Count == 1 && string.Equals(got[0].TrimStart('\\'), far.TrimStart('\\'), StringComparison.OrdinalIgnoreCase), $"{label}: Open hands the path over (got {string.Join(", ", got)})");
                    else
                        Check(got.Count == 0, $"{label}: Cancel hands nothing over (got {string.Join(", ", got)})");
                }
            }
            var looked = LogLines("a link's file is not there").Where(l => l.Contains("far-lk05")).ToList();
            Check(looked.Count == 0, "the link was never looked for (no \"not there\" in the log)");
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await c.Call("window.setView", new { windowId, mode = "visual" });
        }
    }

    private static async Task SB11(List<string> notes)
    {
        using var c = await Session("e2e SB11");
        using var other = await Session("e2e SB11 tabs");
        // LF: a new untitled document is CRLF on Windows (TextFileFormat.Default), so the two differ.
        var lf = Path.Combine(fixtures, "sb11-lf.md");
        var original = Encoding.ASCII.GetBytes("# SB11\n\nline one\nline two\n");
        File.WriteAllBytes(lf, original);
        static int Cr(byte[] bytes) => bytes.Count(b => b == (byte)'\r');
        var id = await Open(c, lf);
        var windowId = await WindowIdOf(c, id);
        string? blank = null;
        try
        {
            await Task.Delay(1200);
            blank = (string)(await c.Call("document.create", new { windowId, text = "# blank\n", reveal = "document" }))["documentId"]!;
            await Task.Delay(1200);
            await c.Call("document.focus", new { documentId = id });
            await Task.Delay(1500);
            var text = (string?)(await Get(c, id))["text"] ?? "";
            await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text = text.TrimEnd('\n') + "\nline three\n" });
            await Task.Delay(800);

            // The save waits three seconds once it has read the file to compare; the untitled tab comes in meanwhile.
            await c.Call("test.save.holdDiskCompare", new { ms = 3000 });
            var saving = c.Call("document.save", new { documentId = id });
            await Task.Delay(1200);
            await other.Call("document.focus", new { documentId = blank });
            string outcome;
            try { await saving; outcome = "saved"; }
            catch (JsonRpcRemoteException e) { outcome = "refused: " + (e.ErrorData?.ToString(Newtonsoft.Json.Formatting.None) ?? e.Message); }
            await c.Call("test.save.holdDiskCompare", new { ms = 0 });
            await Task.Delay(800);
            var bytes = File.ReadAllBytes(lf);
            notes.Add($"the save with the untitled tab come in: {outcome}; on disk {bytes.Length} bytes (was {original.Length}), {Cr(bytes)} CR");
            Check(Cr(bytes) == 0, "the file was not written in the untitled tab's line endings (CRLF)");
            Check(bytes.SequenceEqual(original), "nothing was written while another tab was shown");

            // Back on the file's tab: its own save writes LF, the new line too, and asks nothing about a change on disk.
            await c.Call("document.focus", new { documentId = id });
            await Task.Delay(1500);
            JToken? asked = null;
            try { asked = await c.Call("test.dialog.press", new { windowId, button = "none" }); } catch (JsonRpcRemoteException) { }
            Check(asked == null, $"back on the tab, nothing is asked ({asked?.ToString(Newtonsoft.Json.Formatting.None)})");
            await c.Call("document.save", new { documentId = id });
            await Task.Delay(800);
            bytes = File.ReadAllBytes(lf);
            var disk = Encoding.ASCII.GetString(bytes);
            notes.Add($"saved on its own tab: {bytes.Length} bytes, {Cr(bytes)} CR");
            Check(disk.Contains("line two\nline three\n") && Cr(bytes) == 0, "the save on its own tab writes LF, the new line too");
        }
        finally
        {
            try { await c.Call("test.save.holdDiskCompare", new { ms = 0 }); } catch { }
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
            if (blank != null) try { await c.Call("document.close", new { documentId = blank }); } catch { }
        }
    }
}
