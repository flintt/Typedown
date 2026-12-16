using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// The side bar's search on a remote folder (docs/remote-tree-design.md §2.1): names from the levels listed at once and
    /// by walking the rest (capped, paced, stoppable: "38 of 120 folders · Stop"); content from the downloaded copies only
    /// ("searched only the N files downloaded"), with "Search the whole remote folder's content…" to download and search the
    /// rest - estimated first, asked about when large, two at a time, stoppable; what was found stays.
    /// </summary>
    public sealed partial class SearchPane
    {
        public Visibility RemoteStopVisibility { get; set; } = Visibility.Collapsed;
        public Visibility RemoteWholeVisibility { get; set; } = Visibility.Collapsed;

        private RemoteSearch remoteSearch;
        private RemoteSession remoteSession;
        private string remoteFolder;
        private string remoteQuery;
        private int namesFound, cachedRead;

        private static string S(string key, string fallback) => Locale.GetString(key) ?? fallback;

        private async Task SearchRemoteAsync(RemoteSession session, string folder, string query, CancellationTokenSource cts)
        {
            remoteSession = session;
            remoteFolder = folder;
            remoteQuery = query;
            var search = remoteSearch = new RemoteSearch(session, RemoteLocations.Documents);
            namesFound = 0;
            RemoteStopVisibility = Visibility.Visible;
            Status = S("FolderSearch.Searching", "Searching…");
            try
            {
                var names = await search.NamesAsync(folder, query, hit =>
                {
                    if (cts.IsCancellationRequested) return;
                    namesFound++;
                    Show(hit);
                }, p =>
                {
                    if (!cts.IsCancellationRequested && !p.Done)
                        Status = string.Format(S("RemoteSearch.Walking", "Looked in {0} of {1} folders"), p.FoldersDone, p.FoldersKnown);
                }, cts.Token);
                if (cts.IsCancellationRequested) return;
                cachedRead = await Task.Run(() => search.ContentInCache(folder, query, hit => DispatcherQueue.TryEnqueueSafe(() => { if (!cts.IsCancellationRequested) Show(hit); })), cts.Token);
                Status = Summary(names, null);
                RemoteWholeVisibility = Visibility.Visible;
            }
            finally
            {
                if (searchCts == cts) RemoteStopVisibility = Visibility.Collapsed;
            }
        }

        /// <summary>What the search did, in words: the names, where the walk stopped and why, what content was searched.</summary>
        private string Summary(RemoteSearchProgress names, RemoteSearchProgress whole)
        {
            var text = string.Format(S("RemoteSearch.Names", "{0} names found in {1} folders"), namesFound, names.FoldersDone);
            if (names.AtCap) text += " · " + string.Format(S("RemoteSearch.AtCap", "only the first {0} folders or {1} items were looked in"), RemoteSearch.MaxFolders, RemoteSearch.MaxItems);
            if (names.StoppedBy != null) text += " · " + string.Format(S("RemoteSearch.Busy", "{0} asked to wait: stopped"), Name);
            text += " · " + (whole == null
                ? string.Format(S("RemoteSearch.CachedOnly", "content: only the {0} files downloaded were searched"), cachedRead)
                : string.Format(S("RemoteSearch.WholeDone", "content: {0} of {1} files downloaded, {2} found"), whole.Downloaded, whole.ToDownload, whole.Found));
            if (whole?.StoppedBy != null) text += " · " + string.Format(S("RemoteSearch.Busy", "{0} asked to wait: stopped"), Name);
            return text;
        }

        private string Name => remoteSession?.ConnectionName is { Length: > 0 } n ? n : remoteSession?.Location.Name ?? "";

        private void OnRemoteStopClick(object sender, RoutedEventArgs e)
        {
            searchCts?.Cancel();
            RemoteStopVisibility = Visibility.Collapsed;
            Status = S("RemoteTree.Dialog.Stopped", "Stopped.");
        }

        /// <summary>Search the whole remote folder's content…: estimated, asked about when large, then downloaded and searched.</summary>
        private async void OnRemoteWholeClick(object sender, RoutedEventArgs e)
        {
            var search = remoteSearch;
            if (search == null || remoteQuery == null) return;
            var estimate = search.Estimate();
            if (estimate.Files > RemoteSearch.MaxFilesUnasked || estimate.Bytes > RemoteSearch.MaxBytesUnasked)
            {
                var strict = StorageRequestBudget.IsStrictHost(RemoteLocations.AddressOf(RemotePaths.Make(remoteSession.Location.Id, "")));
                var ask = AppContentDialog.Create(S("RemoteSearch.Whole", "Search the whole remote folder's content…").TrimEnd('…'),
                    string.Format(S("RemoteSearch.Estimate", "About {0} files ({1} MB), about {2} requests to {3}."), estimate.Files, Math.Max(1, estimate.Bytes / (1024 * 1024)), estimate.Requests, Name)
                    + (strict ? " " + S("RemoteSearch.JianguoyunNote", "A free Jianguoyun account allows about 600 requests in 30 minutes.") : ""),
                    S("Cancel", "Cancel"), S("RemoteSearch.Go", "Search"));
                if (await ask.ShowAsync(XamlRoot) != ContentDialogResult.Primary) return;
            }
            var cts = searchCts = new CancellationTokenSource();
            RemoteWholeVisibility = Visibility.Collapsed;
            RemoteStopVisibility = Visibility.Visible;
            RemoteSearchProgress last = null;
            try
            {
                last = await search.WholeContentAsync(remoteFolder, remoteQuery, hit => DispatcherQueue.TryEnqueueSafe(() => { if (!cts.IsCancellationRequested) Show(hit); }),
                    p => DispatcherQueue.TryEnqueueSafe(() =>
                    {
                        // A progress queued before the end is not shown over the summary.
                        if (!cts.IsCancellationRequested && !p.Done && last == null)
                            Status = string.Format(S("RemoteSearch.Downloading", "Downloaded {0} of {1} · {2} found"), p.Downloaded, p.ToDownload, p.Found);
                    }), cts.Token);
                Status = Summary(new RemoteSearchProgress(last.FoldersDone, last.FoldersKnown, last.Items), last);
            }
            catch (OperationCanceledException)
            {
                Status = S("RemoteSearch.Stopped", "Stopped; what was found stays.");
            }
            finally { if (searchCts == cts) RemoteStopVisibility = Visibility.Collapsed; }
        }
    }
}
