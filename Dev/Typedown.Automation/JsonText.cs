using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Typedown.Automation
{
    /// <summary>
    /// JSON read into a token tree with every string left as it was written. Newtonsoft's own JToken.Parse,
    /// JObject.Parse and an untyped member of DeserializeObject read a string that looks like an ISO date and time
    /// ("2026-12-07T10:30:00Z") as a date value, and its text afterwards is the machine's regional date format
    /// ("12/7/2026 10:30:00 AM"): a timestamp in a document's text, in the clipboard, in a client's parameter came out
    /// as another text, of another length (A1, 2026-12-07). Whatever a page, a client or the app sends as JSON is read
    /// through here or with <see cref="Settings"/>.
    /// </summary>
    public static class JsonText
    {
        /// <summary>For JsonConvert.DeserializeObject and JToken.ToObject: dates in strings are not looked for.</summary>
        public static JsonSerializerSettings Settings { get; } = new() { DateParseHandling = DateParseHandling.None };

        /// <summary>As JToken.Parse (one value, comments after it passed over, anything else after it refused).</summary>
        public static JToken Parse(string json)
        {
            using var reader = Reader(json);
            var token = JToken.Load(reader);
            while (reader.Read()) { }
            return token;
        }

        /// <summary>As JObject.Parse.</summary>
        public static JObject ParseObject(string json)
        {
            using var reader = Reader(json);
            var token = JObject.Load(reader);
            while (reader.Read()) { }
            return token;
        }

        // The reader's buffers from a pool: a string value is read into a buffer that doubles as it fills, and the editor
        // page's report of a long document (its whole text one string) made a run of large objects each time - about
        // two thirds of what reading such a report allocated (the audit's P15, 2026-12-23).
        private static JsonTextReader Reader(string json) => new(new StringReader(json)) { DateParseHandling = DateParseHandling.None, ArrayPool = CharPool.Instance };

        // Netstandard 2.0 has no ArrayPool (System.Buffers is a package): the reader's two buffers kept for the thread's
        // next read (the read text, and the JSON as it is read - both grow to a long string's length), each up to
        // KeptChars; a longer one is let go.
        private sealed class CharPool : IArrayPool<char>
        {
            public static readonly CharPool Instance = new();
            private const int KeptChars = 4 * 1024 * 1024;
            [System.ThreadStatic] private static char[]? first, second;

            public char[] Rent(int minimumLength)
            {
                if (first != null && first.Length >= minimumLength) { var a = first; first = null; return a; }
                if (second != null && second.Length >= minimumLength) { var a = second; second = null; return a; }
                return new char[minimumLength];
            }

            public void Return(char[] array)
            {
                if (array.Length > KeptChars) return;
                if (first == null || (second != null && first.Length < second.Length && first.Length < array.Length)) first = array;
                else if (second == null || second.Length < array.Length) second = array;
            }
        }
    }
}
