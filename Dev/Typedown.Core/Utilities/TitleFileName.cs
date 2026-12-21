using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The name a document not yet saved is offered under in the save picker: its first level-one heading (`# Title`, or
    /// a line underlined with `===`), as plain text and a name Windows takes (the user's wish of 2026-12-21). Null when it
    /// has none, or nothing of it is left once made a file name: "untitled" is offered then, as before.
    /// Front matter and fenced code are passed over (a `# comment` in a shell block is no heading).
    /// </summary>
    public static class TitleFileName
    {
        public const int MaxLength = 80;

        private static readonly Regex Atx = new(@"^ {0,3}#[ \t]+(.*?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.Compiled);
        private static readonly Regex AtxEmpty = new(@"^ {0,3}#[ \t]*$", RegexOptions.Compiled);
        private static readonly Regex Setext = new(@"^ {0,3}=+[ \t]*$", RegexOptions.Compiled);
        private static readonly Regex Fence = new(@"^ {0,3}(`{3,}|~{3,})", RegexOptions.Compiled);

        private static readonly string[] Reserved =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>The file name (no extension) for <paramref name="markdown"/>, or null.</summary>
        public static string Suggest(string markdown)
        {
            var heading = FirstHeading(markdown);
            return heading == null ? null : ToFileName(ToPlainText(heading));
        }

        /// <summary>The first level-one heading's text as written (Markdown and all), or null.</summary>
        public static string FirstHeading(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return null;
            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var i = 0;
            if (lines.Length > 0 && lines[0].TrimEnd() == "---")
            {
                // Front matter: up to the closing --- (or ...); not closed, it is no front matter.
                for (var j = 1; j < lines.Length; j++)
                {
                    var t = lines[j].TrimEnd();
                    if (t == "---" || t == "...") { i = j + 1; break; }
                }
            }
            string fence = null;
            string previous = null;
            for (; i < lines.Length; i++)
            {
                var line = lines[i];
                var f = Fence.Match(line);
                if (fence != null)
                {
                    if (f.Success && f.Groups[1].Value[0] == fence[0] && f.Groups[1].Value.Length >= fence.Length
                        && line.Trim().Trim(fence[0]).Length == 0)
                        fence = null;
                    previous = null;
                    continue;
                }
                if (f.Success) { fence = f.Groups[1].Value; previous = null; continue; }
                if (AtxEmpty.IsMatch(line)) { previous = null; continue; }
                var atx = Atx.Match(line);
                if (atx.Success) return atx.Groups[1].Value;
                if (previous != null && Setext.IsMatch(line)) return previous;
                // A setext heading's text: a line of a paragraph, not indented as code, not a list item or quote.
                previous = line.Trim().Length > 0 && !line.StartsWith("    ") && !line.StartsWith("\t")
                    && !Regex.IsMatch(line, @"^ {0,3}([-+*>]|\d+[.)])(\s|$)") ? line.Trim() : null;
            }
            return null;
        }

        /// <summary>A heading's text without its Markdown: links and pictures by their words, emphasis and code marks off, tags out.</summary>
        public static string ToPlainText(string heading)
        {
            var s = heading;
            s = Regex.Replace(s, @"!\[([^\]]*)\]\([^)]*\)", "$1");
            s = Regex.Replace(s, @"\[([^\]]*)\]\([^)]*\)", "$1");
            s = Regex.Replace(s, @"\[([^\]]*)\]\[[^\]]*\]", "$1");
            s = Regex.Replace(s, @"<[A-Za-z/][^>]*>", "");
            s = Regex.Replace(s, @"\\([\\`*_{}\[\]()#+\-.!~<>|])", "$1");
            s = Regex.Replace(s, @"(\*\*|__|~~|==)(.+?)\1", "$2");
            s = Regex.Replace(s, @"(?<![\w*])([*_])(?!\s)(.+?)(?<!\s)\1(?![\w*])", "$2");
            s = Regex.Replace(s, @"`+([^`]*)`+", "$1");
            s = s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&nbsp;", " ");
            return s;
        }

        /// <summary>
        /// Text made a Windows file name: characters Windows refuses become spaces ("Part 1: Start" is "Part 1 Start"; a
        /// full-width colon, as Chinese titles have, is allowed and kept), runs of spaces one, dots and spaces off the ends, at most <see cref="MaxLength"/> characters
        /// (not splitting a surrogate pair), and a reserved device name (CON, NUL, COM1...) taken as none. Null when nothing is left.
        /// </summary>
        public static string ToFileName(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).ToHashSet();
            var b = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                if (c < ' ' || invalid.Contains(c)) b.Append(' ');
                else b.Append(c);
            }
            var s = Regex.Replace(b.ToString(), @"\s+", " ").Trim().Trim('.', ' ');
            if (s.Length > MaxLength)
            {
                var cut = char.IsHighSurrogate(s[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
                s = s.Substring(0, cut).TrimEnd('.', ' ');
            }
            if (s.Length == 0) return null;
            var stem = s.Split('.')[0].TrimEnd();
            if (Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase)) return null;
            return s;
        }
    }
}
