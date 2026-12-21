using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// IM03: a picture resized by dragging the handle at its lower right corner (B22; the toolbar has only 25% ... 200%):
/// clicked, the handle shows at its corner; dragged left with the real mouse (SendInput, absolute moves - a cursor only
/// placed sends no pointer moves), the document says style="zoom:N%;" with N the new width over the picture's own (of
/// the screen's pixels), drawn in proportion; one Ctrl+Z gives the document back as it was.
/// </summary>
internal static partial class Program
{
    private static async Task IM03(List<string> notes)
    {
        using var c = await Session("e2e IM03");
        var folder = Path.Combine(fixtures, "im03");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        // A 400 x 300 picture beside the document.
        using (var bitmap = new System.Drawing.Bitmap(400, 300))
        {
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
            {
                g.Clear(System.Drawing.Color.SteelBlue);
                g.FillEllipse(System.Drawing.Brushes.Orange, 50, 50, 300, 200);
            }
            bitmap.Save(Path.Combine(folder, "pic.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        var original = "# IM03\n\n![pic](pic.png)\n\nNext line\n";
        var doc = Path.Combine(folder, "im03.md");
        File.WriteAllText(doc, original);
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Text() => Lines((string?)(await Get(c, id))["text"]);
        async Task<JToken> Picture() => (await c.Call("test.editor.eval", new { windowId, script = "(() => { const img = document.querySelector('#ag-editor-id .ag-image-container img'); if (!img || !img.naturalWidth) return null; img.scrollIntoView({ block: 'center' }); const r = img.getBoundingClientRect(); const h = document.querySelector('#ag-editor-id .ag-image-resize-handle'); const hr = h && getComputedStyle(h).display !== 'none' ? h.getBoundingClientRect() : null; return { x: r.left, y: r.top, w: r.width, h: r.height, ratio: window.devicePixelRatio, handle: hr && { x: Math.round(hr.left + hr.width / 2), y: Math.round(hr.top + hr.height / 2) } } })()" }))["result"]!;
        async Task<(int X, int Y)> Screen(double x, double y)
        {
            var p = await c.Call("test.editor.screenPoint", new { windowId, x = (int)Math.Round(x), y = (int)Math.Round(y) });
            return ((int)p["x"]!, (int)p["y"]!);
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1200, height = 900 } });
            await Task.Delay(1000);
            JToken pic = await Picture();
            for (var i = 0; i < 30 && pic.Type != JTokenType.Object; i++) { await Task.Delay(200); pic = await Picture(); }
            if (pic.Type != JTokenType.Object) throw new CaseFailed("the picture is not drawn");
            await Task.Delay(500);
            pic = await Picture();
            notes.Add($"drawn: {pic.ToString(Formatting.None)}");
            Check(pic["handle"]!.Type == JTokenType.Null, "no handle before the picture is clicked");

            // Selected by a click, as a reader does.
            await Click(window, (await Screen((double)pic["x"]! + (double)pic["w"]! / 2, (double)pic["y"]! + (double)pic["h"]! / 2)).X,
                (await Screen((double)pic["x"]! + (double)pic["w"]! / 2, (double)pic["y"]! + (double)pic["h"]! / 2)).Y);
            await Task.Delay(800);
            pic = await Picture();
            notes.Add($"clicked: {pic.ToString(Formatting.None)} {Screenshot("IM03-selected")}");
            var handle = pic["handle"];
            if (handle == null || handle.Type != JTokenType.Object) throw new CaseFailed($"no handle on the clicked picture ({pic.ToString(Formatting.None)})");
            double x0 = (double)pic["x"]!, y0 = (double)pic["y"]!, w0 = (double)pic["w"]!, h0 = (double)pic["h"]!;
            Check(Math.Abs((int)handle["x"]! - (x0 + w0)) <= 3 && Math.Abs((int)handle["y"]! - (y0 + h0)) <= 3, $"the handle at the picture's lower right corner ({handle.ToString(Formatting.None)}, picture ends at {x0 + w0:0}, {y0 + h0:0})");

            // Dragged 120 CSS px left (and a little down: a hand is not straight), the real mouse.
            var from = await Screen((int)handle["x"]!, (int)handle["y"]!);
            var to = await Screen((int)handle["x"]! - 120, (int)handle["y"]! + 10);
            JToken? during = null;
            await Drag(window, from, to, 16, async () => { during = await Picture(); });
            await Task.Delay(1200);
            notes.Add($"while dragging: {during?.ToString(Formatting.None)}");
            if (during != null && during.Type == JTokenType.Object)
                Check(Math.Abs((double)during["w"]! - (w0 - 120)) <= 4, $"while dragging: drawn about {w0 - 120:0} wide ({(double)during["w"]!:0.#})");

            var resized = await Text();
            var after = await Picture();
            notes.Add($"after: {after.ToString(Formatting.None)} {Screenshot("IM03-resized")}; text {JsonConvert.ToString(resized)}");
            var m = Regex.Match(resized, @"<img [^>]*style=""zoom:(\d+)%;""[^>]*>");
            Check(m.Success, $"the document has the picture with style=\"zoom:N%;\" ({JsonConvert.ToString(resized)})");
            if (m.Success)
            {
                var zoom = int.Parse(m.Groups[1].Value);
                var ratio = (double)after["ratio"]!;
                var w1 = (double)after["w"]!;
                var expected = (int)Math.Round(w1 * ratio / 400 * 100);
                Check(Math.Abs(zoom - expected) <= 1 && zoom < 100, $"its zoom {zoom}% is the width drawn ({w1:0.#} CSS px at pixel ratio {ratio}) over the picture's 400 px: {expected}%");
                Check(Math.Abs(w1 - (w0 - 120)) <= 4, $"drawn about {w0 - 120:0} wide after letting go ({w1:0.#})");
                Check(Math.Abs((double)after["h"]! / w1 - 0.75) < 0.02, $"in proportion: {(double)after["h"]!:0.#} x {w1:0.#}, 3:4");
            }
            Check(resized.StartsWith("# IM03\n") && resized.Contains("Next line"), "the rest of the document as it was");

            // One Ctrl+Z: as it was before the drag.
            await Activate(window);
            Chord("Ctrl+Z");
            await Task.Delay(1200);
            var undone = await Text();
            notes.Add($"Ctrl+Z: {JsonConvert.ToString(undone)} {Screenshot("IM03-undone")}");
            Check(undone == original, $"one Ctrl+Z gives the document back as it was ({JsonConvert.ToString(undone)})");
            var back = await Picture();
            Check(back.Type == JTokenType.Object && Math.Abs((double)back["w"]! - w0) <= 2, $"and the picture drawn at its width before ({back.ToString(Formatting.None)})");
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
