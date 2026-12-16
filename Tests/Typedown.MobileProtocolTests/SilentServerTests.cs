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

    /// <summary>
    /// HTTP that answers the first request on each connection and keeps it alive, then never answers another on it - a
    /// kept-alive connection dropped without a word (Jianguoyun, 2026-12-04: Test connection fine, Save then hung).
    /// </summary>
    sealed class DropsKeptAlive : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly List<Socket> held = [];
        public int Connections;
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public DropsKeptAlive()
        {
            listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var socket = await listener.AcceptSocketAsync();
                        lock (held) held.Add(socket);
                        Interlocked.Increment(ref Connections);
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var buffer = new byte[8192];
                                var seen = "";
                                while (!seen.Contains("\r\n\r\n"))
                                {
                                    var n = await socket.ReceiveAsync(buffer, SocketFlags.None);
                                    if (n == 0) return;
                                    seen += System.Text.Encoding.ASCII.GetString(buffer, 0, n);
                                }
                                await socket.SendAsync(System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: keep-alive\r\n\r\nok"), SocketFlags.None);
                                // Whatever comes next on this connection: read and never answered.
                                while (await socket.ReceiveAsync(buffer, SocketFlags.None) > 0) { }
                            }
                            catch (Exception) { }
                        });
                    }
                }
                catch (Exception) { }
            });
        }
        public void Dispose()
        {
            listener.Stop();
            lock (held) foreach (var s in held) s.Dispose();
        }
    }

    [TestMethod]
    public async Task ARequestOnAKeptAliveConnectionThatWasDroppedIsSentAgainOnANewOne()
    {
        using var server = new DropsKeptAlive();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(3));
        var client = StorageClient.Create(http, new StorageConnection { Kind = StorageKind.WebDav, Url = $"http://127.0.0.1:{server.Port}/", User = "u", Secret = "p" });
        CollectionAssert.AreEqual("ok"u8.ToArray(), await client.Get("a.json"));
        var clock = Stopwatch.StartNew();
        CollectionAssert.AreEqual("ok"u8.ToArray(), await client.Get("b.json"));
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(8), "answered in " + clock.Elapsed);
        Assert.AreEqual(2, server.Connections, "the second request went again on a new connection");
    }

    /// <summary>The relay on the app's HTTP configuration: one that takes the connection and never answers fails within
    /// the connect time-out (its sends once more for a GET), not the 120 s the relay client had (2026-12-04).</summary>
    [TestMethod]
    public async Task TheRelayGivesUpOnASilentServerWithinItsLimits()
    {
        using var server = new Silent();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2));
        var relay = new Typedown.MobileProtocol.RelayClient(http, new Uri($"https://127.0.0.1:{server.Port}/"));
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => relay.Objects("inbox", "token"));
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(8), "a GET (sent twice) given up in " + clock.Elapsed);
        clock.Restart();
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => relay.OpenInbox("inbox", "pc"));
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(5), "a POST (sent once) given up in " + clock.Elapsed);
    }
}
