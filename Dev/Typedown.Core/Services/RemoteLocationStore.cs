using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>A remote folder in the side bar's list (docs/remote-tree-design.md §1): its id, the name shown, where it is
    /// (a saved connection's id, and under it a folder or a bucket and prefix), and what the version probe found there.</summary>
    public sealed record RemoteLocationEntry(string Id, string Name, StorageLocation Location, StorageProbeResult Probe = null, DateTimeOffset? ProbedAt = null)
    {
        public JsonObject ToJson() => new()
        {
            ["id"] = Id, ["name"] = Name ?? "", ["location"] = Location.ToJson(), ["probe"] = Probe?.ToJson(),
            ["probedAt"] = ProbedAt?.ToUnixTimeMilliseconds(),
        };

        public static RemoteLocationEntry FromJson(JsonNode node)
        {
            if (node is not JsonObject o || (string)o["id"] is not { Length: > 0 } id || StorageLocation.FromJson(o["location"]) is not { } location) return null;
            DateTimeOffset? probedAt = o["probedAt"] is JsonValue v && v.TryGetValue<long>(out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
            return new RemoteLocationEntry(id, (string)o["name"] ?? "", location, StorageProbeResult.FromJson(o["probe"]), probedAt);
        }

        /// <summary>How saves there guard against another device's change; reliable until probed.</summary>
        public VersionMode Mode => Probe?.Mode ?? VersionMode.Reliable;

        /// <summary>The probe is older than 30 days (done again then, docs §4.1).</summary>
        public bool ProbeDue(DateTimeOffset now) => ProbedAt is not { } at || now - at > TimeSpan.FromDays(30);
    }

    /// <summary>
    /// The side bar's remote folders, in remote-locations.json beside the connections (docs/remote-tree-design.md §1): the
    /// connections themselves (and their secrets) stay in <see cref="StorageConnectionStore"/>; an entry only names one by
    /// its id. Removing an entry leaves the files on the server alone. One store for every window: <see cref="Changed"/> is
    /// raised on the thread that changed it, and each window hands it to its own.
    /// </summary>
    public sealed class RemoteLocationStore
    {
        private readonly string file;
        private readonly object gate = new();
        private List<RemoteLocationEntry> items;

        public RemoteLocationStore(string file) => this.file = file;

        public event Action Changed;

        private List<RemoteLocationEntry> Loaded()
        {
            if (items != null) return items;
            items = new List<RemoteLocationEntry>();
            try
            {
                if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject o && o["locations"] is JsonArray a)
                    items = a.Select(RemoteLocationEntry.FromJson).Where(e => e != null).GroupBy(e => e.Id).Select(g => g.First()).ToList();
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                // Not overwritten by the next change: kept aside.
                try { File.Copy(file, file + ".bad", true); } catch { }
            }
            return items;
        }

        private void Write()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var o = new JsonObject { ["v"] = 1, ["locations"] = new JsonArray(items.Select(e => (JsonNode)e.ToJson()).ToArray()) };
            // Through SafeFile: flushed to disk before it takes the file's place, a temp of its own (two copies of the app
            // writing at once collided on one temp name, and a power cut could leave the file empty: the audit of
            // 2026-12-23, P22).
            SafeFile.WriteAllTextAtomic(file, o.ToJsonString());
        }

        public IReadOnlyList<RemoteLocationEntry> All
        {
            get { lock (gate) return Loaded().ToList(); }
        }

        public RemoteLocationEntry Get(string id)
        {
            lock (gate) return Loaded().FirstOrDefault(e => e.Id == id);
        }

        /// <summary>The ones on a connection (Settings > Cloud storage lists them under it; removing it names them).</summary>
        public IReadOnlyList<RemoteLocationEntry> OnConnection(string connectionId)
        {
            lock (gate) return Loaded().Where(e => e.Location.ConnectionId == connectionId).ToList();
        }

        /// <summary>The same place listed already (the same connection, bucket and folder): the one there.</summary>
        public RemoteLocationEntry Find(StorageLocation location)
        {
            var folder = StorageConnection.NormalizeFolder(location.Folder);
            lock (gate)
                return Loaded().FirstOrDefault(e => e.Location.ConnectionId == location.ConnectionId
                    && string.Equals(e.Location.Bucket ?? "", location.Bucket ?? "", StringComparison.Ordinal)
                    && StorageConnection.NormalizeFolder(e.Location.Folder) == folder);
        }

        /// <summary>Added at the end (or the one of the same place, renamed); its id.</summary>
        public string Add(string name, StorageLocation location, StorageProbeResult probe = null, DateTimeOffset? probedAt = null)
        {
            string id;
            lock (gate)
            {
                var same = Find(location);
                if (same != null)
                {
                    id = same.Id;
                    items[items.IndexOf(same)] = same with { Name = name, Probe = probe ?? same.Probe, ProbedAt = probedAt ?? same.ProbedAt };
                }
                else
                {
                    id = Guid.NewGuid().ToString("N").Substring(0, 12);
                    items.Add(new RemoteLocationEntry(id, name, location with { Folder = StorageConnection.NormalizeFolder(location.Folder) }, probe, probedAt));
                }
                Write();
            }
            Changed?.Invoke();
            return id;
        }

        public bool Update(RemoteLocationEntry entry)
        {
            lock (gate)
            {
                var at = Loaded().FindIndex(e => e.Id == entry.Id);
                if (at < 0) return false;
                items[at] = entry;
                Write();
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>Taken off the list (the files on the server are not touched).</summary>
        public bool Remove(string id)
        {
            lock (gate)
            {
                if (Loaded().RemoveAll(e => e.Id == id) == 0) return false;
                Write();
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>The name the add dialog proposes: "connection · folder" (the bucket for an S3 root).</summary>
        public static string DefaultName(string connectionName, StorageLocation location)
        {
            var folder = StorageConnection.NormalizeFolder(location.Folder).TrimEnd('/');
            var last = folder.Contains('/') ? folder.Substring(folder.LastIndexOf('/') + 1) : folder;
            if (last.Length == 0) last = location.Bucket ?? "";
            return last.Length == 0 ? connectionName : connectionName + " · " + last;
        }
    }
}
