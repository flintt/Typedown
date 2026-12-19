using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A collection a tree shows made what it is to be, in place (the side bar's remote rows, ExplorerItem.SyncChildren).
    /// </summary>
    public static class CollectionSync
    {
        /// <summary>
        /// <paramref name="items"/> made <paramref name="wanted"/> (in its order); <paramref name="gone"/> is told of each one
        /// taken out. Items are only put in and taken out, never moved: WinUI's TreeView does not follow a Move of the
        /// collection it shows - a remote b.md moved into a folder left the rows target, c.md and the screen target, b.md
        /// (E2E RT27, jobs 1244, 1245). Never empty on the way when something is wanted (the new ones are put in before
        /// the old ones go): a level emptied for a moment is closed by the tree, its two-way binding opens it again, and
        /// opening lists it - a level that failed listed itself twenty times a second (E2E job 1161), and rows came twice.
        /// </summary>
        public static void Apply<T>(ObservableCollection<T> items, IReadOnlyList<T> wanted, Action<T> gone) where T : class
        {
            var keep = new HashSet<T>(wanted, ReferenceEqualityComparer.Instance);
            // The new ones first, near where they go.
            for (var i = 0; i < wanted.Count; i++)
                if (items.IndexOf(wanted[i]) < 0) items.Insert(Math.Min(i, items.Count), wanted[i]);
            // Then the ones not wanted out.
            for (var i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (keep.Contains(item)) continue;
                items.RemoveAt(i);
                gone?.Invoke(item);
            }
            // Then each in its place: out and in again (two or more are there, so the level is never empty).
            for (var i = 0; i < wanted.Count; i++)
            {
                var at = items.IndexOf(wanted[i]);
                if (at == i) continue;
                items.RemoveAt(at);
                items.Insert(i, wanted[i]);
            }
        }
    }
}
