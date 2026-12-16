using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Typedown.Core.Utilities;
using Typedown.Windows;

namespace Typedown.Utilities
{
    /// <summary>
    /// OLE drop target for files dragged from Explorer. In the unpackaged build the XAML Islands DragEnter
    /// arrives with an empty DataPackageView (no formats), so Explorer drops were rejected. This wraps the
    /// drop target XAML registered on the island window: CF_HDROP drops of Markdown and image files (any number;
    /// other files among them are ignored) are handled here, everything else is forwarded to XAML unchanged (in-app drags keep working).
    /// </summary>
    [ComVisible(true)]
    public sealed class FileDropTarget : IOleDropTarget
    {
        private const uint DROPEFFECT_NONE = 0;
        private const uint DROPEFFECT_COPY = 1;
        private const uint DROPEFFECT_LINK = 4;
        private const short CF_HDROP = 15;

        private readonly MainWindow window;
        private readonly IOleDropTarget inner;
        private List<string> pendingFiles;
        // While the drag can be sent to the phone (the "Send to phone" strip is shown): all it carries, its data (to
        // enter XAML's target again when the pointer comes off the strip), and whether XAML's target has it now.
        private List<string> offered;
        private System.Runtime.InteropServices.ComTypes.IDataObject dragData;
        private bool innerEntered;

        private FileDropTarget(MainWindow window, IOleDropTarget inner)
        {
            this.window = window;
            this.inner = inner;
        }

        /// <summary>Wraps the drop targets of the window and its children. Safe to call more than once.</summary>
        public static void Install(MainWindow window)
        {
            // It runs a moment after the window loads (and again two seconds later). A window closed in between has
            // torn its island down, and the pointer XAML left in OleDropTargetInterface is no longer an object:
            // GetObjectForIUnknown on it is an access violation in the runtime, which no catch stops - opening a
            // window and closing it at once took the whole process down (E2E Q02, 2026-10-01).
            if (window.IsGoingAway || !IsWindow(window.Handle))
            {
                Log.Debug("FileDropTarget: the window is closing, nothing to install");
                return;
            }
            try
            {
                OleInitialize(IntPtr.Zero);
#if !NO_SEND_TO_PHONE
                // The window's drop areas made now, so they hear of drags that start in its side bar.
                Mobile.SendDropZones.For(window);
#endif
                var handles = new List<IntPtr> { window.Handle };
                EnumChildWindows(window.Handle, (h, _) => { handles.Add(h); return true; }, IntPtr.Zero);
                const int DRAGDROP_E_ALREADYREGISTERED = unchecked((int)0x80040101);
                var registered = 0;
                foreach (var hwnd in handles)
                {
                    if (GetPropW(hwnd, "Typedown.FileDropTarget") != IntPtr.Zero) continue;
                    var className = new StringBuilder(256);
                    GetClassNameW(hwnd, className, className.Capacity);
                    var existing = GetPropW(hwnd, "OleDropTargetInterface");
                    IOleDropTarget original = null;
                    if (existing != IntPtr.Zero)
                    {
                        // Wrap XAML's own target so in-app drags keep working.
                        original = (IOleDropTarget)Marshal.GetObjectForIUnknown(existing);
                        RevokeDragDrop(hwnd);
                    }
                    var target = new FileDropTarget(window, original);
                    var hr = RegisterDragDrop(hwnd, target);
                    Log.Debug($"FileDropTarget: hwnd=0x{hwnd.ToInt64():X} class='{className}' existing={(existing != IntPtr.Zero)} register=0x{hr:X}");
                    if (hr == 0)
                    {
                        SetPropW(hwnd, "Typedown.FileDropTarget", (IntPtr)1);
                        GC.KeepAlive(target);
                        registered++;
                    }
                    else if (hr == DRAGDROP_E_ALREADYREGISTERED && original == null)
                    {
                        // A target exists but is not exposed through the well-known property; leave it alone.
                        SetPropW(hwnd, "Typedown.FileDropTarget", (IntPtr)2);
                    }
                }
                Log.Debug($"FileDropTarget: registered on {registered} window(s)");
            }
            catch (Exception ex)
            {
                Log.Debug($"FileDropTarget.Install failed: {ex}");
            }
        }

        public int DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject dataObject, uint keyState, POINTL point, ref uint effect)
        {
            innerEntered = false;
            // Any child window made since the last look (a web view's) wrapped now, before the pointer gets to it: a drag
            // looks for its target again at every move.
            _ = window.DispatcherQueue.TryEnqueue(() => Install(window));
            // A drag that started in this app's side bar is XAML's own, wherever it goes in the window: the tree (a move
            // into a folder), the editing area (the drop areas there are a XAML drop target for it). Nothing of it is
            // taken here.
            if (EditionHooks.SideBarDrag != null)
            {
                // (What it carries here, in the log: with its files as CF_HDROP this target once took it for a drag from
                // Explorer and showed its own areas beside XAML's.)
                var carried = 0;
                try { carried = GetDroppedFiles(dataObject).Count; } catch (Exception ex) { Log.Debug($"FileDropTarget: a side bar's drag, CF_HDROP not read: {ex.Message}"); }
                Log.Debug($"FileDropTarget: a side bar's drag enters a drop target of the window with {carried} file(s) as CF_HDROP: left to XAML");
                pendingFiles = null;
                offered = null;
                return EnterInner(dataObject, keyState, point, ref effect);
            }
            pendingFiles = GetSupportedFiles(dataObject);
            BeginZones(dataObject);
            if (OverStrip(point))
            {
                effect = DROPEFFECT_COPY;
                return 0;
            }
            if (pendingFiles != null)
            {
                effect = Effect(pendingFiles);
                return 0;
            }
            return EnterInner(dataObject, keyState, point, ref effect);
        }

