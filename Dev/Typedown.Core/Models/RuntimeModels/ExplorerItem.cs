using PropertyChanged;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Storage;
using Windows.System;

namespace Typedown.Core.Models
{
    public partial class ExplorerItem : INotifyPropertyChanged, IDisposable
    {
        public enum ExplorerItemType { None, Folder, File };

        public string Name { get; internal set; }

        [OnChangedMethod(nameof(OnFullPathChanged))]
        public string FullPath { get; set; }

        public ExplorerItemType Type { get; private set; }

        public ObservableCollection<ExplorerItem> Children { get; } = new();

        [OnChangedMethod(nameof(OnComparerChanged))]
        public Comparer<ExplorerItem> Comparer { get; set; } = new DefaultComparer();

        public Func<FileAttributes, string, bool> Filter { get; set; } = DefaultFilter;

        public Exception Exception { get; private set; }

        [OnChangedMethod(nameof(OnIsExpandedChanged))]
        public bool IsExpanded { get; set; } = false;

        public bool IsSelected { get; set; } = false;

        /// <summary>One of several files chosen in the side bar (Ctrl or Shift and a click) for something done with all of
        /// them at once; apart from <see cref="IsSelected"/>, which follows the document shown.</summary>
        public bool IsMarked { get; set; } = false;

        [OnChangedMethod(nameof(OnIsWatchingChanged))]
        private bool IsWatching { get; set; } = false;

        private FileSystemWatcher fileSystemWatcher;
        private bool disposed;
        private int childrenUpdateVersion;

        private FileViewModel ViewModel { get; }

        private static readonly ConditionalWeakTable<FileViewModel, HashSet<string>> expandedFolder = new();

        // Expanding a folder marks every child for watching, so a folder with hundreds of subfolders would
        // start hundreds of directory listings at once and saturate the disk. Bound how many run together.
        private static readonly SemaphoreSlim enumerationGate = new(Math.Max(2, Environment.ProcessorCount));

        public ExplorerItem(FileViewModel viewModel)
        {
            ViewModel = viewModel;
            queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        }

        // The window's thread the item was made on, where its watcher's changes are applied: WinUI's queue, which every
        // window's thread has. The system's (Windows.System.DispatcherQueue.GetForCurrentThread), used before, is null on
        // a window's thread that never made one: that watcher's changes went nowhere, and a folder moved in never got its
        // row (FT03, E2E jobs 1219 and 1224: "not queued (a queue: False)", "watching ... with no window's thread").
        private Microsoft.UI.Dispatching.DispatcherQueue queue;

        /// <summary>True for a row that only carries a message, such as "this folder has too many items".</summary>
        public bool IsNotice => Notice != null;

        private void OnFullPathChanged()
        {
            UpdateName();
            UpdateType();
            UpdateChildren();
            var isExpanded = expandedFolder.GetOrCreateValue(ViewModel).Contains(FullPath);
            if (isExpanded) IsExpanded = true;
        }

        private void OnIsWatchingChanged()
        {
            UpdateChildren();
        }

        private void OnComparerChanged()
        {
            Reorder();
        }

        /// <summary>Set when the entry came from a folder listing, which already said what it is.</summary>
        private ExplorerItemType? knownType;

        private void UpdateType()
        {
            if (knownType is { } known)
            {
                Type = known;
                return;
            }
            if (string.IsNullOrEmpty(FullPath))
                Type = ExplorerItemType.None;
            else if (Directory.Exists(FullPath))
                Type = ExplorerItemType.Folder;
            else if (File.Exists(FullPath))
                Type = ExplorerItemType.File;
            else
                Type = ExplorerItemType.None;
        }

        /// <summary>Set on a row that stands in for content, such as a folder too large to list.</summary>
        public string Notice { get; init; }

        private void UpdateName()
        {
            Name = Notice ?? DisplayName ?? (IsRemote ? RemotePaths.NameOf(RemotePath) : Path.GetFileName(FullPath));
        }

