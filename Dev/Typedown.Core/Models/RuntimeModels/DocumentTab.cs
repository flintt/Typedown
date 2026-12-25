using System.ComponentModel;
using System.IO;
using Typedown.Core.Utilities;

namespace Typedown.Core.Models
{
    /// <summary>
    /// One open document in the tab strip. The active tab's state lives in EditorViewModel/FileViewModel;
    /// background tabs keep a snapshot here (text, hashes, cursor, undo history) that is restored on switch.
    /// </summary>
    public partial class DocumentTab : INotifyPropertyChanged
    {
        /// <summary>
        /// The document's identity for the automation API (docs/automation-api-spec.md): from the tab's creation to
        /// its close, or until the tab is reused for another document. Not the path: an untitled document has none,
        /// and Save As changes it.
        /// </summary>
        public string DocumentId { get; private set; } = NewDocumentId();


        /// <summary>
        /// Advanced only when the document text really changes: an edit, an undo or redo, a reload from disk.
        /// Loads into the editor, tab and mode switches and saves leave it where it is (they change the internal
        /// load id instead). Interpreted together with the process's instance id.
        /// </summary>
        public long Revision { get; private set; }

        public void NoteTextChanged() => Revision++;

        /// <summary>The tab now holds a different document (a preview or blank tab reused for an open or new file).</summary>
        public void BecomeNewDocument()
        {
            DocumentId = NewDocumentId();
            Revision = 0;
        }

        /// <summary>A document recovered from its backup keeps the id it had, and so its backup file.</summary>
        public void RestoreIdentity(string documentId)
        {
            DocumentId = documentId;
            Revision = 0;
        }

        private static string NewDocumentId() => System.Guid.NewGuid().ToString("N");

        public string FilePath { get; set; }

        /// <summary>The encoding, byte order mark and line ending the file was opened with.</summary>
        public Utilities.TextFileFormat FileFormat { get; set; } = Utilities.TextFileFormat.Default;

        public string Markdown { get; set; }

        /// <summary>
        /// A tab of the last session not read yet (only its file is known): the start shows the active document first and
        /// reads these after it (FileViewModel.LoadIntoTab), or when one is switched to first.
        /// </summary>
        public bool Pending { get; set; }

        public ulong CurrentHash { get; set; }

        public ulong FileHash { get; set; }

        public ulong DiskHash { get; set; }

        public bool Saved { get; set; } = true;

        public bool AutoSavedSucc { get; set; } = true;

        /// <summary>Why auto-save last held this document back (EditorViewModel.AutoSaveHeldBack), or null.</summary>
        public string AutoSaveHeldBack { get; set; }

        public bool FileLoaded { get; set; }

        public CursorState Cursor { get; set; }

        public ContentHistory History { get; set; } = new();

        public bool IsDirty { get; set; }

        /// <summary>Content hash last written to this tab's crash backup, so an unchanged background tab is not re-backed each tick.</summary>
        public ulong BackupHash { get; set; }

        /// <summary>
        /// The home page asked for on this tab (HomeViewModel): shown while the tab is a blank document, given up for good
        /// once something is written in it or a file opened in it.
        /// </summary>
        public bool ShowHome { get; set; }

        /// <summary>Opened by a single click in the file tree: the next single-click open replaces this tab (VS Code style).</summary>
        public bool IsPreview { get; set; }

        /// <summary>
        /// A read-only view of the host's (a comparison of two texts) rather than a document: never saved, backed up or
        /// brought back with the session; null for a document.
        /// </summary>
        public DocumentView View { get; init; }

        public string Title => View != null ? View.Title : string.IsNullOrEmpty(FilePath) ? Locale.GetString("Untitled") : Path.GetFileName(FilePath);

        public string DisplayTitle => (IsDirty ? $"{Title} •" : Title) + (RemoteMark != null ? " " + RemoteMark : "");

        /// <summary>A remote document's mark (docs/remote-tree-design.md §3.2): ↑ waiting or going up, ! a conflict or a
        /// failure; null when there is nothing to see. Set by its window as the upload's state changes.</summary>
        public string RemoteMark { get; set; }

        /// <summary>Its file is a remote document's working copy.</summary>
        public bool IsRemote => Services.RemoteLocations.IsWorkingCopy(FilePath);

        /// <summary>The widest the tab's title is drawn: with the unsaved mark (and bold, as the tab shown is) - the width a tab keeps.</summary>
        public string WidestTitle => $"{Title} • !";

        // A remote document's is where it is on the server ("My NAS / 2026 / a.md"), never the working copy's path.
        public string ToolTip => View != null ? View.ToolTip ?? View.Title : string.IsNullOrEmpty(FilePath) ? Title : Services.RemoteLocations.ShownOf(FilePath) ?? FilePath;

        /// <summary>A view's title or tooltip changed (its document renamed, another version picked): the strip shows it.</summary>
        public void ViewTitleChanged()
        {
            foreach (var name in new[] { nameof(Title), nameof(DisplayTitle), nameof(WidestTitle), nameof(ToolTip) })
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
