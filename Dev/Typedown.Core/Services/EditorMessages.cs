using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System.Collections.Generic;

namespace Typedown.Core.Services
{
    /// <summary>
    /// What the editor page sends, read: a message's envelope, and for a message sent as the change from the page's
    /// previous one (diffmsg) the host's copy of its text brought up to date. Plain .NET, apart from Transport, so the
    /// tests run it where the app does not build.
    /// </summary>
    public static class EditorMessages
    {
        /// <summary>
        /// How messages to and from the page are written and read. Dates in strings are not looked for: Newtonsoft
        /// reads a string that looks like an ISO date and time into a date value by default, and the text of that is
        /// the regional date format - a copied timestamp reached the clipboard as "12/7/2026 10:30:00 AM", and a pasted
        /// one put the host's copy of the document out of step with the page's (another length), so the changes after
        /// it were applied at the wrong place or dropped (A1).
        /// </summary>
        public static JsonSerializerSettings Settings { get; } = new()
        {
            ContractResolver = new DefaultContractResolver()
            {
                NamingStrategy = new CamelCaseNamingStrategy(true, true)
            },
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 256
        };

        public class EditorMessage
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public JToken Args { get; set; }
            public string Type { get; set; }
            public bool Diff { get; set; }
            public int Start { get; set; }
            public int End { get; set; }
        }

        public static EditorMessage Read(string json) => JsonConvert.DeserializeObject<EditorMessage>(json, Settings);

        /// <summary>A message's arguments (JSON text) as a token tree, its strings as the page wrote them.</summary>
        public static JToken ParseArgs(string json) => Typedown.Automation.JsonText.Parse(json);

        /// <summary>
        /// A diffmsg applied to the texts held for its page: the whole text set, or the change put into the text it was
        /// made from. False when the change has no text to go into or is out of its range: the copy is dropped (the
        /// changes after it, made from a text the host does not have, are dropped too until a whole one comes), and the
        /// caller asks the page to send the next one whole.
        /// </summary>
        public static bool Apply(Dictionary<string, string> texts, EditorMessage msg, out string text)
        {
            // A string token's own value: never the text of whatever else the reader might make of it.
            var args = msg.Args is JValue { Type: JTokenType.String } value ? (string)value.Value : msg.Args?.ToString();
            if (!msg.Diff)
            {
                text = texts[msg.Name] = args;
                return true;
            }
            if (!texts.TryGetValue(msg.Name, out var baseText) || msg.Start < 0 || msg.End < msg.Start || msg.End > baseText.Length)
            {
                texts.Remove(msg.Name);
                text = null;
                return false;
            }
            // One new string: Substring + args + Substring made two more copies of the text first, each a large object
            // for a long document, at every report (the audit's P15).
            text = texts[msg.Name] = string.Concat(baseText.AsSpan(0, msg.Start), args.AsSpan(), baseText.AsSpan(msg.End));
            return true;
        }
    }
}
