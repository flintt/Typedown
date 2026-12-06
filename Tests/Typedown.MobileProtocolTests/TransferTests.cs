using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// An upload that fails told apart (2026-12-05, 1.4.5.10 on a test PC through a PAC proxy: "response ended prematurely" after
/// 60 s said "can't reach the relay, check the network"): the server never reached is "can't connect"; reached and cut off
/// part way - reset, ended, its time out while the body went - is "interrupted", with how far it got.
/// </summary>
[TestClass]
public sealed class TransferTests
{
    static HttpRequestException Http(HttpRequestError error, Exception? inner = null) => new(error, "failed", inner);

    [TestMethod]
    public void TheConnectionItselfFailingIsCannotConnect()
    {
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(Http(HttpRequestError.NameResolutionError, new SocketException((int)SocketError.HostNotFound)), 0));
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(Http(HttpRequestError.ConnectionError, new SocketException((int)SocketError.ConnectionRefused)), 0));
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(Http(HttpRequestError.ProxyTunnelError), 0));
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(Http(HttpRequestError.SecureConnectionError), 0));
        // A connect time-out: nothing of the body sent.
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(new TaskCanceledException("timeout", new TimeoutException()), 0));
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(new IOException("unknown"), 0));
    }

    [TestMethod]
    public void CutOffAfterSomeOfTheBodyWentIsInterrupted()
    {
        var reset = new IOException("Unable to write data to the transport connection", new SocketException((int)SocketError.ConnectionReset));
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(new HttpRequestException("Error while copying content to a stream.", reset), 1_200_000));
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(Http(HttpRequestError.ResponseEnded), 2_300_000));
        // The time for it out while the body went.
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(new TaskCanceledException("timeout", new TimeoutException()), 64 * 1024));
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(new OperationCanceledException(), 1));
    }

    [TestMethod]
    public void TheServerEndingItsAnswerEarlyIsInterruptedEvenWithNothingCounted()
    {
        // "The response ended prematurely": the connection was made and the server (or a proxy) closed it.
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(Http(HttpRequestError.ResponseEnded), 0));
    }

    [TestMethod]
    public void AConnectFailureIsCannotConnectWhateverWasCounted()
    {
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(Http(HttpRequestError.ConnectionError), 5000));
        // The network gone after some went: that one is an interruption.
        Assert.AreEqual(TransferFailure.Interrupted, Transfer.Classify(new IOException("x", new SocketException((int)SocketError.NetworkUnreachable)), 5000));
    }

    [TestMethod]
    public void SizesAndWhetherThereIsAPartToSay()
    {
        var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        Assert.AreEqual("1.2 MB", Transfer.Size(1_258_291, en));
        Assert.AreEqual("1,2 MB", Transfer.Size(1_258_291, de));
        Assert.AreEqual("350 KB", Transfer.Size(350 * 1024, en));
        Assert.AreEqual("1 KB", Transfer.Size(10, en));
        Assert.IsTrue(Transfer.HasPart(1, 2));
        Assert.IsFalse(Transfer.HasPart(0, 2), "nothing went");
        Assert.IsFalse(Transfer.HasPart(2, 2), "all of it handed over (a body that fits the buffers)");
    }

    /// <summary>Takes the request's headers and some of its body, then resets the connection - an upload cut off part way.</summary>
    sealed class CutsOff : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public CutsOff(int after)
        {
            listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var socket = await listener.AcceptSocketAsync();
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var buffer = new byte[8192];
                                long seen = 0;
                                while (seen < after)
                                {
                                    var n = await socket.ReceiveAsync(buffer, SocketFlags.None);
                                    if (n == 0) break;
                                    seen += n;
                                }
                                // A reset, not a close: what a proxy or a line that gave up does.
                                socket.LingerState = new LingerOption(true, 0);
                                socket.Close();
                            }
                            catch (Exception) { }
                        });
                    }
                }
                catch (Exception) { }
            });
        }
        public void Dispose() => listener.Stop();
    }

    [TestMethod]
    public async Task ARelayUploadCutOffPartWaySaysHowFarItGot()
    {
        using var server = new CutsOff(after: 512 * 1024);
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(3));
        var relay = new Typedown.MobileProtocol.RelayClient(http, new Uri($"http://127.0.0.1:{server.Port}/"));
        var blob = new byte[16 * 1024 * 1024];
        var e = await Assert.ThrowsExceptionAsync<UploadInterruptedException>(() => relay.Upload("inbox", "token", "object", blob));
        Assert.AreEqual(blob.Length, e.Total);
        Assert.IsTrue(e.Sent > 0 && e.Sent < blob.Length, "sent " + e.Sent);
    }

    [TestMethod]
    public async Task ARelayNotListeningIsNotAnInterruption()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(3));
        var relay = new Typedown.MobileProtocol.RelayClient(http, new Uri($"http://127.0.0.1:{port}/"));
        var e = await Assert.ThrowsExceptionAsync<HttpRequestException>(() => relay.Upload("inbox", "token", "object", new byte[1024 * 1024]));
        Assert.AreEqual(TransferFailure.CannotConnect, Transfer.Classify(e, 0));
    }

    [TestMethod]
    [DataRow(StorageKind.WebDav)]
    [DataRow(StorageKind.S3)]
    public async Task AnOwnStorageUploadCutOffPartWayIsInterruptedNotUnreachable(StorageKind kind)
    {
        StorageClient.ClearBackOff();
        using var server = new CutsOff(after: 512 * 1024);
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(3));
        var connection = new StorageConnection { Kind = kind, Url = $"http://127.0.0.1:{server.Port}/", User = "u", Secret = "p", Bucket = "b", PathStyle = true, Region = "us-east-1" };
        var client = StorageClient.Create(http, connection);
        var blob = new byte[16 * 1024 * 1024];
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.Put("a.bin", blob));
        Assert.AreEqual(StorageError.Interrupted, e.Kind, e.ToString());
        Assert.AreEqual(blob.Length, e.Total);
        Assert.IsTrue(e.Sent > 0 && e.Sent < blob.Length, "sent " + e.Sent);
    }

    [TestMethod]
    public async Task AnOwnStorageNotListeningIsStillUnreachable()
    {
        StorageClient.ClearBackOff();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var http = StorageHttp.Create(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(3));
        var client = StorageClient.Create(http, new StorageConnection { Kind = StorageKind.WebDav, Url = $"http://127.0.0.1:{port}/", User = "u", Secret = "p" });
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.Put("a.bin", new byte[1024 * 1024]));
        Assert.AreEqual(StorageError.Unreachable, e.Kind, e.ToString());
    }
}
