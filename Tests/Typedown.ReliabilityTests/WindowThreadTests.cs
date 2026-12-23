using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests;

/// <summary>
/// A thread with a SynchronizationContext of its own, as the window's: what an await on it comes back to runs on it,
/// one item at a time. The work a save does there holds the keys typed meanwhile.
/// </summary>
internal sealed class WindowThread : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback, object)> queue = new();
    private readonly Thread thread;

    public WindowThread()
    {
        thread = new Thread(() =>
        {
            SetSynchronizationContext(this);
            foreach (var (callback, state) in queue.GetConsumingEnumerable())
            {
                var clock = Stopwatch.StartNew();
                callback(state);
                Interlocked.Add(ref busyTicks, clock.Elapsed.Ticks);
            }
        }) { IsBackground = true, Name = "window thread (test)" };
        thread.Start();
    }

    public int ThreadId => thread.ManagedThreadId;

    private long busyTicks;

    /// <summary>How long the thread has run items so far: what it could not answer a key in.</summary>
    public TimeSpan Busy => TimeSpan.FromTicks(Interlocked.Read(ref busyTicks));

    public override void Post(SendOrPostCallback d, object state) => queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object state) => throw new NotSupportedException();

    /// <summary><paramref name="work"/> started on the thread, waited for here.</summary>
    public T Run<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(async _ =>
        {
            try { done.SetResult(await work()); }
            catch (Exception ex) { done.SetException(ex); }
        }, null);
        return done.Task.GetAwaiter().GetResult();
    }

    public void Dispose() => queue.CompleteAdding();
}

/// <summary>
/// What a save does before it writes, off the window's thread (the audit of 2026-12-23, P3): the file read again to see
/// whether another program changed it. Its bytes were read asynchronously, but the decoding - UTF-8 checked, the text
/// made, encoded again to compare, the line endings found and replaced: five passes over the file, a charset guess more
/// for one that is not UTF-8 - came back to the window's thread, at every automatic save.
/// </summary>
[TestClass]
public class WindowThreadTests
{
    // UTF-8 that notes which thread decoded with it.
    private sealed class WatchedUtf8 : UTF8Encoding
    {
        public volatile int DecodedOn = -1;

        public WatchedUtf8() : base(false) { }

        public override string GetString(byte[] bytes, int index, int count)
        {
            DecodedOn = Environment.CurrentManagedThreadId;
            return base.GetString(bytes, index, count);
        }
    }

    [TestMethod]
    public void AFileReadForASaveIsDecodedOffTheWindowsThread()
    {
        using var directory = new TestDirectory();
        var path = directory.File("document.md");
        File.WriteAllText(path, "# title\r\n\r\nsome text\r\n", new UTF8Encoding(false));
        var encoding = new WatchedUtf8();
        using var window = new WindowThread();

        var text = window.Run(async () => (await TextFileFormat.ReadAsync(path, encoding)).Text);

        Assert.AreEqual("# title\n\nsome text\n", text, "read as before");
        // A file with no byte order mark is decoded in the encoding given (the reader's choice).
        Assert.AreNotEqual(-1, encoding.DecodedOn, "decoded in the encoding given");
        Assert.AreNotEqual(window.ThreadId, encoding.DecodedOn, "not decoded on the window's thread");
    }

    // The numbers behind the item: how long the window's thread was held per read of a file this size, before and after.
    [TestMethod]
    public void AReadForASaveHardlyHoldsTheWindowsThread()
    {
        using var directory = new TestDirectory();
        var path = directory.File("long.md");
        var line = "一段中文和 some English, 第二句。\n";
        var sb = new StringBuilder();
        while (sb.Length < 1_000_000) sb.Append(line);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        using var window = new WindowThread();
        // Warmed up first: the first read loads the code.
        window.Run(async () => (await TextFileFormat.ReadAsync(path)).Text.Length);

        const int reads = 5;
        var before = window.Busy;
        var total = Stopwatch.StartNew();
        for (var i = 0; i < reads; i++)
            window.Run(async () => (await TextFileFormat.ReadAsync(path)).Text.Length);
        var held = (window.Busy - before).TotalMilliseconds / reads;

        Console.WriteLine($"{sb.Length:N0} characters, UTF-8: the window's thread held {held:0.0} ms a read ({total.Elapsed.TotalMilliseconds / reads:0.0} ms a read in all)");
        Assert.IsTrue(held < 10, $"held {held:0.0} ms a read");

        // A file that is not UTF-8 (GBK) is guessed at too.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var gbk = directory.File("gbk.md");
        File.WriteAllText(gbk, sb.ToString(), Encoding.GetEncoding("gb18030"));
        window.Run(async () => (await TextFileFormat.ReadAsync(gbk)).Text.Length);
        before = window.Busy;
        total.Restart();
        for (var i = 0; i < reads; i++)
            window.Run(async () => (await TextFileFormat.ReadAsync(gbk)).Text.Length);
        held = (window.Busy - before).TotalMilliseconds / reads;
        Console.WriteLine($"{sb.Length:N0} characters, GBK: the window's thread held {held:0.0} ms a read ({total.Elapsed.TotalMilliseconds / reads:0.0} ms a read in all)");
        Assert.IsTrue(held < 10, $"held {held:0.0} ms a read (GBK)");
    }
}
