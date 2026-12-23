using System;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The HedgeDoc server's address and the addresses it answers with (HedgeDocService): plain .NET, tested on Linux
    /// (Dev/Typedown.Automation.Tests, HedgeDocAddressTests).
    /// </summary>
    public static class HedgeDocAddress
    {
        public static string NormalizeServer(string server)
        {
            server = server?.Trim() ?? "";
            if (server.Length == 0) return "";
            if (!server.Contains("://")) server = "https://" + server;
            return server.TrimEnd('/');
        }

        /// <summary>
        /// Whether an email and password may be sent to the server: https anywhere, plain http only on the local network,
        /// as for storage (Typedown.Storage.PlainHttp; the audit of 2026-12-23, M3 - over plain http the password went to
        /// any server, readable on the way).
        /// </summary>
        public static bool MaySendPassword(string server) =>
            Uri.TryCreate(NormalizeServer(server), UriKind.Absolute, out var uri) && Typedown.Storage.PlainHttp.Allowed(uri);

        /// <summary>
        /// A redirect's Location as an address on the server: a relative one resolved against it; an absolute one for the
        /// same host given the configured scheme (a misconfigured serverURL/proxy commonly hands out http:// for an https
        /// site). Null for anything else - another host, another scheme (file://, an app's protocol): the server's answer
        /// is shown and opened in the browser, and a server (or, over http, anyone on the way) could make it anything
        /// (the audit of 2026-12-23, M3).
        /// </summary>
        public static string NormalizeLocation(string server, Uri location)
        {
            if (location == null || !Uri.TryCreate(server, UriKind.Absolute, out var serverUri)) return null;
            string url;
            if (!location.IsAbsoluteUri)
                url = $"{server}/{location.OriginalString.TrimStart('/')}".TrimEnd('/');
            else if (string.Equals(location.Host, serverUri.Host, StringComparison.OrdinalIgnoreCase) && location.Scheme != serverUri.Scheme
                && (location.Scheme == Uri.UriSchemeHttp || location.Scheme == Uri.UriSchemeHttps))
                url = $"{serverUri.Scheme}://{serverUri.Authority}{location.PathAndQuery}".TrimEnd('/');
            else
                url = location.ToString().TrimEnd('/');
            return IsOnServer(server, url) ? url : null;
        }

        /// <summary>An http(s) address on the server's host.</summary>
        public static bool IsOnServer(string server, string url)
        {
            if (!Uri.TryCreate(server, UriKind.Absolute, out var serverUri) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                && string.Equals(uri.Host, serverUri.Host, StringComparison.OrdinalIgnoreCase)
                && url.StartsWith(uri.Scheme + "://", StringComparison.OrdinalIgnoreCase);
        }
    }
}
