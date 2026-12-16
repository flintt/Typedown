using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace Typedown.Storage;

/// <summary>How an upload that got no answer failed, as said to the reader.</summary>
public enum TransferFailure
{
    /// <summary>The server was never reached: the name did not resolve, nothing listened, the network or the proxy was not
    /// there, the TLS handshake did not finish - check the network.</summary>
    CannotConnect,
    /// <summary>Reached, and the upload cut off part way: the connection reset or ended while the body went, or the time
    /// for it ran out (a slow line; 2026-12-05 on a test PC through a PAC proxy: "response ended prematurely" after 60 s) - try
    /// again.</summary>
    Interrupted,
}

/// <summary>An upload cut off after the connection was made (<see cref="TransferFailure.Interrupted"/>): how much of it
/// had gone when it was.</summary>
public sealed class UploadInterruptedException(long sent, long total, Exception inner)
    : IOException($"the upload was cut off after {sent} of {total} bytes: {inner.Message}", inner)
{
    /// <summary>The bytes handed to the connection before it failed (some may not have arrived).</summary>
    public long Sent { get; } = sent;
    public long Total { get; } = total;
}

public static class Transfer
{
    /// <summary>
    /// How an upload failed, from the exception and the bytes of its body that had been handed to the connection. Failures
    /// of the connection itself (a name, a refusal, the proxy's tunnel, TLS) are <see cref="TransferFailure.CannotConnect"/>
    /// whatever was counted; past them, any of the body sent - or the server ending the answer early - is
    /// <see cref="TransferFailure.Interrupted"/>; anything else with nothing sent (a connect time-out) cannot connect.
    /// </summary>
    public static TransferFailure Classify(Exception ex, long sent)
    {
        for (var e = (Exception?)ex; e != null; e = e.InnerException)
        {
            if (e is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError })
                return TransferFailure.CannotConnect;
            if (e is System.Security.Authentication.AuthenticationException) return TransferFailure.CannotConnect;
            if (sent == 0 && e is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData
                or SocketError.ConnectionRefused or SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown
                or SocketError.AddressNotAvailable })
                return TransferFailure.CannotConnect;
        }
        if (sent > 0) return TransferFailure.Interrupted;
        for (var e = (Exception?)ex; e != null; e = e.InnerException)
            if (e is HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded }) return TransferFailure.Interrupted;
        return TransferFailure.CannotConnect;
    }

    /// <summary>A size as said with an upload cut off: kB below a megabyte, else megabytes with one decimal
    /// ("350 KB", "1.2 MB", "1,2 MB").</summary>
    public static string Size(long bytes, CultureInfo culture) =>
        bytes < 1024 * 1024
            ? Math.Max(1, (long)Math.Round(bytes / 1024.0)).ToString("0", culture) + " KB"
            : (bytes / (1024.0 * 1024.0)).ToString("0.0", culture) + " MB";

    /// <summary>Whether an interruption has a part to say ("after 1.2 MB of 2.2 MB"): some went, not all of it (a body that
    /// fits the connection's buffers is all "sent" at once, and saying 2.2 of 2.2 MB tells nothing).</summary>
    public static bool HasPart(long sent, long total) => sent > 0 && sent < total;
}

/// <summary>
/// An upload's body that counts the bytes handed to the connection (<see cref="Sent"/>), so a failure can be told apart:
/// the server never reached, or the upload cut off part way and how far it got (<see cref="Transfer.Classify"/>). A copy
/// for a second try (<see cref="StorageHttp.CopyOf"/>) counts into the same count, from nothing again.
/// </summary>
public sealed class CountedContent : HttpContent
{
    const int Chunk = 16 * 1024;
    readonly byte[] data;
    readonly long[] count;

    public CountedContent(byte[] data) : this(data, new long[1]) { }

    CountedContent(byte[] data, long[] count)
    {
        this.data = data;
        this.count = count;
    }

    /// <summary>The bytes of the last try handed to the connection.</summary>
    public long Sent => Interlocked.Read(ref count[0]);

    public long Length => data.Length;

    /// <summary>The same body again (its headers too), counting into this one's count.</summary>
    public CountedContent Again()
    {
        var copy = new CountedContent(data, count);
        foreach (var h in Headers) copy.Headers.TryAddWithoutValidation(h.Key, h.Value);
        return copy;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
    {
        // From nothing on every try (the handler may send a body again on a new connection).
        Interlocked.Exchange(ref count[0], 0);
        for (var at = 0; at < data.Length; at += Chunk)
        {
            var n = Math.Min(Chunk, data.Length - at);
            await stream.WriteAsync(data.AsMemory(at, n), ct);
            Interlocked.Add(ref count[0], n);
        }
    }

    protected override bool TryComputeLength(out long length)
    {
        length = data.Length;
        return true;
    }

    protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new MemoryStream(data, false));
}