        private void OnIsExpandedChanged()
        {
            if (IsRemote)
            {
                // A remote folder lists its own level when opened, and nothing below it (no watching, no prefetch).
                if (IsExpanded) expandedFolder.GetOrCreateValue(ViewModel).Add(FullPath);
                else
                {
                    foreach (var item in Children) item.IsExpanded = false;
                    expandedFolder.GetOrCreateValue(ViewModel).Remove(FullPath);
                }
                UpdateRemoteChildren();
                return;
            }
            if (IsExpanded)
            {
                IsWatching = true;
                foreach (var item in Children)
                    item.IsWatching = true;
                expandedFolder.GetOrCreateValue(ViewModel).Add(FullPath);
            }
            else
            {
                foreach (var item in Children)
                {
                    item.IsExpanded = false;
                    item.IsWatching = false;
                }
                expandedFolder.GetOrCreateValue(ViewModel).Remove(FullPath);
            }
        }

        private async void UpdateChildren()
        {
            if (disposed) return;
            if (Type == ExplorerItemType.File)
            {
                // A file has nothing to enumerate; saying so here keeps tens of thousands of entries out of the
                // asynchronous path below.
                ClearChildren();
                return;
            }
            if (IsRemote)
            {
                UpdateRemoteChildren();
                return;
            }
            var updateVersion = ++childrenUpdateVersion;
            var path = FullPath;
            var filter = Filter;
            StopWatchFolder();
            Exception = null;
            try
            {
                if (IsWatching && Type == ExplorerItemType.Folder)
                {
                    List<FileSystemInfo> files;
                    Exception watchError;
                    // The watcher made here (no disk touched), started with the listing on the thread pool: setting its
                    // path and starting it open the folder, which on a sync drive's folder held the window's thread for
                    // seconds (2026-12-05, 1.4.5.10 on a test PC: 3 s at a cold start, 72 entries of a synced folder).
                    var watcher = CreateWatcher();
                    await enumerationGate.WaitAsync();
                    try
                    {
                        // The request may have waited in the queue while this node was collapsed or navigated
                        // away from; skip the scan entirely rather than read a directory that is no longer shown.
                        if (disposed || updateVersion != childrenUpdateVersion)
                        {
                            DropWatcher(watcher);
                            return;
                        }
                        (files, watchError) = await Task.Run(() =>
                        {
                            WorkCount.Add("explorer.listing");
                            var listed = new DirectoryInfo(path).EnumerateFileSystemInfos()
                                .Where(info => filter(info.Attributes, info.Name)).ToList();
                            // Started after the listing, as before: a folder that is not there fails as the listing.
                            // What changes from here on waits for the rows below (pendingEvents).
                            Exception failed = null;
                            try
                            {
                                watcher.Path = path;
                                watcher.EnableRaisingEvents = true;
                            }
                            catch (Exception ex) { failed = ex; }
                            return (listed, failed);
                        });
                    }
                    catch
                    {
                        DropWatcher(watcher);
                        throw;
                    }
                    finally
                    {
                        // Release before the UI update below so the slot is not held while children are built.
                        enumerationGate.Release();
                    }
                    // A previous folder enumeration can finish after navigation,
                    // collapse or disposal. It must not repopulate this node.
                    if (disposed || updateVersion != childrenUpdateVersion)
                    {
                        // Disposed again: one disposed while it was being started on the thread pool may have started.
                        watcher.Dispose();
                        Log.Debug($"ExplorerItem.UpdateChildren: stale result for '{path}' (disposed={disposed}, v{updateVersion} != v{childrenUpdateVersion})");
                        return;
                    }
                    Log.Debug($"ExplorerItem.UpdateChildren: '{path}' -> {files.Count} entries");
                    if (files.Count > TooManyEntries)
                    {
                        // Tens of thousands of entries cost more than they are worth: every one of them is a
                        // view model the tree keeps, and on a synced folder the listing alone takes minutes,
                        // with everything else — opening a document included — waiting behind it.
                        SetChildren(new List<ExplorerItem> { CreateNotice(string.Format(Locale.GetString("FolderPane.TooManyEntries") ?? "{0} items", files.Count)) });
                        StopWatchFolder();
                        return;
                    }
                    SetChildren(files.Select(x => CreateChild(x.Name,
                        x.Attributes.HasFlag(FileAttributes.Directory) ? ExplorerItemType.Folder : ExplorerItemType.File)).ToList());
                    if (watchError != null)
                    {
                        // A watcher failure must not hide successfully read files.
                        StopWatchFolder();
                        Exception = watchError;
                    }
                    else ApplyPendingEvents(watcher);
                }
                else
                {
                    ClearChildren();
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"ExplorerItem.UpdateChildren: '{path}' failed: {ex.GetType().Name}: {ex.Message}");
                if (disposed || updateVersion != childrenUpdateVersion) return;
                IsWatching = false;
                IsExpanded = false;
                StopWatchFolder();
                ClearChildren();
                Exception = ex;
            }
        }

