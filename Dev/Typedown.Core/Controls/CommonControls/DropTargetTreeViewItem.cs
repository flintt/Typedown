using Microsoft.UI.Xaml;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// A row of the side bar's folder tree that does not stay lit after something is let go on it (the user's 88, local
    /// and remote folders alike).
    /// <para>
    /// A row a drag is over is marked by its list (ListViewBaseItem.OnDragOver: the list's drag-over item, drawn as the
    /// pointer over it). Only a drag leaving the row, or the list's own OnDrop, takes that mark off again
    /// (ListViewBase::OnDrop calls LeaveDragOver). The side bar's tree takes no drops itself (TreeView.AllowDrop is false:
    /// its list would refuse a drop near a row's edges), so a drop on a row never reached the list, and the row stayed
    /// drawn as dragged over until the pointer next went over it and left. The row says the drag left once the drop is
    /// handled: the list forgets it and the row is drawn as it is.
    /// </para>
    /// </summary>
    public class DropTargetTreeViewItem : Microsoft.UI.Xaml.Controls.TreeViewItem
    {
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);
            try { base.OnDragLeave(e); }
            catch (System.Exception ex) { Utilities.Log.Debug($"side bar: the row let go on not told the drag left: {ex.GetType().Name}: {ex.Message}"); }
        }
    }
}
