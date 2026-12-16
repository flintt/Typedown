using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The app's remote folders (docs/remote-tree-design.md §1): the list (remote-locations.json beside the connections),
    /// and one session per location for every window - its client made from the saved connection (its secret read off the
    /// window's thread), made again when the connection is edited (a new password ends a refused one's stop).
    /// </summary>
    public static class RemoteLocations
    {
        private static readonly object gate = new();
        private static RemoteLocationStore shared;
        private static readonly ConcurrentDictionary<string, RemoteSession> sessions = new();

        /// <summary>One client for every remote document request: no redirects followed by itself, each request its own limit.</summary>
        public static readonly HttpClient Http = StorageHttp.CreateForFiles();

        public static RemoteLocationStore Shared
        {
            get
            {
                lock (gate)
                {
                    if (shared != null) return shared;
                    shared = new RemoteLocationStore(Path.Combine(Config.LocalAppDataFolder, "remote-locations.json"));
                    shared.Changed += OnLocationsChanged;
                    // Every request told in the debug log (no credentials), as the connections' store sets it.
                    StorageClient.Trace ??= Log.Debug;
                    StorageConnectionStore.Changed += OnConnectionsChanged;
                    return shared;
                }
            }
        }

        private static void OnLocationsChanged()
        {
            foreach (var (id, session) in sessions.ToArray())
            {
                if (shared.Get(id) is { } entry) session.Location = entry;
                else sessions.TryRemove(id, out _);
            }
        }

        // A connection edited or removed: every session on it made again on next use.
        private static void OnConnectionsChanged()
        {
            foreach (var session in sessions.Values) session.Reset();
        }

        /// <summary>The location's session, or null when it is not in the list.</summary>
        public static RemoteSession Session(string locationId)
        {
            if (string.IsNullOrEmpty(locationId) || Shared.Get(locationId) is not { } entry) return null;
            return sessions.GetOrAdd(locationId, _ => new RemoteSession(entry, _ => Connect(locationId)));
        }

        /// <summary>The session of a remote path's location (<see cref="RemotePaths"/>).</summary>
        public static RemoteSession SessionOf(string remotePath) => Session(RemotePaths.LocationOf(remotePath));

        private static async Task<(StorageClient, string)> Connect(string locationId)
        {
            var entry = Shared.Get(locationId) ?? throw new RemoteConnectionMissingException(locationId);
            var saved = await StorageConnectionStore.GetAsync(entry.Location.ConnectionId).ConfigureAwait(false)
                ?? throw new RemoteConnectionMissingException(entry.Location.ConnectionId);
            if (!saved.SecretKept || string.IsNullOrEmpty(saved.Connection.Secret)) throw new RemoteCredentialsMissingException(saved.Shown);
            return (StorageClient.Create(Http, entry.Location.On(saved.Connection)), saved.Shown);
        }

        /// <summary>A remote file's or folder's address as copied for the reader: no user name, password or key
        /// (WebDAV: the folder's https address and the path; S3: s3://bucket/key at the endpoint).</summary>
        public static string AddressOf(string remotePath)
        {
            if (!RemotePaths.TryParse(remotePath, out var id, out var rel) || Shared.Get(id) is not { } entry) return null;
            var connection = StorageConnectionStore.All().FirstOrDefault(c => c.Id == entry.Location.ConnectionId)?.Connection;
            if (connection == null) return null;
            var c = entry.Location.On(connection);
            return c.Kind == StorageKind.WebDav
                ? c.Url + StorageClient.EncodePath(c.Folder + rel)
                : $"s3://{c.Bucket}/{c.Folder}{rel}";
        }

        /// <summary>What the reader is told a location is: "WebDAV · https://nas/dav/notes/" or "S3 · s3://bucket/prefix (host)".</summary>
        public static string Describe(RemoteLocationEntry entry)
        {
            var connection = StorageConnectionStore.All().FirstOrDefault(c => c.Id == entry.Location.ConnectionId);
            if (connection == null) return entry.Name;
            var c = entry.Location.On(connection.Connection);
            return (c.Kind == StorageKind.WebDav ? "WebDAV · " : "S3 · ") + c.Describe();
        }
    }
}
