using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>The queue of documents on their way to the phone (SendQueue): every edge of its state machine, with a
/// sender made up here - no network, no waiting (the delays are recorded, not slept).</summary>
[TestClass]
public class SendQueueTests
{
    sealed class Harness
    {
        public readonly List<string> Tried = [];
        public readonly List<TimeSpan> Waits = [];
        public readonly List<IReadOnlyList<SendQueueItem<string>>> Runs = [];
        public Func<string, int, CancellationToken, Task<SendOutcome>> Send = (_, _, _) => Task.FromResult(SendOutcome.Sent);
        public readonly SendQueue<string> Queue;
        public int Changes;

        public Harness()
        {
            Queue = new SendQueue<string>(
                async (item, ct) =>
                {
                    int attempt;
                    lock (Tried) { Tried.Add(item.Payload); attempt = Tried.Count(t => t == item.Payload); }
                    return await Send(item.Payload, attempt, ct);
                },
                (wait, ct) => { lock (Waits) Waits.Add(wait); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; });
            Queue.Finished += done => { lock (Runs) Runs.Add(done); };
            Queue.Changed += () => Interlocked.Increment(ref Changes);
        }

        public async Task<IReadOnlyList<SendQueueItem<string>>> Run(params string[] documents)
        {
            Queue.Add(documents);
            await Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            return Runs[^1];
        }
    }

    static string States(IEnumerable<SendQueueItem<string>> items) =>
        string.Join(" ", items.Select(i => i.Payload + ":" + i.State + (i.Failure != SendFailure.None ? "/" + i.Failure : "") + (i.NotTried ? "!" : "")));