        private void Reorder()
        {
            SetChildren(Children.ToList());
            foreach (var item in Children)
                item.Comparer = Comparer;
        }

        private void ClearChildren()
        {
            foreach (var item in Children)
                item.Dispose();
            Children.Clear();
        }

        private void SetChildren(List<ExplorerItem> children)
        {
            // Reordering passes existing nodes back in; keep their watchers alive.
            var retained = new HashSet<ExplorerItem>(children);
            foreach (var item in Children)
                if (!retained.Contains(item)) item.Dispose();
            Children.Clear();
            // A row that only says something (more to show, could not list) comes after the entries.
            foreach (var item in children.OrderBy(x => x.IsNotice).ThenBy(x => x, Comparer))
                Children.Add(item);
        }

        private void RemoveChildren(string name)
        {
            foreach (var item in Children.Where(x => x.Name == name).ToList())
            {
                item.Dispose();
                Children.Remove(item);
            }
        }

        private void AddChild(string name)
        {
            Children.InsertByOrder(CreateChild(name), Comparer.Compare);
        }

        /// <summary>Beyond this many entries a folder is described rather than listed.</summary>
        private const int TooManyEntries = 2000;

        /// <summary>A row that only says something; it has no path, so nothing opens it.</summary>
        private ExplorerItem CreateNotice(string text)
        {
            // No path, so nothing sets the name from one: the row carries its own text.
            return new(ViewModel) { knownType = ExplorerItemType.File, Notice = text, Comparer = Comparer, Name = text };
        }

        private ExplorerItem CreateChild(string name, ExplorerItemType? type = null)
        {
            return new(ViewModel) { queue = queue, knownType = type, FullPath = Path.Combine(FullPath, name), Comparer = Comparer, IsWatching = IsExpanded };
        }

        private bool ContainsChildren(string name)
        {
            return Children.Any(x => x.Name == name);
        }

        private static async Task<FileAttributes?> GetFileAttributes(string path, int timeout = 1000)
        {
            var interval = 100;
            var count = timeout / interval;
            for (var i = 0; i < count; i++)
            {
                try
                {
                    return File.GetAttributes(path);
                }
                catch (FileNotFoundException)
                {
                    await Task.Delay(interval);
                }
                catch
                {
                    return null;
                }
            }
            return null;
        }

        // What the watcher saw before the rows of the listing it was started with were shown: applied after them, in order
        // (each checks the disk again), rather than to rows about to be replaced. Null once they are shown.
        private List<Action> pendingEvents;

