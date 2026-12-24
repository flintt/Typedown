using System;
using System.Threading.Tasks;

namespace Typedown.Core.Services
{
    /// <summary>
    /// A window closing with Keep unsaved changes when closing on: the page's latest text brought in for the documents kept,
    /// and never a question because the page could not hand it over. Its process gone (an update of the app ends the web
    /// view's browser first, then closes the window), a new page still loading, or a page that does not answer: each unsaved
    /// document is kept with the text the host has - what the page reported as it was typed, and what a new page was given.
    /// Asking instead needs a page as well (each unsaved tab is shown to be asked about), and the window stayed, holding the
    /// update up.
    /// <para>
    /// A page there once the first try has failed is asked once more. A flush posted to a page still loading is never
    /// answered, and the new page, given the host's text, can be there before the wait is over: the close then took the page
    /// for one that did not answer and asked about every unsaved tab - the window stayed with "Do you want to save changes?"
    /// on it (E2E KU02, 2026-12-24). Asked again, it hands over what was typed into it meanwhile.
    /// </para>
    /// Plain .NET, so the reliability tests run it.
    /// </summary>
    public static class ClosingText
    {
        public enum Source
        {
            /// <summary>The page handed its text over.</summary>
            Page,
            /// <summary>Handed over when asked again: a new page there by then, or a slow one.</summary>
            PageAgain,
            /// <summary>No page to answer (its process gone, a new one not asking for its settings yet): the host's text.</summary>
            HostNoPage,
            /// <summary>The page there did not answer, asked twice: the host's text.</summary>
            HostNoAnswer,
        }

        /// <param name="flush">The close's flush: true when the page handed its text over.</param>
        /// <param name="pageAway">No page to answer now: its process gone, or a new one not asking for its settings yet.</param>
        /// <param name="again">The page there asked once more, given the time to take its document in first: true when it answered.</param>
        public static async Task<Source> BringInAsync(Func<Task<bool>> flush, Func<bool> pageAway, Func<Task<bool>> again)
        {
            if (await flush()) return Source.Page;
            if (pageAway()) return Source.HostNoPage;
            return await again() ? Source.PageAgain : Source.HostNoAnswer;
        }

        /// <summary>The text kept is the page's own (it answered), not only what the host had.</summary>
        public static bool FromPage(Source source) => source is Source.Page or Source.PageAgain;
    }
}
