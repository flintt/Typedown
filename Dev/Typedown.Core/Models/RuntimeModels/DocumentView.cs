using System;

namespace Typedown.Core.Models
{
    /// <summary>
    /// A read-only view in a tab of its own (TabsViewModel.ShowView): a text shown rendered, marked against another - its
    /// baseline - as review mode marks revisions (the page's services/reviewSession.ts, the payload's compare), with a bar
    /// of the host's above it. Not a document: it is never saved, auto-saved or backed up, not brought back with the
    /// session, never unsaved, not offered to automation clients, and it changes nothing of a document's own review. The
    /// window is in reading mode while its tab is shown, whatever the reader's mode (SettingsViewModel.ViewHeld), and back
    /// in theirs when another tab is - the reader's own reading mode is not changed. An edition's comparison of a
    /// document's versions is one; what it shows, its words and its bar are the edition's.
    /// </summary>
    public sealed class DocumentView
    {
        /// <summary>How the text is shown: marked against the baseline, as it is, or the baseline alone over it.</summary>
        public const string Markup = "markup", Final = "final", Original = "original";

        /// <summary>The document the view is of: closed, or its tab given to another document, the view's tab goes too.</summary>
        public DocumentTab Owner { get; }

        // The owner's identity when the view was made: a tab reused for another document (a preview tab opened over) has another.
        private readonly string ownerId;

        public DocumentView(DocumentTab owner)
        {
            Owner = owner;
            ownerId = owner?.DocumentId;
        }

        /// <summary>Whether its document is still the one it was made for (in its tab, not another document there now).</summary>
        public bool OwnerIs(DocumentTab tab) => tab != null && tab == Owner && tab.DocumentId == ownerId;

        /// <summary>The host's own, to know its views again (TabsViewModel.ViewsOf).</summary>
        public object Tag { get; set; }

        /// <summary>The tab's title and tooltip.</summary>
        public string Title { get; set; } = "";

        public string ToolTip { get; set; }

        /// <summary>The text shown.</summary>
        public string Text { get; set; } = "";

        /// <summary>What the text is marked against; null: shown as it is, nothing marked.</summary>
        public string Baseline { get; set; }

        /// <summary><see cref="Markup"/>, <see cref="Final"/> or <see cref="Original"/>.</summary>
        public string Showing { get; set; } = Markup;

        /// <summary>The folder the text's relative pictures are read from (its document's); null: the app's default.</summary>
        public string BasePath { get; set; }

        /// <summary>The words over the baseline shown alone (<see cref="Original"/>): what it is, and that it is read-only.</summary>
        public string OriginalBanner { get; set; }

        /// <summary>The host's bar across the top of the document area while the tab is shown.</summary>
        public Microsoft.UI.Xaml.UIElement Bar { get; set; }

        /// <summary>The host's own view over the page while the tab is shown, instead of the page (null: the page).</summary>
        public Microsoft.UI.Xaml.UIElement Cover { get; set; }

        /// <summary>
        /// Called on the window's thread as the tab is about to be shown again (switched to, its page loaded again): the
        /// texts may be brought up to date then (a side that follows its document's live text).
        /// </summary>
        public Action BeforeShown { get; set; }

        /// <summary>
        /// The page's place among the differences, on the window's thread: the one next or previous went to (from 1; 0
        /// before any) and how many there are.
        /// </summary>
        public Action<int, int> PositionChanged { get; set; }

        /// <summary>The tab closed (by the reader, with its document, or by the host).</summary>
        public Action Closed { get; set; }

        /// <summary>Where the reader had scrolled the page to (reading mode has no caret): put back when the tab is shown again.</summary>
        internal double? ScrollTop { get; set; }

        /// <summary>The page's last place among the differences (<see cref="PositionChanged"/>).</summary>
        public (int At, int Count)? Position { get; internal set; }

        /// <summary>What the page takes with the text (its ReviewPayload): read-only, nothing reported back as revisions.</summary>
        internal object Payload(bool withBaseline = true) => Baseline == null ? null : new
        {
            on = true,
            compare = true,
            view = Showing,
            show = Showing == Markup,
            baseline = withBaseline ? Baseline : null,
            revisions = withBaseline ? Array.Empty<object>() : null,
            labels = new { original = OriginalBanner },
        };
    }
}
