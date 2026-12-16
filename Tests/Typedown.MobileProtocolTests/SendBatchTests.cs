using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>A batch of documents for the phone before anything is sent (SendBatch): which dropped things are documents,
/// and which of them the relay's allowance takes. No files, no network.</summary>
[TestClass]
public class SendBatchTests
{
    const long MB = 1024 * 1024;
    static readonly RelayLimits Free = new("free", 2 * MB, 5 * MB, 3, 20, null);

    static BatchCollected Collect(IEnumerable<string> dropped, Dictionary<string, string[]>? folders = null) =>
        SendBatch.Collect(dropped, p => folders?.ContainsKey(p) == true, p => folders![p]);

    [TestMethod]
    public void MarkdownAndTextAreDocumentsNothingElse()
    {
        foreach (var yes in new[] { @"C:\a\b.md", @"C:\a\B.MD", "/x/y.markdown", @"C:\a\notes.txt", @"C:\a.b\c.Txt" })
            Assert.IsTrue(SendBatch.IsDocument(yes), yes);
        foreach (var no in new[] { @"C:\a\b.png", @"C:\a\b.pdf", @"C:\a\b.mdx", @"C:\a\md", @"C:\a.md\b", @"C:\a\b.md.bak", "", @"C:\a\b.docx" })
            Assert.IsFalse(SendBatch.IsDocument(no), no);
    }

    [TestMethod]
    public void OtherTypesAreCountedAndLeftOutDuplicatesCountOnce()
    {
        var c = Collect([@"C:\d\a.md", @"C:\d\p.png", @"C:\d\b.txt", @"c:\D\A.MD", @"C:\d\q.pdf", @"C:\d\a.md"]);
        CollectionAssert.AreEqual(new[] { @"C:\d\a.md", @"C:\d\b.txt" }, c.Documents.Select(d => d.Path).ToArray(), "in the drop's order, each once");
        Assert.AreEqual(2, c.Others);
        Assert.AreEqual(2, c.Duplicates, "the same path in another case is the same file");
        Assert.AreEqual(2, c.Found);
        Assert.IsFalse(c.TooMany);
        Assert.IsFalse(c.Truncated);
    }

    [TestMethod]
    public void AFolderGivesTheDocumentsDirectlyInItSortedAndSaysWhereTheyCameFrom()
    {
        // filesIn gives the files directly in the folder (the caller lists no subfolders).
        var folders = new Dictionary<string, string[]> { [@"C:\notes"] = [@"C:\notes\z.md", @"C:\notes\pic.png", @"C:\notes\a.markdown"] };
        var c = Collect([@"C:\notes", @"C:\one.md", @"C:\notes\z.md"], folders);
        CollectionAssert.AreEqual(new[] { @"C:\notes\a.markdown", @"C:\notes\z.md", @"C:\one.md" }, c.Documents.Select(d => d.Path).ToArray());
        Assert.AreEqual(@"C:\notes", c.Documents[0].Folder);
        Assert.IsNull(c.Documents[2].Folder);
        Assert.AreEqual(1, c.Others, "the picture in the folder");
        Assert.AreEqual(1, c.Duplicates, "a file dropped with its folder counts once");
    }

    [TestMethod]
    public void AFolderThatCannotBeListedIsLeftOutNotThrown()
    {
        var c = SendBatch.Collect([@"C:\locked", @"C:\a.md"], p => p == @"C:\locked", _ => throw new UnauthorizedAccessException());
        Assert.AreEqual(1, c.Documents.Count);
        Assert.AreEqual(1, c.Others);
    }

    [TestMethod]
    public void TwentyAreTakenTwentyOneAreNot()
    {
        var twenty = Collect(Enumerable.Range(1, 20).Select(i => $@"C:\d\{i:00}.md"));
        Assert.AreEqual(20, twenty.Documents.Count);
        Assert.IsFalse(twenty.TooMany);
        var more = Collect(Enumerable.Range(1, 21).Select(i => $@"C:\d\{i:00}.md").Append(@"C:\d\x.png"));
        Assert.IsTrue(more.TooMany);
        Assert.AreEqual(0, more.Documents.Count, "none is taken: the reader splits them, nothing is dropped silently");
        Assert.AreEqual(21, more.Found);
        Assert.AreEqual(1, more.Others);
    }

    [TestMethod]
    public void ADragOfThousandsLooksAtNoMoreThanTheLimit()
    {
        var asked = 0;
        var c = SendBatch.Collect(Enumerable.Range(1, 5000).Select(i => { asked++; return $@"C:\d\{i}.png"; }), _ => false, _ => []);
        Assert.IsTrue(c.Truncated);
        Assert.AreEqual(SendBatch.MaxEntries, c.Others);
        Assert.IsTrue(asked <= SendBatch.MaxEntries + 1, $"stopped at the limit, asked for {asked}");
        // A folder of thousands: listed up to the limit only.
        var listed = 0;
        var f = SendBatch.Collect([@"C:\big"], _ => true, _ => Enumerable.Range(1, 100000).Select(i => { listed++; return $@"C:\big\{i}.md"; }));
        Assert.IsTrue(f.Truncated);
        Assert.IsTrue(f.TooMany);
        Assert.IsTrue(listed <= SendBatch.MaxEntries + 1, $"listed {listed}");
    }