        public int DragOver(uint keyState, POINTL point, ref uint effect)
        {
            if (offered != null)
            {
                // Over the strip the drop is ours whatever is dragged: XAML's target (a drag from the side bar) is left,
                // and entered again when the pointer comes off the strip.
                if (OverStrip(point))
                {
                    LeaveInner();
                    effect = DROPEFFECT_COPY;
                    return 0;
                }
                if (pendingFiles == null && !innerEntered && inner != null) EnterInner(dragData, keyState, point, ref effect);
            }
            if (pendingFiles != null)
            {
                effect = Effect(pendingFiles);
                return 0;
            }
            return inner != null ? inner.DragOver(keyState, point, ref effect) : SetNone(ref effect);
        }

        public int DragLeave()
        {
            LeaveZones();
            if (pendingFiles != null)
            {
                pendingFiles = null;
                return 0;
            }
            return LeaveInner();
        }

        public int Drop(System.Runtime.InteropServices.ComTypes.IDataObject dataObject, uint keyState, POINTL point, ref uint effect)
        {
            var toPhone = offered != null && OverStrip(point) ? offered : null;
            EndZones();
            if (toPhone != null)
            {
                // Dropped on "Send to phone": never sent at once - the card of what would go, to whom (PhoneReading.Batch).
                pendingFiles = null;
                LeaveInner();
                effect = DROPEFFECT_COPY;
                Log.Debug($"FileDropTarget: {toPhone.Count} item(s) dropped on the strip for the phone");
                OfferForPhone(toPhone);
                return 0;
            }
            var files = pendingFiles ?? GetSupportedFiles(dataObject);
            pendingFiles = null;
            if (files == null)
            {
                innerEntered = false;
                return inner != null ? inner.Drop(dataObject, keyState, point, ref effect) : SetNone(ref effect);
            }
            effect = Effect(files);
            Log.Debug($"FileDropTarget: drop {files.Count} file(s): {string.Join(", ", files)}");
            if (DroppedOnRemoteFolder(point, files))
            {
                // Uploaded there as copies (the side bar's remote folder under the pointer), not opened.
                effect = DROPEFFECT_COPY;
                return 0;
            }
            _ = window.DispatcherQueue.RunAsync(async () =>
            {
                // async void on the UI thread: nothing above it would catch.
                try
                {
                    var app = window.AppViewModel;
                    if (app == null) return;
                    // The pictures into the document the drop was on first; then the Markdown and plain text files open.
                    await app.EditorViewModel.InsertLocalImagesAsync(files.Where(FileTypeHelper.IsImageFile).ToList());
                    foreach (var file in files.Where(FileTypeHelper.IsEditableTextFile))
                        app.FileViewModel.OpenFileCommand.Execute(file);
                }
                catch (Exception ex)
                {
                    Log.Debug($"FileDropTarget: handling the drop failed: {ex}");
                }
            });
            return 0;
        }

        // The side bar's remote folder under the pointer takes the files (FolderPage.TryRemoteDrop); on the UI thread, as
        // OLE calls a drop target on the thread that registered it.
        private bool DroppedOnRemoteFolder(POINTL point, List<string> files)
        {
            try
            {
                if (window.RootGrid?.XamlRoot is not { } root) return false;
                var origin = new POINT();
                ClientToScreen(window.Handle, ref origin);
                var scale = root.RasterizationScale;
                var at = new global::Windows.Foundation.Point((point.x - origin.x) / scale, (point.y - origin.y) / scale);
                return Core.Controls.SidePanelControls.Pages.FolderPage.TryRemoteDrop(window.RootGrid, at, files);
            }
            catch (Exception ex)
            {
                Log.Debug($"FileDropTarget: looking for a remote folder under the drop: {ex.Message}");
                return false;
            }
        }

        private struct POINT { public int x, y; }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

        private int EnterInner(System.Runtime.InteropServices.ComTypes.IDataObject dataObject, uint keyState, POINTL point, ref uint effect)
        {
            if (inner == null) return SetNone(ref effect);
            innerEntered = true;
            return inner.DragEnter(dataObject, keyState, point, ref effect);
        }

