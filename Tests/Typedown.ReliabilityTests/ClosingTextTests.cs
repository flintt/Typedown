using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Services;

namespace Typedown.ReliabilityTests;

/// <summary>
/// A window closed with Keep unsaved changes when closing on, its page gone or coming back (E2E KU02, 2026-12-24): the web
/// view's browser ended (as an update of the app ends it), a new web view made and its page loading, and the window closed
/// meanwhile. The close's flush went to the page still loading, which never answers it; the new page asked for its settings
/// before the flush's wait was over, so the page counted as there again, the flush as not answered - and the close asked
/// about every unsaved tab, the window left with "Do you want to save changes?" on it. The page as a close sees it is
/// modelled here and driven through the production ClosingText; the production close is read for how it uses it (the app
/// itself builds on Windows only - the race is driven in the real window by KU02, closing at once by KU03).
/// </summary>
[TestClass]
public class ClosingTextTests
{
    // The page as a close sees it. A flush posted while it is away (no process, or a new page whose script does not listen
    // yet) is never answered; one posted while it is there is answered with what it shows, unless it is hung.
    private sealed class Page
    {
        public bool Away;
        public bool Hung;
        public string Shows = "";
        public string HostText = "";
        public int Flushes;
        // What happens while a flush waits for its answer (the new page coming in, say).
        public Action DuringTheWait;

        public async Task<bool> Flush()
        {
            Flushes++;
            var postedTo = Away ? null : this;
            await Task.Yield();
            DuringTheWait?.Invoke();
            DuringTheWait = null;
            if (postedTo == null || Hung) return false;
            HostText = Shows;
            return true;
        }

        // A new page has asked for its settings: it shows the host's text, and answers from now on.
        public void NewPageIn()
        {
            Away = false;
            Shows = HostText;
        }
    }

    private static Task<ClosingText.Source> Close(Page page) =>
        ClosingText.BringInAsync(page.Flush, () => page.Away, page.Flush);

    // The rule before (TabsViewModel.AskToSaveAll up to 2026-12-24): kept without a question only when the page answered or
    // there was no page at the end of the wait; otherwise every unsaved tab was asked about.
    private static bool KeptBefore(bool flushed, bool awayAtTheEnd) => flushed || awayAtTheEnd;

    [TestMethod]
    public async Task A_page_that_answers_is_asked_once()
    {
        var page = new Page { Shows = "typed", HostText = "typed but the last key" };
        Assert.AreEqual(ClosingText.Source.Page, await Close(page));
        Assert.AreEqual(1, page.Flushes);
        Assert.AreEqual("typed", page.HostText);
    }

    [TestMethod]
    public async Task A_new_page_in_before_the_flush_gave_up_is_asked_again_and_the_close_keeps_without_asking()
    {
        // The close's flush goes to the page still loading; the new page asks for its settings before the wait is over,
        // and the reader types into it.
        var page = new Page { Away = true, HostText = "the host's text" };
        page.DuringTheWait = () => { page.NewPageIn(); page.Shows += ", and typed into the new page"; };
        var source = await Close(page);
        Assert.AreEqual(ClosingText.Source.PageAgain, source);
        Assert.IsTrue(ClosingText.FromPage(source));
        Assert.AreEqual(2, page.Flushes, "asked once more, the new page being there");
        Assert.AreEqual("the host's text, and typed into the new page", page.HostText, "what was typed into the new page is kept too");
        // What the close did before: the first flush not answered and the page there again at the end of its wait - asked.
        Assert.IsFalse(KeptBefore(flushed: false, awayAtTheEnd: page.Away), "the rule before asked here (KU02's failure)");
    }

    [TestMethod]
    public async Task No_page_at_the_end_of_the_wait_keeps_the_hosts_text_without_waiting_for_one()
    {
        // The process gone and no new page yet (an update ends the browser and the window's close comes at once).
        var page = new Page { Away = true, HostText = "the host's text" };
        Assert.AreEqual(ClosingText.Source.HostNoPage, await Close(page));
        Assert.AreEqual(1, page.Flushes, "not asked again: there is no page to ask");
        Assert.AreEqual("the host's text", page.HostText);
        Assert.IsTrue(KeptBefore(flushed: false, awayAtTheEnd: true), "kept before too");
    }

    [TestMethod]
    public async Task A_page_there_that_does_not_answer_twice_keeps_the_hosts_text_and_nothing_is_asked()
    {
        var page = new Page { Hung = true, Shows = "typed", HostText = "typed but the last key" };
        var source = await Close(page);
        Assert.AreEqual(ClosingText.Source.HostNoAnswer, source);
        Assert.IsFalse(ClosingText.FromPage(source));
        Assert.AreEqual(2, page.Flushes);
        Assert.AreEqual("typed but the last key", page.HostText, "what the page last reported is kept");
        Assert.IsFalse(KeptBefore(flushed: false, awayAtTheEnd: false), "the rule before asked here");
    }

    [TestMethod]
    public async Task A_slow_page_answering_the_second_time_is_taken()
    {
        var page = new Page { Shows = "typed", HostText = "typed but the last key" };
        var first = true;
        Task<bool> Flush() { if (first) { first = false; return Task.FromResult(false); } return page.Flush(); }
        Assert.AreEqual(ClosingText.Source.PageAgain, await ClosingText.BringInAsync(Flush, () => page.Away, Flush));
        Assert.AreEqual("typed", page.HostText);
    }

    // ---- the production close ----

    private static string Source => File.ReadAllText(Path.Combine(Repository.Root, "Dev", "Typedown.Core", "ViewModels", "TabsViewModel.cs"));

    private static string Body(string source, string signature)
    {
        var at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.IsTrue(at >= 0, signature);
        var open = source.IndexOf('{', at);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source.Substring(open, i - open + 1);
        }
        Assert.Fail("no end of " + signature);
        return null;
    }

    private static string WithoutComments(string code) => Regex.Replace(code, @"^\s*//.*$", "", RegexOptions.Multiline);

    [TestMethod]
    public void The_close_keeping_unsaved_documents_brings_the_text_in_through_ClosingText_and_keeps_whatever_the_page_did()
    {
        var body = WithoutComments(Body(Source, "public async Task<bool> AskToSaveAll()"));
        var keep = body.IndexOf("if (keep)", StringComparison.Ordinal);
        var bring = body.IndexOf("ClosingText.BringInAsync(", StringComparison.Ordinal);
        var kept = body.IndexOf("await FileViewModel.KeepUnsavedAsync()", StringComparison.Ordinal);
        var asking = body.IndexOf("foreach (var tab in Tabs.ToList())", StringComparison.Ordinal);
        Assert.IsTrue(keep >= 0 && keep < bring && bring < kept && kept < asking, "with Keep on: the text brought in, the documents kept, before any question");
        // The keeping depends on nothing the page did: no flushed or PageAway on the way to it (the rule before).
        var between = body.Substring(bring, kept - bring + "await FileViewModel.KeepUnsavedAsync()".Length);
        Assert.IsFalse(Regex.IsMatch(between, @"if \([^)]*(flushed|PageAway)[^)]*\)\s*(&&\s*)?await FileViewModel\.KeepUnsavedAsync"), "the keeping is not conditioned on the page's answer");
        StringAssert.Contains(between, "if (await FileViewModel.KeepUnsavedAsync()");
        // Asked again with the page given the time to take its document in.
        StringAssert.Contains(between, "WaitForLoadAsync(");
    }
}