    [TestMethod]
    public void NoLimitsTakesEverythingNotBlocked()
    {
        var plan = SendBatch.Plan([new(50 * MB), new(1, BatchReason.Missing), new(3)], null, 999, 999 * MB);
        CollectionAssert.AreEqual(new[] { BatchReason.None, BatchReason.Missing, BatchReason.None }, plan.ToArray());
    }

    [TestMethod]
    public void OverTheLimitPerDocumentIsOutAndUsesNoneOfTheDay()
    {
        var limits = Free with { PerDay = 2 };
        var plan = SendBatch.Plan([new(3 * MB), new(MB), new(MB), new(MB)], limits, 0, 0);
        CollectionAssert.AreEqual(new[] { BatchReason.OverDocument, BatchReason.None, BatchReason.None, BatchReason.OverPerDay }, plan.ToArray());
    }

    [TestMethod]
    public void TheDaysUploadsAreCountedDownFromWhatIsLeft()
    {
        // 20 a day, 17 used: three of five go.
        var plan = SendBatch.Plan(Enumerable.Repeat(new BatchSize(1000), 5).ToList(), Free, 17, 0);
        Assert.AreEqual(3, plan.Count(r => r == BatchReason.None));
        CollectionAssert.AreEqual(new[] { BatchReason.OverPerDay, BatchReason.OverPerDay }, plan.Skip(3).ToArray());
        // All used (or more, as another PC's count may say): none.
        Assert.IsTrue(SendBatch.Plan([new(1000)], Free, 20, 0).All(r => r == BatchReason.OverPerDay));
        Assert.IsTrue(SendBatch.Plan([new(1000)], Free, 25, 0).All(r => r == BatchReason.OverPerDay));
        // A blocked document uses none of the day.
        var blocked = SendBatch.Plan([new(1000, BatchReason.Unreadable), new(1000)], Free, 19, 0);
        CollectionAssert.AreEqual(new[] { BatchReason.Unreadable, BatchReason.None }, blocked.ToArray());
    }

    [TestMethod]
    public void TheSpaceLeftIsFilledAndASmallerOneAfterStillFits()
    {
        // 5 MB in all, 3 MB held: 2 MB left. 1.5 fits, the next 1.5 does not, 0.4 does.
        var plan = SendBatch.Plan([new(MB * 3 / 2), new(MB * 3 / 2), new(MB * 2 / 5)], Free, 0, 3 * MB);
        CollectionAssert.AreEqual(new[] { BatchReason.None, BatchReason.OverSpace, BatchReason.None }, plan.ToArray());
        // One over space uses none of the day's uploads.
        var day = SendBatch.Plan([new(2 * MB), new(1000)], Free with { PerDay = 1 }, 0, 4 * MB);
        CollectionAssert.AreEqual(new[] { BatchReason.OverSpace, BatchReason.None }, day.ToArray());
    }

    [TestMethod]
    public void APreviousVersionGivesItsRoomBackOnlyAfterTheNewOneIsThere()
    {
        // 5 MB, 4 MB held (2 of them this document's previous version): the new 2 MB does not fit beside the old one...
        Assert.AreEqual(BatchReason.OverSpace, SendBatch.Plan([new(2 * MB, ReplacedBytes: 2 * MB)], Free, 0, 4 * MB)[0]);
        // ...but 1 MB does, and then the old 2 MB are free for the next.
        var plan = SendBatch.Plan([new(MB, ReplacedBytes: 2 * MB), new(2 * MB)], Free, 0, 4 * MB);
        CollectionAssert.AreEqual(new[] { BatchReason.None, BatchReason.None }, plan.ToArray());
        // Never more room than the relay gives in all.
        var odd = SendBatch.Plan([new(1, ReplacedBytes: 100 * MB), new(2 * MB), new(2 * MB), new(2 * MB)], Free, 0, 0);
        Assert.AreEqual(BatchReason.OverSpace, odd[3]);
    }

    [TestMethod]
    public void TodaysUploadsAreThePcsCountOrTheRelaysListWhicheverIsMore()
    {
        var now = new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.FromHours(8)); // 15:30 UTC on the 7th
        string?[] listed = ["2026-12-07T01:00:00Z", "2026-12-06T23:59:59Z", null, "2026-12-07T15:00:00Z"];
        Assert.AreEqual(2, SendBatch.UploadsToday(null, 0, listed, now));
        Assert.AreEqual(5, SendBatch.UploadsToday("2026-12-07", 5, listed, now), "the PC's own count: uploads since deleted are not listed");
        Assert.AreEqual(2, SendBatch.UploadsToday("2026-12-06", 9, listed, now), "yesterday's count is not today's");
        // The day is UTC's, as the relay counts: 00:30 local on the 8th at +8 is still the 7th.
        Assert.AreEqual(1, SendBatch.UploadsToday(null, 0, ["2026-12-07T16:10:00Z"], new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.FromHours(8))));
    }
}