        /// <summary>
        /// The folder's watcher, made on the window's thread with nothing started: its path set and its events turned on
        /// by the listing on the thread pool (UpdateChildren). It becomes the item's watcher at once; what it sees waits
        /// until the listing's rows are shown.
        /// </summary>
        private FileSystemWatcher CreateWatcher()
        {
            fileSystemWatcher?.Dispose();
            var watcher = new FileSystemWatcher { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes };
            fileSystemWatcher = watcher;
            pendingEvents = new();
            var dispatcherQueue = queue ??= Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            if (dispatcherQueue == null) Log.Debug($"folder pane: watching '{FullPath}' with no window's thread to show its changes on");
            void Apply(Action apply) => dispatcherQueue?.TryEnqueueSafe(() =>
            {
                if (disposed || fileSystemWatcher != watcher) return;
                if (pendingEvents != null) pendingEvents.Add(apply);
                else apply();
            });
            watcher.Created += async (s, e) =>
            {
                if (e?.Name == null || IsSaveTemporary(e.Name)) return;
                var attr = await GetFileAttributes(e.FullPath);
                if (attr?.HasFlag(FileAttributes.Directory) == true) Log.Debug($"folder pane: folder '{e.Name}' came into '{watcher.Path}' (shown: {fileSystemWatcher == watcher}, rows waiting: {pendingEvents != null})");
                if (!attr.HasValue) return;
                if (!attr.Value.HasFlag(FileAttributes.Directory)) { Apply(() => OnFileCreated(e, attr.Value)); return; }
                // A folder that came in, followed to its row (FT03: the watcher saw it and no row came, 2026-12-17).
                var queued = dispatcherQueue?.TryEnqueueSafe(() =>
                {
                    try
                    {
                        if (disposed || fileSystemWatcher != watcher) { Log.Debug($"folder pane: '{e.Name}' not shown: the item {(disposed ? "was disposed" : "has another watcher")}"); return; }
                        if (pendingEvents != null) { pendingEvents.Add(() => OnFileCreated(e, attr.Value)); Log.Debug($"folder pane: '{e.Name}' waits for the rows"); return; }
                        OnFileCreated(e, attr.Value);
                        Log.Debug($"folder pane: '{e.Name}' {(Children.Any(x => x.Name == e.Name) ? "shown" : "not shown")} ({Children.Count} rows, there {IsThere(e.FullPath)})");
                    }
                    catch (Exception ex) { Log.Debug($"folder pane: '{e.Name}' failed: {ex.GetType().Name}: {ex.Message}"); throw; }
                });
                if (queued != true) Log.Debug($"folder pane: '{e.Name}' not queued (a queue: {dispatcherQueue != null})");
            };
            watcher.Renamed += async (s, e) =>
            {
                if (e?.Name == null || IsSaveTemporary(e.Name)) return;
                var attr = await GetFileAttributes(e.FullPath);
                if (attr.HasValue) Apply(() => OnFileRenamed(e, attr.Value));
            };
            watcher.Changed += async (s, e) =>
            {
                if (e?.Name == null || IsSaveTemporary(e.Name)) return;
                var attr = await GetFileAttributes(e.FullPath);
                if (attr.HasValue) Apply(() => OnFileChanged(e, attr.Value));
            };
            watcher.Deleted += (s, e) =>
            {
                if (e?.Name == null) return;
                Apply(() => OnFileDeleted(e));
            };
            // Events lost (the buffer overflowed: many files at once) or the watcher stopped (a network folder gone and
            // back): the folder read again and watched anew, what changed meanwhile shown (R06).
            watcher.Error += (s, e) =>
            {
                Log.Debug($"folder pane: the watcher of a folder failed ({e.GetException()?.GetType().Name}); read again");
                dispatcherQueue?.TryEnqueueSafe(() =>
                {
                    if (disposed || fileSystemWatcher != watcher) return;
                    UpdateChildren();
                });
            };
            return watcher;
        }

        /// <summary>A watcher made for a listing that is not going to be shown.</summary>
        private void DropWatcher(FileSystemWatcher watcher)
        {
            watcher.Dispose();
            if (fileSystemWatcher == watcher) StopWatchFolder();
        }

        /// <summary>The listing's rows are shown: what its watcher saw meanwhile applied, and from now on as it comes.</summary>
        private void ApplyPendingEvents(FileSystemWatcher watcher)
        {
            if (fileSystemWatcher != watcher) return;
            var pending = pendingEvents;
            pendingEvents = null;
            foreach (var apply in pending ?? new List<Action>())
            {
                if (disposed || fileSystemWatcher != watcher) return;
                apply();
            }
        }

