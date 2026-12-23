using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The exports this window asked its editor page for and has no answer to yet: the file to write and the format
    /// stay here, and the page is given a ticket only. The page's answer (the HTML) names the ticket; an answer with no
    /// ticket, one never given or one answered already is refused. The page used to be handed the file's path and the
    /// answer's path was written to as it came back - any script in the page could have the app write a file of its
    /// own content anywhere the user can (the Startup folder), with no export asked for (the audit of 2026-12-07, A3).
    /// Plain .NET, so the tests run it.
    /// </summary>
    public sealed class PendingExports
    {
        /// <summary>
        /// An export waiting for the page's HTML; a print (the HTML shown in the print preview) has no file. DocumentPath:
        /// the document it was asked for (null when not saved), whose computer the export may read pictures from.
        /// </summary>
        public sealed record Export(int ConfigId, string FilePath, string DocumentPath = null)
        {
            public bool IsPrint => FilePath == null;
        }

        /// <summary>More than a window asks for at once; the oldest goes when another is asked for (a page that never answered).</summary>
        public const int Limit = 8;

        private readonly List<(string Ticket, Export Export)> pending = new();

        public int Count { get { lock (pending) return pending.Count; } }

        /// <summary>A new export's ticket: 128 random bits, for this export alone.</summary>
        public string Add(int configId, string filePath, string documentPath = null)
        {
            if (string.IsNullOrEmpty(filePath)) throw new ArgumentException("an export needs its file", nameof(filePath));
            return Add(new Export(configId, filePath, documentPath));
        }

        /// <summary>A print's ticket: the page's HTML for it goes to the print preview, to no file.</summary>
        public string AddPrint(string documentPath = null) => Add(new Export(0, null, documentPath));

        private string Add(Export export)
        {
            var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            lock (pending)
            {
                while (pending.Count >= Limit) pending.RemoveAt(0);
                pending.Add((ticket, export));
            }
            return ticket;
        }

        /// <summary>The export a ticket was given for, taken: a ticket answers once. Null for anything else.</summary>
        public Export Take(string ticket)
        {
            if (string.IsNullOrEmpty(ticket)) return null;
            lock (pending)
            {
                var at = pending.FindIndex(p => string.Equals(p.Ticket, ticket, StringComparison.Ordinal));
                if (at < 0) return null;
                var export = pending[at].Export;
                pending.RemoveAt(at);
                return export;
            }
        }
    }
}
