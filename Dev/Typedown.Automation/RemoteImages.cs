using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Typedown.Automation
{
    /// <summary>
    /// The pictures from the internet a document's text makes the editor load (audit 2026-12-23 M10): an automation write
    /// may not add one the document did not have before, unless the person allows it in the settings. The editor fetches a
    /// picture as soon as the text is shown, so an address carrying another document's text would leave the PC before the
    /// person could reject the edit.
    /// <para>
    /// Found wherever the editor would load something: Markdown pictures (inline and by reference), HTML attributes that
    /// load (<c>src</c>, <c>srcset</c>, <c>poster</c>, <c>background</c>, <c>data</c>; <c>href</c> of an SVG
    /// <c>image</c>/<c>use</c>/<c>feImage</c> and of <c>link</c>), CSS <c>url()</c> in tags, and the addresses in Vega and
    /// Vega-Lite blocks. Code is not skipped: a picture shown as an example in a code block counts too - over-counting asks
    /// the person, under-counting would let the address out. Entities and Markdown escapes are decoded and tabs and line
    /// breaks dropped before an address is judged, as the browser does.
    /// </para>
    /// <para>
    /// Remote is any address with a scheme other than <c>data:</c>, <c>file:</c> and a drive letter, and any address
    /// starting with two slashes either way (protocol-relative). Relative and local paths are not: local pictures have
    /// their own rules (audit H1, M4).
    /// </para>
    /// </summary>
    public static class RemoteImages
    {
        /// <summary>The remote picture addresses in <paramref name="after"/> that <paramref name="before"/> does not have.</summary>
        public static IReadOnlyList<string> Added(string before, string after)
        {
            var had = new HashSet<string>(Find(before), StringComparer.Ordinal);
            return Find(after).Where(u => !had.Contains(u)).Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>Every remote picture address in the text, normalized (see <see cref="Normalize"/>), in order, each once.</summary>
        public static IReadOnlyList<string> Find(string text)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(text)) return found;
            void Add(string? raw, bool markdown)
            {
                // A Markdown address is judged with its backslash escapes taken and left as they are: "\\host\x.png" is
                // a relative path once unescaped, but two slashes to the browser if a renderer passes it on as written.
                foreach (var url in markdown ? new[] { Normalize(raw, true), Normalize(raw, false) } : new[] { Normalize(raw, false) })
                    if (url != null && IsRemote(url) && !found.Contains(url)) found.Add(url);
            }
            foreach (var d in InlineDestinations(text)) Add(d, true);
            foreach (var d in ReferenceDestinations(text)) Add(d, true);
            foreach (var d in HtmlSources(text)) Add(d, false);
            foreach (var d in VegaStrings(text)) Add(d, false);
            return found;
        }

        /// <summary>
        /// The address as the browser would take it: Markdown backslash escapes and HTML entities decoded, surrounding
        /// spaces and control characters trimmed, tabs and line breaks inside dropped, lowercase scheme. Null when empty.
        /// </summary>
        public static string? Normalize(string? raw, bool markdown)
        {
            if (raw == null) return null;
            var s = raw;
            if (markdown) s = Regex.Replace(s, @"\\([!-/:-@\[-`{-~])", "$1");
            s = WebUtility.HtmlDecode(s);
            s = s.Trim(' ', '\t', '\n', '\f', '\r', '\u00a0', '\0', '\u000b');
            var b = new StringBuilder(s.Length);
            foreach (var c in s) if (c != '\t' && c != '\n' && c != '\r' && !(c < ' ')) b.Append(c);
            s = b.ToString();
            return s.Length == 0 ? null : s;
        }

        private static readonly Regex Scheme = new(@"^([a-zA-Z][a-zA-Z0-9+.\-]*):", RegexOptions.CultureInvariant);

        /// <summary>Whether a normalized address loads from somewhere other than this PC.</summary>
        public static bool IsRemote(string url)
        {
            // Protocol-relative, either slash: the browser turns "\" into "/" in a web address.
            if (url.Length >= 2 && (url[0] == '/' || url[0] == '\\') && (url[1] == '/' || url[1] == '\\')) return true;
            var m = Scheme.Match(url);
            if (!m.Success) return false;
            var scheme = m.Groups[1].Value.ToLowerInvariant();
            if (scheme.Length == 1) return false; // a drive letter: C:\pictures\a.png
            return scheme != "data" && scheme != "file" && scheme != "blob";
        }

        // ---- Markdown --------------------------------------------------------------------------------------------

        /// <summary>The destinations of inline pictures: ![text](destination "title").</summary>
        private static IEnumerable<string> InlineDestinations(string text)
        {
            for (var at = text.IndexOf("![", StringComparison.Ordinal); at >= 0; at = text.IndexOf("![", at + 2, StringComparison.Ordinal))
            {
                var close = ClosingBracket(text, at + 1);
                if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(') continue;
                var d = Destination(text, close + 2);
                if (d != null) yield return d;
            }
        }

        /// <summary>The index of the "]" closing the "[" at <paramref name="open"/> (nested brackets, escapes), or -1.</summary>
        private static int ClosingBracket(string text, int open)
        {
            var depth = 0;
            for (var i = open; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\\') { i++; continue; }
                if (c == '[') depth++;
                else if (c == ']' && --depth == 0) return i;
            }
            return -1;
        }

        /// <summary>A link destination starting at <paramref name="from"/> (after "(" or "]:"): &lt;...&gt;, or up to a space or the unbalanced ")".</summary>
        private static string? Destination(string text, int from)
        {
            var i = from;
            while (i < text.Length && (text[i] == ' ' || text[i] == '\t' || text[i] == '\n')) i++;
            if (i >= text.Length) return null;
            if (text[i] == '<')
            {
                var end = text.IndexOfAny(new[] { '>', '\n' }, i + 1);
                return end < 0 ? text.Substring(i + 1) : text.Substring(i + 1, end - i - 1);
            }
            var start = i;
            var depth = 0;
            for (; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\\') { i++; continue; }
                if (c == ' ' || c == '\t' || c == '\n') break;
                if (c == '(') depth++;
                else if (c == ')') { if (depth == 0) break; depth--; }
            }
            return text.Substring(start, Math.Min(i, text.Length) - start);
        }

        private static readonly Regex Definition = new(@"^ {0,3}\[((?:[^\[\]\\]|\\.){1,999})\]:", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex FullReference = new(@"!\[((?:[^\[\]\\]|\\.)*)\]\[((?:[^\[\]\\]|\\.)*)\]", RegexOptions.CultureInvariant);
        private static readonly Regex ShortcutReference = new(@"!\[((?:[^\[\]\\]|\\.)+)\](?![\[(])", RegexOptions.CultureInvariant);

        /// <summary>The destinations of the reference definitions a picture uses: ![text][label], ![label][], ![label].</summary>
        private static IEnumerable<string> ReferenceDestinations(string text)
        {
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in FullReference.Matches(text)) labels.Add(Label(m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : m.Groups[1].Value));
            foreach (Match m in ShortcutReference.Matches(text)) labels.Add(Label(m.Groups[1].Value));
            if (labels.Count == 0) yield break;
            foreach (Match m in Definition.Matches(text))
                if (labels.Contains(Label(m.Groups[1].Value)) && Destination(text, m.Index + m.Length) is string d) yield return d;
        }

        private static string Label(string s) => Regex.Replace(s.Trim(), @"\s+", " ").ToUpperInvariant().ToLowerInvariant();

        // ---- HTML and CSS ----------------------------------------------------------------------------------------

        private static readonly Regex Tag = new(@"<([a-zA-Z][a-zA-Z0-9:\-]*)((?:[^>""']|""[^""]*""|'[^']*')*)>?", RegexOptions.CultureInvariant);
        private static readonly Regex Attribute = new(@"([^\s""'>/=]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.CultureInvariant);
        private static readonly Regex CssUrl = new(@"url\s*\(\s*(?:""([^""]*)""|'([^']*)'|([^)\s]*))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex CssImport = new(@"@import\s+(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Loading = new(StringComparer.OrdinalIgnoreCase) { "src", "srcset", "imagesrcset", "poster", "background", "data", "lowsrc", "dynsrc" };
        private static readonly HashSet<string> HrefLoads = new(StringComparer.OrdinalIgnoreCase) { "image", "use", "feimage", "link", "svg:image" };

        /// <summary>The addresses HTML in the text loads: attributes that fetch, srcset candidates, CSS url() and @import.</summary>
        private static IEnumerable<string> HtmlSources(string text)
        {
            foreach (Match tag in Tag.Matches(text))
            {
                var name = tag.Groups[1].Value;
                var attributes = tag.Groups[2].Value;
                foreach (Match a in Attribute.Matches(attributes))
                {
                    var attribute = a.Groups[1].Value;
                    var value = a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value;
                    if (attribute.Equals("srcset", StringComparison.OrdinalIgnoreCase) || attribute.Equals("imagesrcset", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var candidate in WebUtility.HtmlDecode(value).Split(','))
                            yield return candidate.Trim().Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    }
                    else if (Loading.Contains(attribute) || (HrefLoads.Contains(name) && (attribute.Equals("href", StringComparison.OrdinalIgnoreCase) || attribute.Equals("xlink:href", StringComparison.OrdinalIgnoreCase))))
                        yield return value;
                    else if (attribute.Equals("style", StringComparison.OrdinalIgnoreCase))
                        foreach (var u in Css(WebUtility.HtmlDecode(value))) yield return u;
                }
            }
            // <style> blocks (shown as text since M7, but an address in one is not worth the guess).
            foreach (Match m in Regex.Matches(text, @"<style\b[^>]*>([\s\S]*?)(?:</style\s*>|$)", RegexOptions.IgnoreCase))
                foreach (var u in Css(m.Groups[1].Value)) yield return u;
        }

        private static IEnumerable<string> Css(string css)
        {
            // CSS escapes (\68 ttps) decoded first.
            css = Regex.Replace(css, @"\\([0-9a-fA-F]{1,6})\s?", m =>
            {
                var v = Convert.ToInt32(m.Groups[1].Value, 16);
                return v == 0 || v > 0x10FFFF || (v >= 0xD800 && v <= 0xDFFF) ? "\uFFFD" : char.ConvertFromUtf32(v);
            });
            css = Regex.Replace(css, @"\\(.)", "$1");
            foreach (Match m in CssUrl.Matches(css)) yield return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
            foreach (Match m in CssImport.Matches(css)) yield return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        }

        // ---- Vega ------------------------------------------------------------------------------------------------

        private static readonly Regex VegaBlock = new(@"^ {0,3}(`{3,}|~{3,})[ \t]*vega(?:-lite)?\b[^\n]*\n([\s\S]*?)(?:^ {0,3}\1[`~]*[ \t]*$|\z)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex JsonString = new(@"""((?:[^""\\]|\\.)*)""", RegexOptions.CultureInvariant);

        /// <summary>Every string in a Vega or Vega-Lite block (data and image marks load their "url"s).</summary>
        private static IEnumerable<string> VegaStrings(string text)
        {
            foreach (Match block in VegaBlock.Matches(text))
                foreach (Match s in JsonString.Matches(block.Groups[2].Value))
                {
                    string value;
                    try { value = Newtonsoft.Json.JsonConvert.DeserializeObject<string>("\"" + s.Groups[1].Value + "\"") ?? ""; }
                    catch (Newtonsoft.Json.JsonException) { value = s.Groups[1].Value; }
                    // Only addresses: an expression such as "datum.a ? 'x' : 'y'" is not one.
                    if (Regex.IsMatch(value, @"^\s*(?:[a-zA-Z][a-zA-Z0-9+.\-]*:)?[/\\]{2}")) yield return value;
                }
        }
    }
}