        /// <summary>The folder read again (after the folder pane's own delete: not left to its watcher alone).</summary>
        public void Refresh()
        {
            if (IsRemote) { if (Type == ExplorerItemType.Folder && IsExpanded) UpdateRemoteChildren(force: true); return; }
            if (Type == ExplorerItemType.Folder && IsWatching) UpdateChildren();
        }

        /// <summary>The row of <paramref name="path"/> in this folder or the folders under it that are shown; null when none is.</summary>
        public ExplorerItem Find(string path)
        {
            if (string.Equals(FullPath, path, StringComparison.OrdinalIgnoreCase)) return this;
            foreach (var child in Children.ToList())
                if (child.Find(path) is { } found) return found;
            return null;
        }

        private void StopWatchFolder()
        {
            fileSystemWatcher?.Dispose();
            fileSystemWatcher = null;
            pendingEvents = null;
        }

        // Whether the entry is there now, on the UI thread, where the row is added: its attributes were read a moment before,
        // and a file deleted meanwhile came back into the tree - deleting to the Recycle Bin changes its attributes first,
        // and that event's row was added after the deletion's had been taken out (an open document deleted from the
        // tree stayed in it: the user, 2026-11-15; FN03).
        private static bool IsThere(string path)
        {
            WorkCount.Add("explorer.uiDiskCheck");
            return File.Exists(path) || Directory.Exists(path);
        }

        // A file a save writes first and renames ("." name ".tmp", Utilities' atomic save), or the name the file saved has
        // for an instant while the system's replace puts the new content in its place (name "~RF" hex ".TMP"): no row, and
        // no wait on its attributes, gone by the time they are read (a FileNotFoundException logged every 100 ms). The
        // file renamed to that name keeps its row; it has its own name back at once.
        private static bool IsSaveTemporary(string name) => name != null && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
            (name.StartsWith('.') || name.Contains("~RF", StringComparison.Ordinal));

        private void OnFileCreated(FileSystemEventArgs e, FileAttributes attr)
        {
            if (!IsThere(e.FullPath)) { RemoveChildren(e.Name); return; }
            if (Filter(attr, e.Name) && !Children.Any(x => x.Name == e.Name))
                AddChild(e.Name);
        }

        private void OnFileRenamed(RenamedEventArgs e, FileAttributes attr)
        {
            RemoveChildren(e.OldName);
            OnFileCreated(e, attr);
        }

        [SuppressPropertyChangedWarnings]
        private void OnFileChanged(FileSystemEventArgs e, FileAttributes attr)
        {
            if (!IsThere(e.FullPath)) { RemoveChildren(e.Name); return; }
            var test = Filter(attr, e.Name);
            var contains = ContainsChildren(e.Name);
            if (test && !contains)
                AddChild(e.Name);
            else if (!test && contains)
                RemoveChildren(e.Name);
        }

        private void OnFileDeleted(FileSystemEventArgs e)
        {
            RemoveChildren(e.Name);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            childrenUpdateVersion++;
            remoteListing?.Cancel();
            StopWatchFolder();
            ClearChildren();
        }

        private static bool DefaultFilter(FileAttributes attr, string name)
        {
            if (attr.HasFlag(FileAttributes.Hidden) || attr.HasFlag(FileAttributes.System))
                return false;
            if (attr.HasFlag(FileAttributes.Directory))
                return true;
            return FileTypeHelper.IsEditableTextFile(name);
        }

        private class DefaultComparer : Comparer<ExplorerItem>
        {
            public override int Compare(ExplorerItem x, ExplorerItem y)
            {
                if (x.Type != y.Type)
                {
                    if (x.Type == ExplorerItemType.Folder)
                        return -1;
                    if (y.Type == ExplorerItemType.Folder)
                        return 1;
                }
                return x.Name.CompareTo(y.Name);
            }
        }
    }
}
