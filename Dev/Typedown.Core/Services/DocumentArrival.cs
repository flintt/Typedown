using System;
using System.Collections.Generic;

namespace Typedown.Core.Services
{
    /// <summary>
    /// A window between two documents: an open or a new document has begun - its tab made or taken, its file read, the
    /// reader perhaps asked about a crash backup - and the editor still holds the text of the document before. Until the
    /// new one is in place (its path, hashes and text, set in one step with no wait between them) nothing is saved or
    /// backed up from the editor: neither the path nor the text can be taken for the other document's. With auto-save
    /// on, a file opened with a crash backup had the previous document's text written into it while the "restore?"
    /// question was up (the path and hashes were the new file's already, the text not yet), and its backup deleted
    /// (the audit of 2026-12-07, A5). Plain .NET, so the reliability tests run it; a window's thread only.
    /// </summary>
    public sealed class DocumentArrival
    {
        private readonly List<Entry> arriving = new();

        private sealed class Entry : IDisposable
        {
            private DocumentArrival owner;
            public string Path { get; }

            public Entry(DocumentArrival owner, string path)
            {
                this.owner = owner;
                Path = path;
            }

            public void Dispose()
            {
                owner?.arriving.Remove(this);
                owner = null;
            }
        }

        /// <summary>A document is on its way into the editor: what the editor holds is not to be written anywhere.</summary>
        public bool Pending => arriving.Count > 0;

        /// <summary>
        /// A document begins to arrive (<paramref name="path"/> null for an untitled one); disposed when it is in place or
        /// given up - once, a second time does nothing.
        /// </summary>
        public IDisposable Begin(string path)
        {
            var entry = new Entry(this, path);
            arriving.Add(entry);
            return entry;
        }

        /// <summary>The file is being opened here though the window's path is not yet its own: open, to another window asking.</summary>
        public bool IsArriving(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            foreach (var entry in arriving)
                if (string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
