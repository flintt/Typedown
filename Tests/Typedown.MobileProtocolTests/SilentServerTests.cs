using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// A server that takes the connection and never answers (2026-12-04, trial 1.4.5.7 on hp: Add cloud storage "testing"
/// for 2.5 minutes, then an IOException from SslStream that nothing caught): the connection is given up on after the
/// client's connect time-out and said as "no answer from host:port in N s"; a caller's own limit or Stop ends it at once.
/// </summary>
[TestClass]
public sealed class SilentServerTests
{
    /// <summary>Accepts TCP connections and never writes a byte (holds them open until the test ends).</summary>
    sealed class Silent : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly List<Socket> held = [];
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public Silent()
        {
            listener.Start();
            _ = Task.Run(async () =>
            {
                try { while (true) { var s = await listener.AcceptSocketAsync(); lock (held) held.Add(s); } }
                catch (Exception) { }
            });
        }
        public void Dispose()
        {
            listener.Stop();
            lock (held) foreach (var s in held) s.Dispose();
        }
    }

    [TestInitialize]
    public void Clear() => StorageClient.ClearBackOff();

    [TestMethod]
    [DataRow(StorageKind.WebDav)]
    [DataRow(StorageKind.S3)]
    public async Task ATlsPortThatNeverAnswersIsGivenUpOnAfterTheConnectTimeout(StorageKind kind)
    {
        using var server = new Silent();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2));
        var connection = new StorageConnection { Kind = kind, Url = $"https://127.0.0.1:{server.Port}/dav/", User = "u", Secret = "p" };
        var clock = Stopwatch.StartNew();
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => StorageClient.TestAccount(http, connection));
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(10), "given up in " + clock.Elapsed);
        Assert.AreEqual(StorageError.Unreachable, e.Kind, e.ToString());
        Assert.AreEqual("timeout", e.Detail, e.ToString());
        Assert.AreEqual($"127.0.0.1:{server.Port}", e.Server);
        Assert.IsTrue(e.Waited >= TimeSpan.FromSeconds(1.5), "waited " + e.Waited);
    }

    [TestMethod]
    public async Task ACallersLimitOrStopEndsItAtOnce()
    {
        using var server = new Silent();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(60));
        var connection = new StorageConnection { Kind = StorageKind.WebDav, Url = $"https://127.0.0.1:{server.Port}/", User = "u", Secret = "p" };
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => StorageClient.TestAccount(http, connection, stop.Token));
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(3), "ended in " + clock.Elapsed);
    }

    [TestMethod]
    public async Task NothingListeningIsUnreachableWithTheServerNamed()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(30));
        var connection = new StorageConnection { Kind = StorageKind.WebDav, Url = $"http://127.0.0.1:{port}/", User = "u", Secret = "p" };
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => StorageClient.TestAccount(http, connection));
        Assert.AreEqual(StorageError.Unreachable, e.Kind);
        Assert.AreEqual($"127.0.0.1:{port}", e.Server);
    }
}