        private int LeaveInner()
        {
            if (!innerEntered) return 0;
            innerEntered = false;
            return inner?.DragLeave() ?? 0;
        }

#if !NO_SEND_TO_PHONE
        // The drag's files (its CF_HDROP: folders and files of any kind) offered for the phone when Send to phone is on and a
        // document or a folder is among them: the two drop areas show (Mobile.SendDropZones) while the pointer is over
        // the editing area - over the side bar, the tabs or the status bar a drop does what it always did.
        private void BeginZones(System.Runtime.InteropServices.ComTypes.IDataObject dataObject)
        {
            offered = null;
            dragData = null;
            try
            {
                List<string> all = null;
                try { all = GetDroppedFiles(dataObject); }
                catch (Exception ex) { Log.Debug($"FileDropTarget: reading CF_HDROP for the drop areas failed: {ex.Message}"); }
                var app = window.AppViewModel;
                if (all is not { Count: > 0 } || app == null || !Mobile.PhoneReading.DropOffered(app, all)) return;
                offered = all;
                dragData = dataObject;
                Mobile.SendDropZones.For(window).Begin(pendingFiles?.Any(FileTypeHelper.IsEditableTextFile) == true,
                    Locale.GetString("Open"), Mobile.PhoneReading.SendCaption);
            }
            catch (Exception ex) { Log.Debug($"FileDropTarget: the drop areas: {ex.Message}"); }
        }

        private bool OverStrip(POINTL point) => offered != null && Mobile.SendDropZones.For(window).Over(point.x, point.y);

        private void EndZones()
        {
            if (offered == null) return;
            offered = null;
            dragData = null;
            Mobile.SendDropZones.For(window).End();
        }

        // Left this target - for another of the window's (each child window has its own), or for good: the areas wait a
        // moment for the next one's enter before they go.
        private void LeaveZones()
        {
            if (offered == null) return;
            offered = null;
            dragData = null;
            Mobile.SendDropZones.For(window).Leave();
        }

        private void OfferForPhone(List<string> files)
        {
            _ = window.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    if (window.AppViewModel is { } app) Mobile.PhoneReading.OfferBatch(app, files);
                }
                catch (Exception ex) { Log.Debug($"FileDropTarget: offering the drop for the phone failed: {ex}"); }
            });
        }
#else
        private void BeginZones(System.Runtime.InteropServices.ComTypes.IDataObject dataObject) { }
        private bool OverStrip(POINTL point) => false;
        private void EndZones() { }
        private void LeaveZones() { }
        private void OfferForPhone(List<string> files) { }
#endif

        private static int SetNone(ref uint effect)
        {
            effect = DROPEFFECT_NONE;
            return 0;
        }

        private static uint Effect(List<string> files) => files.Any(FileTypeHelper.IsImageFile) ? DROPEFFECT_COPY : DROPEFFECT_LINK;

        /// <summary>The dropped Markdown, plain text (.txt, .log, .ini, .json, ...) and image files, in the drop's order; null when there is none.</summary>
        private static List<string> GetSupportedFiles(System.Runtime.InteropServices.ComTypes.IDataObject dataObject)
        {
            try
            {
                var files = GetDroppedFiles(dataObject).Where(f => FileTypeHelper.IsEditableTextFile(f) || FileTypeHelper.IsImageFile(f)).ToList();
                if (files.Count > 0)
                    return files;
            }
            catch (Exception ex)
            {
                Log.Debug($"FileDropTarget: reading CF_HDROP failed: {ex.Message}");
            }
            return null;
        }

        private static List<string> GetDroppedFiles(System.Runtime.InteropServices.ComTypes.IDataObject dataObject)
        {
            var result = new List<string>();
            if (dataObject == null) return result;
            var format = new FORMATETC { cfFormat = CF_HDROP, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
            if (dataObject.QueryGetData(ref format) != 0) return result;
            dataObject.GetData(ref format, out var medium);
            try
            {
                var hDrop = medium.unionmember;
                if (hDrop == IntPtr.Zero) return result;
                var count = DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++)
                {
                    var length = DragQueryFileW(hDrop, i, null, 0);
                    var buffer = new StringBuilder((int)length + 1);
                    DragQueryFileW(hDrop, i, buffer, (uint)buffer.Capacity);
                    result.Add(buffer.ToString());
                }
            }
            finally
            {
                ReleaseStgMedium(ref medium);
            }
            return result;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr GetPropW(IntPtr hWnd, string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool SetPropW(IntPtr hWnd, string lpString, IntPtr hData);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int OleInitialize(IntPtr pvReserved);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int RegisterDragDrop(IntPtr hwnd, IOleDropTarget pDropTarget);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int RevokeDragDrop(IntPtr hwnd);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTL
    {
        public int x;
        public int y;
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOleDropTarget
    {
        [PreserveSig] int DragEnter([In, MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject pDataObj, [In] uint grfKeyState, [In] POINTL pt, [In, Out] ref uint pdwEffect);
        [PreserveSig] int DragOver([In] uint grfKeyState, [In] POINTL pt, [In, Out] ref uint pdwEffect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop([In, MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject pDataObj, [In] uint grfKeyState, [In] POINTL pt, [In, Out] ref uint pdwEffect);
    }
}
