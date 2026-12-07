namespace Typedown.MobileProtocol;

/// <summary>Why a document of a batch is not sent (None: it is).</summary>
public enum BatchReason
{
    None,
    /// <summary>The file is gone (deleted or moved since it was dropped).</summary>
    Missing,
    /// <summary>The file cannot be read (in use by another program, no permission).</summary>
    Unreadable,
    /// <summary>The file's text is larger than <see cref="SendBatch.MaxSourceBytes"/>: not rendered at all.</summary>
    SourceTooLarge,
    /// <summary>The page could not be rendered (in time).</summary>
    NotRendered,
    /// <summary>Sealed, it is over the relay's limit per document, its pictures packed as small as they go.</summary>
    OverDocument,
    /// <summary>The relay's uploads for today are used up before it.</summary>
    OverPerDay,
    /// <summary>The relay's space left does not take it.</summary>
    OverSpace,
}

/// <summary>A document of a drop: its path, and the dropped folder it was found in (null: dropped itself).</summary>
public sealed record BatchFile(string Path, string? Folder = null);

/// <summary>
/// What a drop comes to: the documents (each path once, in the drop's order), how many other files were left out, how
/// many were there twice, and whether there are more documents than a batch takes (<see cref="SendBatch.MaxDocuments"/>:
/// none is taken then, <see cref="Found"/> says how many there were). Truncated: the drop had more entries than are
/// looked at (<see cref="SendBatch.MaxEntries"/>).
/// </summary>
public sealed record BatchCollected(IReadOnlyList<BatchFile> Documents, int Found, int Others, int Duplicates, bool TooMany, bool Truncated);

/// <summary>A document of a batch for the allowance: its size sealed (as it would be uploaded), why it cannot be sent
/// whatever the allowance (None: it can), and the bytes its previous version holds on the relay (freed once this one is there).</summary>
public sealed record BatchSize(long SealedBytes, BatchReason Blocked = BatchReason.None, long ReplacedBytes = 0);

/// <summary>
/// A batch of documents for the phone (files dragged onto the window, several chosen in the side bar) before anything is
/// rendered or uploaded: which of the dropped things are documents, and which of them the relay's allowance takes.
/// Without files, pictures or Windows, so it is tested anywhere; the PC's PhoneReading does the reading and the sending.
/// </summary>
public static class SendBatch
{
    /// <summary>The documents of one batch at most: more and none is taken (the reader drops them in parts).</summary>
    public const int MaxDocuments = 20;

    /// <summary>The entries of a drop looked at (dropped files, and the files directly in dropped folders): a drag of
    /// thousands of files is told apart by name only, and not past this many.</summary>
    public const int MaxEntries = 2000;

    /// <summary>A text file larger than this is not rendered (a page of it would take minutes and no phone reads it).</summary>
    public const long MaxSourceBytes = 8L * 1024 * 1024;

    /// <summary>Markdown and plain text: .md, .markdown, .txt.</summary>
    public static bool IsDocument(string path)
    {
        var dot = path.LastIndexOf('.');
        if (dot < 0 || dot < path.LastIndexOfAny(['/', '\\'])) return false;
        var ext = path[dot..];
        return ext.Equals(".md", StringComparison.OrdinalIgnoreCase) || ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The documents of a drop. A dropped folder gives the documents directly in it (<paramref name="filesIn"/>: its
    /// files' paths, no subfolders), sorted by name; a path there twice (compared without case) counts once. Only names
    /// are looked at - nothing is read - and <see cref="MaxEntries"/> entries at most.
    /// </summary>
    public static BatchCollected Collect(IEnumerable<string> dropped, Func<string, bool> isFolder, Func<string, IEnumerable<string>> filesIn)
    {
        var documents = new List<BatchFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int others = 0, duplicates = 0, entries = 0;
        var truncated = false;

        // False once the entries looked at are used up.
        bool Take(string path, string? folder)
        {
            if (++entries > MaxEntries) { truncated = true; return false; }
            if (!IsDocument(path)) others++;
            else if (!seen.Add(path)) duplicates++;
            else documents.Add(new BatchFile(path, folder));
            return true;
        }

        foreach (var path in dropped)
        {
            if (string.IsNullOrEmpty(path)) continue;
            if (isFolder(path))
            {
                IEnumerable<string> inside;
                try { inside = filesIn(path).Take(MaxEntries + 1).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { others++; continue; }
                var more = true;
                foreach (var file in inside) if (!(more = Take(file, path))) break;
                if (!more) break;
            }
            else if (!Take(path, null)) break;
        }
        var tooMany = documents.Count > MaxDocuments;
        return new BatchCollected(tooMany ? [] : documents, documents.Count, others, duplicates, tooMany, truncated);
    }

    /// <summary>
    /// Which documents of a batch the relay's allowance takes, in their order: one over the limit per document is out;
    /// then the day's uploads are counted down and the space left filled, a document's previous version giving its room
    /// back once the new one is there (the PC deletes it then). A relay that says no limits (or own storage: null) takes
    /// all that are not blocked already.
    /// </summary>
    /// <param name="uploadsToday">Uploads the relay counted today (UTC) before this batch.</param>
    /// <param name="storedBytes">Bytes the inbox holds on the relay now.</param>
    public static IReadOnlyList<BatchReason> Plan(IReadOnlyList<BatchSize> items, RelayLimits? limits, int uploadsToday, long storedBytes)
    {
        var result = new BatchReason[items.Count];
        long uploadsLeft = limits == null ? long.MaxValue : Math.Max(0, (long)limits.PerDay - Math.Max(0, uploadsToday));
        long space = limits == null ? long.MaxValue : Math.Max(0, limits.StoredBytes - Math.Max(0, storedBytes));
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Blocked != BatchReason.None) { result[i] = item.Blocked; continue; }
            if (limits == null) continue;
            if (item.SealedBytes > limits.DocumentBytes) result[i] = BatchReason.OverDocument;
            else if (uploadsLeft <= 0) result[i] = BatchReason.OverPerDay;
            else if (item.SealedBytes > space) result[i] = BatchReason.OverSpace;
            else
            {
                uploadsLeft--;
                space = Math.Min(limits.StoredBytes, space - item.SealedBytes + Math.Max(0, item.ReplacedBytes));
            }
        }
        return result;
    }

    /// <summary>
    /// Today's uploads as far as the PC can tell (the relay says its limits, not what is used): what the PC counted
    /// itself today (UTC), or the objects the relay lists that were made today when those are more (another copy of the
    /// app, a count lost with the state file).
    /// </summary>
    /// <param name="countedDay">The UTC day (yyyy-MM-dd) the PC's own count is of; null: none.</param>
    /// <param name="created">When each object the relay lists was made (protocol times; one that does not parse is skipped).</param>
    public static int UploadsToday(string? countedDay, int counted, IEnumerable<string?> created, DateTimeOffset now)
    {
        var today = now.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var own = countedDay == today ? Math.Max(0, counted) : 0;
        var listed = created.Count(c => c != null && c.StartsWith(today, StringComparison.Ordinal));
        return Math.Max(own, listed);
    }
}
