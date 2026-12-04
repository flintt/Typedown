using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Typedown.Core.Utilities;
using Typedown.Storage;
using Windows.Security.Credentials;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The user's storage connections (WebDAV, S3), one set for everything that uses them (docs/remote-storage-design.md
    /// §1 "存储连接": Send to phone's inbox now, opening and saving remote documents later), managed in Settings > Cloud
    /// storage (2026-12-04): where the service is and as whom in storage-connections.json, the password or secret key in
    /// Windows' credential locker - never in a file, a log or the settings (§8). What uses one keeps a
    /// <see cref="StorageLocation"/> (the connection's id, a folder or a bucket and prefix) of its own. Each install keeps
    /// its own (the locker's resource name says which, as Phone reading's does). Moved from the app to the core with the
    /// settings page (Typedown has it too).
    /// </summary>
    public static class StorageConnectionStore
    {
        private static string FilePath => Path.Combine(Config.LocalAppDataFolder, "storage-connections.json");

        private static readonly string VaultResource = "storage-" + Typedown.Automation.Brand.Name.ToLowerInvariant()
            + (Config.IsAutomationTestHost ? "-test" : Config.IsPackaged ? "-msix" : "-exe");

        // Every storage request told in the debug log (host, method, path, status, time; no credentials): set where every
        // use of storage passes first.
        static StorageConnectionStore() => StorageClient.Trace ??= Log.Debug;

        // The credential locker's "element not found".
        private const int VaultNotFound = unchecked((int)0x80070490);
        private static readonly object fileLock = new();

        public sealed record Entry(string Id, string Name, StorageConnection Connection)
        {
            /// <summary>Its name, or where it points when it has none (one saved by Send to phone before names).</summary>
            public string Shown => Name is { Length: > 0 } ? Name : Connection.Kind == StorageKind.WebDav
                ? Connection.Url : $"{(Uri.TryCreate(Connection.Url, UriKind.Absolute, out var u) ? u.Authority : Connection.Url)} (S3)";
        }

        /// <summary>Raised on the thread that saved or removed one: the lists showing them read them again.</summary>
        public static event Action Changed;

        private static JsonObject Read()
        {
            try { return File.Exists(FilePath) ? JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject() : new JsonObject(); }
            catch (System.Text.Json.JsonException) { return new JsonObject(); }
        }

        private static void Write(JsonObject o)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, o.ToJsonString());
            File.Move(temp, FilePath, overwrite: true);
        }

        /// <summary>Every connection, without their secrets.</summary>
        public static IReadOnlyList<Entry> All()
        {
            lock (fileLock)
            {
                return (Read()["connections"] as JsonObject ?? new JsonObject())
                    .Select(p => p.Value is JsonObject c ? new Entry(p.Key, (string)c["name"] ?? "", StorageConnection.FromJson(c)) : null)
                    .Where(e => e != null).ToList();
            }
        }

        /// <summary>A connection with its secret from the locker; null when it is not there. A locker that fails throws.</summary>
        public static Entry Get(string id)
        {
            var entry = All().FirstOrDefault(e => e.Id == id);
            if (entry == null) return null;
            string secret;
            try
            {
                var c = new PasswordVault().Retrieve(VaultResource, id);
                c.RetrievePassword();
                secret = c.Password;
            }
            catch (Exception ex) when (ex.HResult == VaultNotFound) { secret = ""; }
            return entry with { Connection = entry.Connection with { Secret = secret } };
        }

        /// <summary>Saved (a new id when none is given): the secret to the locker, the rest to the file. Returns the id.</summary>
        public static string Save(string id, string name, StorageConnection connection)
        {
            id ??= Guid.NewGuid().ToString("N");
            var c = connection.Normalized();
            // The locker first: a file naming a connection whose secret is missing is worse than the other way round.
            if (c.Secret.Length > 0) new PasswordVault().Add(new PasswordCredential(VaultResource, id, c.Secret));
            lock (fileLock)
            {
                var o = Read();
                if (o["connections"] is not JsonObject all) o["connections"] = all = new JsonObject();
                var json = c.ToJson();
                json["name"] = name ?? "";
                all[id] = json;
                o["v"] = 1;
                Write(o);
            }
            Changed?.Invoke();
            return id;
        }

        // The credential locker from a window: on the thread pool. Its calls can take seconds (2026-12-04, a test PC job 881: the
        // window's thread blocked 3-4 s saving a connection; on hp, Windows closed the app as hung).

        /// <summary><see cref="Get"/> off the caller's thread.</summary>
        public static System.Threading.Tasks.Task<Entry> GetAsync(string id) => System.Threading.Tasks.Task.Run(() => Get(id));

        /// <summary><see cref="Save"/> off the caller's thread (<see cref="Changed"/> is raised there: its handlers queue
        /// their work onto their windows).</summary>
        public static System.Threading.Tasks.Task<string> SaveAsync(string id, string name, StorageConnection connection) =>
            System.Threading.Tasks.Task.Run(() => Save(id, name, connection));

        /// <summary><see cref="Remove"/> off the caller's thread.</summary>
        public static System.Threading.Tasks.Task RemoveAsync(string id) => System.Threading.Tasks.Task.Run(() => Remove(id));

        /// <summary>Forgotten here (the files on the storage are not touched).</summary>
        public static void Remove(string id)
        {
            try
            {
                var vault = new PasswordVault();
                vault.Remove(vault.Retrieve(VaultResource, id));
            }
            catch (Exception ex) when (ex.HResult == VaultNotFound) { }
            lock (fileLock)
            {
                var o = Read();
                (o["connections"] as JsonObject)?.Remove(id);
                Write(o);
            }
            Changed?.Invoke();
        }
    }
}