    [TestMethod]
    public async Task EveryDocumentIsSentInOrderAndTheQueueIsEmptyAgain()
    {
        var h = new Harness();
        var done = await h.Run("a", "b", "c");
        Assert.AreEqual("a:Sent b:Sent c:Sent", States(done));
        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, h.Tried);
        Assert.IsFalse(h.Queue.Running);
        Assert.AreEqual(0, h.Queue.Total);
        Assert.AreEqual(1, h.Runs.Count);
        Assert.IsTrue(h.Changes >= 4, "a change for each document and the end");
    }

    [TestMethod]
    public async Task ADocumentsOwnProblemDoesNotStopTheRest()
    {
        var h = new Harness { Send = (d, _, _) => Task.FromResult(d == "b" ? new SendOutcome(SendFailure.Item, "the file is gone") : SendOutcome.Sent) };
        var done = await h.Run("a", "b", "c");
        Assert.AreEqual("a:Sent b:Failed/Item c:Sent", States(done));
        Assert.AreEqual("the file is gone", done[1].Said);
        // One whose send throws is its own problem too, and what it threw is kept for the owner.
        var t = new Harness { Send = (d, _, _) => d == "a" ? throw new InvalidOperationException("boom") : Task.FromResult(SendOutcome.Sent) };
        var thrown = await t.Run("a", "b");
        Assert.AreEqual("a:Failed/Item b:Sent", States(thrown));
        Assert.IsInstanceOfType<InvalidOperationException>(thrown[0].Error);
    }

    [TestMethod]
    public async Task NotReachedIsTriedOnceMoreAndThenTheRestAreNotTried()
    {
        var h = new Harness { Send = (d, _, _) => Task.FromResult(d == "a" ? SendOutcome.Sent : new SendOutcome(SendFailure.Offline)) };
        var done = await h.Run("a", "b", "c", "d");
        Assert.AreEqual("a:Sent b:Failed/Offline c:Failed/Offline! d:Failed/Offline!", States(done));
        CollectionAssert.AreEqual(new[] { "a", "b", "b" }, h.Tried, "b twice, c and d never: no timeout waited out for each");
        CollectionAssert.AreEqual(new[] { SendQueue<string>.OfflineRetry }, h.Waits);
    }

    [TestMethod]
    public async Task NotReachedOnceThenReachedGoesOn()
    {
        var h = new Harness { Send = (d, attempt, _) => Task.FromResult(d == "b" && attempt == 1 ? new SendOutcome(SendFailure.Offline) : SendOutcome.Sent) };
        var done = await h.Run("a", "b", "c");
        Assert.AreEqual("a:Sent b:Sent c:Sent", States(done));
        CollectionAssert.AreEqual(new[] { "a", "b", "b", "c" }, h.Tried);
    }

    [TestMethod]
    public async Task TheDaysUploadsUsedUpStopsTheQueueWithoutAskingAgain()
    {
        var h = new Harness { Send = (d, _, _) => Task.FromResult(d == "a" ? SendOutcome.Sent : new SendOutcome(SendFailure.PerDay)) };
        var done = await h.Run("a", "b", "c");
        Assert.AreEqual("a:Sent b:Failed/PerDay c:Failed/PerDay!", States(done));
        CollectionAssert.AreEqual(new[] { "a", "b" }, h.Tried, "no retry: tomorrow");
        Assert.AreEqual(0, h.Waits.Count);
    }

    [TestMethod]
    public async Task AShortWaitTheRelayAsksForIsWaitedOutOnce()
    {
        var h = new Harness { Send = (d, attempt, _) => Task.FromResult(d == "b" && attempt == 1 ? new SendOutcome(SendFailure.RateLimited, RetryAfter: TimeSpan.FromSeconds(7)) : SendOutcome.Sent) };
        var waitingSeen = false;
        h.Queue.Changed += () => waitingSeen |= h.Queue.WaitingForRelay;
        var done = await h.Run("a", "b", "c");
        Assert.AreEqual("a:Sent b:Sent c:Sent", States(done));
        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(7) }, h.Waits);
        Assert.IsTrue(waitingSeen, "the bar can say it waits for the relay");
        Assert.IsFalse(h.Queue.WaitingForRelay);
    }

    [TestMethod]
    public async Task ALongWaitOrASecondRefusalStopsTheQueue()
    {
        var longer = new Harness { Send = (d, _, _) => Task.FromResult(d == "a" ? new SendOutcome(SendFailure.RateLimited, RetryAfter: TimeSpan.FromMinutes(10)) : SendOutcome.Sent) };
        Assert.AreEqual("a:Failed/RateLimited b:Failed/RateLimited!", States(await longer.Run("a", "b")));
        Assert.AreEqual(0, longer.Waits.Count, "ten minutes are not waited out");
        var twice = new Harness { Send = (_, _, _) => Task.FromResult(new SendOutcome(SendFailure.RateLimited, RetryAfter: TimeSpan.FromSeconds(2))) };
        Assert.AreEqual("a:Failed/RateLimited b:Failed/RateLimited!", States(await twice.Run("a", "b")));
        CollectionAssert.AreEqual(new[] { "a", "a" }, twice.Tried);
        // No time given: not waited for.
        var none = new Harness { Send = (_, _, _) => Task.FromResult(new SendOutcome(SendFailure.RateLimited)) };
        Assert.AreEqual("a:Failed/RateLimited", States(await none.Run("a")));
        Assert.AreEqual(0, none.Waits.Count);
    }

    [TestMethod]
    public async Task NoSpaceForOneLeavesTheNextToTry()
    {
        var h = new Harness { Send = (d, _, _) => Task.FromResult(d == "big" ? new SendOutcome(SendFailure.Space) : SendOutcome.Sent) };
        Assert.AreEqual("big:Failed/Space small:Sent", States(await h.Run("big", "small")));
    }

    [TestMethod]
    public async Task AFatalProblemStopsTheQueueAndKeepsWhatFailed()
    {
        var error = new InvalidOperationException("the inbox is lost");
        var h = new Harness { Send = (_, _, _) => Task.FromResult(new SendOutcome(SendFailure.Fatal, Error: error)) };
        var done = await h.Run("a", "b");
        Assert.AreEqual("a:Failed/Fatal b:Failed/Fatal!", States(done));
        Assert.AreSame(error, done[0].Error);
        Assert.IsNull(done[1].Error);
    }

    [TestMethod]
    public async Task CancelStopsTheOneUnderWayAndTheRestAreCanceled()
    {
        var h = new Harness();
        var started = new TaskCompletionSource();
        h.Send = async (d, _, ct) =>
        {
            if (d != "b") return SendOutcome.Sent;
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return SendOutcome.Sent;
        };
        h.Queue.Add(["a", "b", "c"]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(2, h.Queue.Position);
        Assert.AreEqual(3, h.Queue.Total);
        CollectionAssert.AreEqual(new[] { "b", "c" }, h.Queue.Unsent.ToArray());
        h.Queue.Cancel();
        Assert.IsTrue(h.Queue.Stopping);
        await h.Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("a:Sent b:Canceled c:Canceled", States(h.Runs[0]));
        Assert.IsFalse(h.Queue.Running);
        CollectionAssert.AreEqual(new[] { "a", "b" }, h.Tried, "c was never started");
    }

    [TestMethod]
    public async Task AnUploadThatFinishesDespiteTheCancelCountsAsSent()
    {
        var h = new Harness();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        h.Send = async (d, _, _) => { if (d == "a") { started.SetResult(); await release.Task; } return SendOutcome.Sent; };
        h.Queue.Add(["a", "b"]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        h.Queue.Cancel();
        release.SetResult();
        await h.Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("a:Sent b:Canceled", States(h.Runs[0]));
    }

    [TestMethod]
    public async Task AFailureAfterTheCancelIsCanceledNotFailed()
    {
        // A dropped upload reads as "not reached": the reader stopped it, it did not fail, and it is not tried again.
        var h = new Harness();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        h.Send = async (_, _, _) => { started.TrySetResult(); await release.Task; return new SendOutcome(SendFailure.Offline); };
        h.Queue.Add(["a", "b"]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        h.Queue.Cancel();
        release.SetResult();
        await h.Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("a:Canceled b:Canceled", States(h.Runs[0]));
        CollectionAssert.AreEqual(new[] { "a" }, h.Tried);
    }

    [TestMethod]
    public async Task CancelWhileWaitingForTheRelayEndsTheWait()
    {
        var waiting = new TaskCompletionSource();
        var queue = new SendQueue<string>(
            (_, _) => Task.FromResult(new SendOutcome(SendFailure.RateLimited, RetryAfter: TimeSpan.FromSeconds(30))),
            async (_, ct) => { waiting.SetResult(); await Task.Delay(Timeout.Infinite, ct); });
        IReadOnlyList<SendQueueItem<string>>? done = null;
        queue.Finished += d => done = d;
        queue.Add(["a", "b"]);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(queue.WaitingForRelay);
        queue.Cancel();
        await queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("a:Canceled b:Canceled", States(done!));
        Assert.IsFalse(queue.WaitingForRelay);
    }

    [TestMethod]
    public async Task DocumentsAddedWhileItRunsGoToTheEndOfTheSameRun()
    {
        var h = new Harness();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        h.Send = async (d, _, _) => { if (d == "a") { started.SetResult(); await release.Task; } return SendOutcome.Sent; };
        h.Queue.Add(["a", "b"]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        h.Queue.Add(["c", "d"]);
        Assert.AreEqual(4, h.Queue.Total, "the bar's total grows");
        Assert.AreEqual(1, h.Queue.Position);
        release.SetResult();
        await h.Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(1, h.Runs.Count, "one run, one result for both drops");
        Assert.AreEqual("a:Sent b:Sent c:Sent d:Sent", States(h.Runs[0]));
    }

    [TestMethod]
    public async Task DocumentsAddedAfterACancelAreNotSentAndANewRunStartsClean()
    {
        var h = new Harness();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        h.Send = async (d, _, _) => { if (d == "a") { started.SetResult(); await release.Task; } return SendOutcome.Sent; };
        h.Queue.Add(["a"]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        h.Queue.Cancel();
        h.Queue.Add(["late"]);
        release.SetResult();
        await h.Queue.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("a:Sent late:Canceled", States(h.Runs[0]));
        // The next run is not canceled by the last one's cancel.
        var again = await h.Run("x", "y");
        Assert.AreEqual("x:Sent y:Sent", States(again));
        Assert.AreEqual(2, h.Runs.Count);
    }

    [TestMethod]
    public async Task CancelWithNothingRunningDoesNothingAndAnEmptyAddStartsNothing()
    {
        var h = new Harness();
        h.Queue.Cancel();
        h.Queue.Add([]);
        Assert.IsFalse(h.Queue.Running);
        Assert.IsTrue(h.Queue.Completion.IsCompleted);
        Assert.AreEqual("a:Sent", States(await h.Run("a")));
    }

    [TestMethod]
    public async Task AHandlerOfFinishedMayStartTheNextRun()
    {
        // "Try the unsent again" from the result: Add from inside Finished.
        var h = new Harness();
        var first = true;
        h.Send = (_, _, _) => Task.FromResult(first ? new SendOutcome(SendFailure.Item) : SendOutcome.Sent);
        var second = new TaskCompletionSource();
        h.Queue.Finished += done =>
        {
            if (first) { first = false; h.Queue.Add(done.Where(i => i.State == SendState.Failed).Select(i => i.Payload)); }
            else second.SetResult();
        };
        h.Queue.Add(["a"]);
        await second.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(2, h.Runs.Count);
        Assert.AreEqual("a:Sent", States(h.Runs[1]));
    }
}
