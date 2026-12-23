using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>What a remote file operation found at its target.</summary>
    public sealed class RemoteExistsException(string path) : Exception("there is already one of the name: " + path)
    {
        public string Path { get; } = path;
    }

    /// <summary>How a copy into a place that has one of the name goes (docs/remote-tree-design.md §3.6: asked).</summary>
    public enum RemoteCollision { Ask, Replace, KeepBoth, Skip }

    /// <summary>
    /// The side bar's file operations on remote files and folders (docs/remote-tree-design.md §3.6), plain .NET: new file
    /// (only where nothing of the name is), new folder (MKCOL / an S3 marker), rename and move (never over one that is
    /// there; an open document's working copy and identity follow), delete (the cached copy kept first by the caller),
    /// and copies between places - this PC to a location (upload), a location to this PC (download), one location to
    /// another (both). Every request through the location's session (its budget, its stops), cancellable.
    /// </summary>
    public sealed class RemoteFileOps(Func<string, RemoteSession> sessionOf, RemoteDocuments documents)
    {
        private RemoteSession Session(string locationId) => sessionOf(locationId) ?? throw new RemoteConnectionMissingException(locationId);

        /// <summary>A new empty document "name" in the folder (Untitled.md, Untitled (2).md… when the name is taken, as the
        /// local tree): its remote path.</summary>
        public async Task<string> NewFileAsync(string locationId, string folder, string name, byte[] content, CancellationToken ct)
        {
            var s = Session(locationId);
            var stem = Path.GetFileNameWithoutExtension(name);
            var ext = Path.GetExtension(name);
            for (var i = 1; i < 100; i++)
            {
                var candidate = RemotePaths.Join(folder, i == 1 ? name : $"{stem} ({i}){ext}", false);
                // A server that ignores If-None-Match is asked first (the probe found it out).
                if (s.Location.Probe?.IgnoresIfNoneMatch == true && await s.Run(RequestUse.Interactive, (c, t) => c.Stat(candidate, t), ct) != null) continue;
                var result = await s.Run(RequestUse.Interactive, (c, t) => c.PutIf(candidate, content ?? [], "text/markdown; charset=utf-8", StorageCondition.IfNoneMatch, t), ct);
                if (result.Outcome == StorageWrite.Written) { s.Edit(folder, e => e.Append(new StorageEntry(RemotePaths.NameOf(candidate), content?.Length ?? 0, null, false)).ToList()); return candidate; }
                if (result.Outcome == StorageWrite.ConditionNotSupported)
                {
                    if (await s.Run(RequestUse.Interactive, (c, t) => c.Stat(candidate, t), ct) != null) continue;
                    await s.Run(RequestUse.Interactive, (c, t) => c.PutIf(candidate, content ?? [], "text/markdown; charset=utf-8", StorageCondition.None, t), ct);
                    return candidate;
                }
            }
            throw new RemoteExistsException(RemotePaths.Join(folder, name, false));
        }

        /// <summary>A new folder "name" in the folder (New Folder (2)… when taken): its remote path (ending in "/").</summary>
        public async Task<string> NewFolderAsync(string locationId, string folder, string name, CancellationToken ct)
        {
            var s = Session(locationId);
            for (var i = 1; i < 100; i++)
            {
                var candidate = RemotePaths.Join(folder, i == 1 ? name : $"{name} ({i})", true);
                // Asked first: a server may answer 201 to MKCOL on a folder that is there (Jianguoyun, a reader's PC 2026-12-22:
                // "New Folder" made five times, nothing new), so its "made" does not say the name was free.
                if (await s.Run(RequestUse.Interactive, (c, t) => c.Stat(candidate, t), ct) != null) continue;
                if (await s.Run(RequestUse.Interactive, (c, t) => c.MakeFolder(candidate, t), ct)) return candidate;
            }
            throw new RemoteExistsException(RemotePaths.Join(folder, name, true));
        }

        /// <summary>
        /// A file or folder renamed or moved within its location, never over one that is there (<see cref="RemoteExistsException"/>
        /// then, nothing changed). Open documents under it keep going with their new identities (their working copies
        /// moved). The new remote path.
        /// </summary>
        public async Task<string> MoveAsync(string locationId, string from, string to, CancellationToken ct)
        {
            var s = Session(locationId);
            var folder = RemotePaths.IsFolder(from);
            if (folder) to = to.TrimEnd('/') + "/";
            if (from == to) return to;
            // A folder is not moved into itself.
            if (folder && to.StartsWith(from, StringComparison.Ordinal)) throw new InvalidOperationException("a folder cannot go into itself");
            var done = folder ? await s.Run(RequestUse.Interactive, (c, t) => c.RenameFolder(from, to, 200, t), ct)
                : await s.Run(RequestUse.Interactive, (c, t) => c.Rename(from, to, t), ct);
            if (!done) throw new RemoteExistsException(to);
            // The listings known follow at once (a folder shown from them has it where it is now), and the folders on both
            // sides - and every folder known under the old and the new place - are asked again when next opened: one
            // closed at the move showed its old listing, the moved folder not in it (the user's 88).
            var (fromParent, toParent) = (RemotePaths.ParentOf(from) ?? "", RemotePaths.ParentOf(to) ?? "");
            var (fromName, toName) = (RemotePaths.NameOf(from), RemotePaths.NameOf(to));
            StorageEntry moved = null;
            s.Edit(fromParent, e => { moved = e.FirstOrDefault(x => x.Name == fromName); return e.Where(x => x.Name != fromName).ToList(); });
            var entry = moved is null ? new StorageEntry(toName, 0, null, folder) : moved with { Name = toName };
            s.Edit(toParent, e => e.Where(x => x.Name != toName).Append(entry).ToList());
            s.MarkStale(fromParent);
            s.MarkStale(toParent);
            if (folder) { s.MarkStale(from, under: true); s.MarkStale(to, under: true); }
            documents.Renamed(locationId, from, to, s.Location.Location.ConnectionId);
            return to;
        }

        /// <summary>A file (or a folder and all in it) deleted on the server, for good. Its working copies are forgotten
        /// (the caller has kept the cached copy first).</summary>
        public async Task DeleteAsync(string locationId, string path, CancellationToken ct)
        {
            var s = Session(locationId);
            if (RemotePaths.IsFolder(path)) await s.Run(RequestUse.Interactive, (c, t) => c.DeleteFolder(path, t), ct);
            else await s.Run(RequestUse.Interactive, (c, t) => c.Delete(path, t), ct);
            documents.Forget(locationId, path);
        }

        /// <summary>
        /// A file of this PC copied into a remote folder (a drop from Explorer, Save as remote): uploaded only if nothing of
        /// the name is there, else as <paramref name="collision"/> says (Ask throws <see cref="RemoteExistsException"/>).
        /// Its relative pictures go with it. The remote path, or null when skipped.
        /// </summary>
        public async Task<string> UploadAsync(string localFile, string locationId, string folder, RemoteCollision collision, CancellationToken ct)
        {
            var s = Session(locationId);
            var data = await File.ReadAllBytesAsync(localFile, ct);
            var target = await Place(s, folder, Path.GetFileName(localFile), collision, ct);
            if (target == null) return null;
            await s.Run(RequestUse.Interactive, (c, t) => c.PutIf(target, data, TypeOf(target), collision == RemoteCollision.Replace ? StorageCondition.None : StorageCondition.IfNoneMatch, t), ct);
            // Its pictures beside it, only where none of the name is (one there is the folder's own).
            if (FileTypeHelper.IsEditableTextFile(localFile))
            {
                var text = await File.ReadAllTextAsync(localFile, ct);
                foreach (var picture in RemoteDocuments.RelativePictures(target, text))
                {
                    var relative = picture.Substring((RemotePaths.ParentOf(target) ?? "").Length);
                    var source = Path.Combine(Path.GetDirectoryName(localFile)!, relative.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(source)) continue;
                    var bytes = await File.ReadAllBytesAsync(source, ct);
                    await s.Run(RequestUse.Bulk, (c, t) => c.PutIf(picture, bytes, TypeOf(picture), StorageCondition.IfNoneMatch, t), ct);
                }
            }
            return target;
        }

        /// <summary>A remote file copied to a folder of this PC (a download copy: the remote document stays as it was). The
        /// local path, or null when skipped.</summary>
        public async Task<string> DownloadAsync(string locationId, string path, string localFolder, RemoteCollision collision, CancellationToken ct)
        {
            var s = Session(locationId);
            var file = await s.Run(RequestUse.Interactive, (c, t) => c.GetFile(path, 0, t), ct) ?? throw new StorageException(StorageError.NotFound, "not on the server", 404);
            var target = DownloadTarget(localFolder, path);
            if (File.Exists(target))
            {
                switch (collision)
                {
                    case RemoteCollision.Ask: throw new RemoteExistsException(target);
                    case RemoteCollision.Skip: return null;
                    case RemoteCollision.KeepBoth:
                        var stem = Path.GetFileNameWithoutExtension(target);
                        var ext = Path.GetExtension(target);
                        for (var i = 2; File.Exists(target); i++) target = Path.Combine(localFolder, $"{stem} ({i}){ext}");
                        break;
                }
            }
            Directory.CreateDirectory(localFolder);
            var temp = target + ".download";
            await File.WriteAllBytesAsync(temp, file.Data, ct);
            File.Move(temp, target, overwrite: true);
            return target;
        }

        /// <summary>
        /// Where a download copy of a remote file goes: its name in the folder chosen, never anywhere else. A server's name
        /// is not trusted (audit 2026-12-23 M5): a WebDAV name with %5C becomes "\\", and an S3 key may hold "\\" and ":" -
        /// "a\\..\\..\\x.md" or "C:\\Users\\Public\\x.txt" combined as they were left the folder. A name Windows would not take
        /// as one name gets the working copies' escaping (<see cref="RemoteDocuments.SafeName"/>); a plain one, "%" and all,
        /// stays as it is.
        /// </summary>
        public static string DownloadTarget(string localFolder, string path)
        {
            var name = RemotePaths.NameOf(path);
            var plain = name.Replace("%", "");
            if (plain.Length == 0 || RemoteDocuments.SafeName(plain) != plain) name = RemoteDocuments.SafeName(name);
            var folder = Path.GetFullPath(localFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(Path.Combine(folder, name));
            if (!target.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || target.Length == folder.Length)
                throw new StorageException(StorageError.NotFound, $"a name that is not one: {name}", 0);
            return target;
        }

        /// <summary>A remote file copied into another location's folder (never a move between places). The new remote path,
        /// or null when skipped.</summary>
        public async Task<string> CopyAsync(string fromLocation, string path, string toLocation, string folder, RemoteCollision collision, CancellationToken ct)
        {
            var source = Session(fromLocation);
            var file = await source.Run(RequestUse.Interactive, (c, t) => c.GetFile(path, 0, t), ct) ?? throw new StorageException(StorageError.NotFound, "not on the server", 404);
            var s = Session(toLocation);
            var target = await Place(s, folder, RemotePaths.NameOf(path), collision, ct);
            if (target == null) return null;
            await s.Run(RequestUse.Interactive, (c, t) => c.PutIf(target, file.Data, TypeOf(target), collision == RemoteCollision.Replace ? StorageCondition.None : StorageCondition.IfNoneMatch, t), ct);
            return target;
        }

        /// <summary>Where a copy goes: the name, or "name (2)" to keep both; null to skip; Ask throws when it is taken.</summary>
        private static async Task<string> Place(RemoteSession s, string folder, string name, RemoteCollision collision, CancellationToken ct)
        {
            var target = RemotePaths.Join(folder, name, false);
            if (await s.Run(RequestUse.Interactive, (c, t) => c.Stat(target, t), ct) == null) return target;
            switch (collision)
            {
                case RemoteCollision.Replace: return target;
                case RemoteCollision.Skip: return null;
                case RemoteCollision.KeepBoth:
                    var stem = Path.GetFileNameWithoutExtension(name);
                    var ext = Path.GetExtension(name);
                    for (var i = 2; i < 100; i++)
                    {
                        var candidate = RemotePaths.Join(folder, $"{stem} ({i}){ext}", false);
                        if (await s.Run(RequestUse.Interactive, (c, t) => c.Stat(candidate, t), ct) == null) return candidate;
                    }
                    throw new RemoteExistsException(target);
                default: throw new RemoteExistsException(target);
            }
        }

        private static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => "text/markdown; charset=utf-8",
            ".txt" => "text/plain; charset=utf-8",
            ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".svg" => "image/svg+xml", ".webp" => "image/webp",
            _ => "application/octet-stream",
        };
    }
}
