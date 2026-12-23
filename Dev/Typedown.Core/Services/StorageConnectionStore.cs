using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The user's storage connections (WebDAV, S3), one set for everything that uses them (docs/remote-storage-design.md
    /// §1 "存储连接": Send to phone's inbox now, opening and saving remote documents later), managed in Settings > Cloud
    /// storage (2026-12-04): where the service is and as whom in storage-connections.json, the password or secret key
    /// sealed for the Windows user in the secrets' file (SecretStore; Windows' credential locker until 1.4.5.8, whose
    /// calls never came back on one PC) - never in plain text, a log or the settings (§8). What uses one keeps a
    /// <see cref="StorageLocation"/> (the connection's id, a folder or a bucket and prefix) of its own. Each install keeps
    /// its own (the secrets' resource name says which, as Phone reading's does). Moved from the app to the core with the
    /// settings page (Typedown has it too).
    /// </summary>
    public static class StorageConnectionStore
    {
        private static string FilePath => Path.Combine(Config.LocalAppDataFolder, "storage-connections.json");

        // Each install keeps its own (the name the credential locker had them under, kept for the secrets' file).
        private static readonly string SecretResource = "storage-" + Typedown.Automation.Brand.Name.ToLowerInvariant()
            + (Config.IsAutomationTestHost ? "-test" : Config.IsPackaged ? "-msix" : "-exe");

        // Every storage request told in the debug log (host, method, path, status, time; no credentials): set where every
        // use of storage passes first.
        static StorageConnectionStore() => StorageClient.Trace ??= Log.Debug;

        private static readonly object fileLock = new();

        // How many saves of each connection have begun (SaveAsync).
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> saves = new();

        /// <summary>How long Save waits for the secret and the file to be written before saying it could not.</summary>
        public static TimeSpan SaveLimit { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>The test host's: keeping a secret takes this long (a slow or hung store, PR37).</summary>
        public static TimeSpan TestSecretDelay { get; set; }

        /// <param name="SecretKept">Whether its password or secret key is here: one left in the credential locker by an
        /// earlier version, which did not answer when it was to be moved over, is not (Edit asks for it again).</param>
        public sealed record Entry(string Id, string Name, StorageConnection Connection, bool SecretKept = true)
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
            // Through SafeFile: flushed to disk before it takes the file's place - moved over it unflushed, a power cut could
            // leave it empty, read as no connections, and the next save wrote only its own (the audit of 2026-12-23, P22).
            SafeFile.WriteAllTextAtomic(FilePath, o.ToJsonString());
        }

        /// <summary>Every connection, without their secrets.</summary>
        public static IReadOnlyList<Entry> All()
        {
            List<Entry> all;
            lock (fileLock)
            {
                all = (Read()["connections"] as JsonObject ?? new JsonObject())
                    .Select(p => p.Value is JsonObject c ? new Entry(p.Key, (string)c["name"] ?? "", StorageConnection.FromJson(c)) : null)
                    .Where(e => e != null).ToList();
            }
            return all.Select(e => e with { SecretKept = HasSecret(e.Id) }).ToList();
        }

        private static bool HasSecret(string id)
        {
            try { return SecretStore.Default.Has(SecretResource, id); }
            catch (Exception) { return false; }
        }

        /// <summary>A connection with its secret (empty when there is none, or it cannot be opened); null when it is not there.</summary>
        public static Entry Get(string id)
        {
            var entry = All().FirstOrDefault(e => e.Id == id);
            if (entry == null) return null;
            string secret;
            try { secret = SecretStore.Default.Get(SecretResource, id) ?? ""; }
            catch (SecretStore.UnreadableException ex)
            {
                Log.WriteLocal("CloudStorage", $"the secret of {id} cannot be opened: {ex.InnerException?.Message}");
                secret = "";
            }
            return entry with { Connection = entry.Connection with { Secret = secret }, SecretKept = secret.Length > 0 };
        }

        /// <summary>Saved (a new id when none is given): the secret to the secrets' file, the rest to the file. Returns the id.</summary>
        public static string Save(string id, string name, StorageConnection connection)
        {
            id ??= Guid.NewGuid().ToString("N");
            var c = connection.Normalized();
            if (c.Secret.Length > 0) PutSecret(id, c.Secret);
            WriteEntry(id, name, c);
            Changed?.Invoke();
            return id;
        }

        private static void PutSecret(string id, string secret)
        {
            if (TestSecretDelay > TimeSpan.Zero && Config.IsAutomationTestHost) System.Threading.Thread.Sleep(TestSecretDelay);
            SecretStore.Default.Put(SecretResource, id, secret);
        }

        private static void WriteEntry(string id, string name, StorageConnection c)
        {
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
        }

        /// <summary><see cref="Get"/> off the caller's thread; a secret still in the credential locker (an earlier
        /// version's, not moved yet) taken from there if it answers in a few seconds.</summary>
        public static async System.Threading.Tasks.Task<Entry> GetAsync(string id)
        {
            var entry = await System.Threading.Tasks.Task.Run(() => Get(id)).ConfigureAwait(false);
            if (entry == null || entry.SecretKept) return entry;
            try
            {
                var secret = await CredentialLocker.ReadAsync(SecretResource, id).ConfigureAwait(false);
                if (secret is not { Length: > 0 }) return entry;
                await System.Threading.Tasks.Task.Run(() => SecretStore.Default.Put(SecretResource, id, secret)).ConfigureAwait(false);
                Log.Debug($"cloud storage: the secret of {id} moved from the credential locker");
                return entry with { Connection = entry.Connection with { Secret = secret }, SecretKept = true };
            }
            catch (Exception ex)
            {
                Log.Debug($"cloud storage: the secret of {id} is not here and the credential locker gave none: {ex.Message}");
                return entry;
            }
        }

        /// <summary>
        /// <see cref="Save"/> off the caller's thread, given <see cref="SaveLimit"/>: the secret, then the file, each step
        /// in the debug log; out of time or failed it throws <see cref="SecretSaving.FailedException"/> and nothing is left
        /// half saved (the secret goes back to what it was). <see cref="Changed"/> is raised there: its handlers queue their
        /// work onto their windows.
        /// </summary>
        public static async System.Threading.Tasks.Task<string> SaveAsync(string id, string name, StorageConnection connection)
        {
            id ??= Guid.NewGuid().ToString("N");
            var c = connection.Normalized();
            string before = null;
            var hadBefore = false;
            if (c.Secret.Length > 0)
            {
                try { before = SecretStore.Default.Get(SecretResource, id); hadBefore = before != null; }
                catch (Exception) { }
            }
            // A save given up and finishing late puts the secret back only while no later save of the same connection
            // has begun (Save pressed again with a new password: that one stands).
            var generation = saves.AddOrUpdate(id, 1, (_, n) => n + 1);
            await SecretSaving.RunAsync(
                c.Secret.Length > 0 ? () => PutSecret(id, c.Secret) : null,
                () =>
                {
                    if (saves.TryGetValue(id, out var now) && now != generation) { Log.Debug("save: a later save of the same connection stands; nothing put back"); return; }
                    if (hadBefore) SecretStore.Default.Put(SecretResource, id, before); else SecretStore.Default.Remove(SecretResource, id);
                },
                () => WriteEntry(id, name, c),
                SaveLimit, Log.Debug).ConfigureAwait(false);
            Changed?.Invoke();
            return id;
        }

        /// <summary><see cref="Remove"/> off the caller's thread.</summary>
        public static System.Threading.Tasks.Task RemoveAsync(string id) => System.Threading.Tasks.Task.Run(() => Remove(id));

        /// <summary>Forgotten here (the files on the storage are not touched).</summary>
        public static void Remove(string id)
        {
            SecretStore.Default.Remove(SecretResource, id);
            // An earlier version's copy in the credential locker, when the locker answers.
            CredentialLocker.ForgetLater(SecretResource, id);
            lock (fileLock)
            {
                var o = Read();
                (o["connections"] as JsonObject)?.Remove(id);
                Write(o);
            }
            Changed?.Invoke();
        }

        /// <summary>
        /// The secrets earlier versions kept in the credential locker, moved to the secrets' file (in the background, once
        /// per start and when Settings > Cloud storage opens). A locker that does not answer holds nothing up: what is not
        /// moved is shown as such on the page (its password asked for again). Returns how many are still missing.
        /// </summary>
        public static async System.Threading.Tasks.Task<int> MoveFromLockerAsync()
        {
            var missing = All().Where(e => !e.SecretKept).ToList();
            var moved = 0;
            foreach (var e in missing)
            {
                try
                {
                    var secret = await CredentialLocker.ReadAsync(SecretResource, e.Id).ConfigureAwait(false);
                    if (secret is { Length: > 0 })
                    {
                        SecretStore.Default.Put(SecretResource, e.Id, secret);
                        moved++;
                    }
                }
                catch (CredentialLocker.NoAnswerException ex)
                {
                    Log.WriteLocal("CloudStorage", $"secrets from the credential locker: {moved} moved, {missing.Count - moved} not ({ex.Message})");
                    if (moved > 0) Changed?.Invoke();
                    return missing.Count - moved;
                }
                catch (Exception ex) { Log.Debug($"cloud storage: the locker's secret of {e.Id} not moved: {ex.GetType().Name}: {ex.Message}"); }
            }
            if (missing.Count > 0) Log.Debug($"cloud storage: {moved} of {missing.Count} secrets moved from the credential locker");
            if (moved > 0) Changed?.Invoke();
            return missing.Count - moved;
        }
    }
}
