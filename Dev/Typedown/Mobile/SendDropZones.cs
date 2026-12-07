using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Typedown.Core.Utilities;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// The two drop areas shown over a window while files are dragged over it, and never otherwise: the main area, "Open"
    /// (what a drop does anyway), and a strip along the window's bottom edge, "Send to phone" - across the whole width,
    /// since the side bar may be at either side. The area under the pointer is lit. Nothing here takes the pointer: the
    /// window's OLE drop target (FileDropTarget) asks where the pointer is and does what the area says.
    /// </summary>
    internal sealed class SendDropZones
    {
        /// <summary>The strip's height, in the window's own units.</summary>
        public const double StripHeight = 76;

        private static readonly ConditionalWeakTable<Typedown.Windows.MainWindow, SendDropZones> made = new();

        private readonly Typedown.Windows.MainWindow window;
        private readonly Grid overlay = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        private readonly Border open = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(12, 44, 12, 8), BorderThickness = new Thickness(2) };
        private readonly Border strip = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(12, 0, 12, 10), BorderThickness = new Thickness(2), Height = StripHeight - 10 };
        private readonly TextBlock openLabel = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock stripLabel = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        private readonly FontIcon openIcon = new() { Glyph = "", FontSize = 20 };
        private readonly FontIcon stripIcon = new() { Glyph = "", FontSize = 20 };
        private bool shown;
        private bool? lit;

        public static SendDropZones For(Typedown.Windows.MainWindow window) => made.GetValue(window, w => new SendDropZones(w));

        private SendDropZones(Typedown.Windows.MainWindow window)
        {
            this.window = window;
            overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            overlay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AutomationProperties.SetAutomationId(openLabel, "SendDropOpenLabel");
            AutomationProperties.SetAutomationId(stripLabel, "SendDropStripLabel");
            open.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { openIcon, openLabel } };
            strip.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { stripIcon, stripLabel } };
            Grid.SetRow(strip, 1);
            overlay.Children.Add(open);
            overlay.Children.Add(strip);
            Canvas.SetZIndex(overlay, 1000);
            // A drag from the side bar is XAML's own (the OLE target does not have its files): the strip takes it as a XAML
            // drop target, shown from the drag's start to its end.
            strip.AllowDrop = true;
            strip.DragOver += (_, e) =>
            {
                if (sideBar == null) return;
                e.AcceptedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                try { e.DragUIOverride.Caption = stripLabel.Text; } catch (Exception ex) { Log.Debug($"drop areas: the drag's caption: {ex.Message}"); }
                e.Handled = true;
                Light(true);
            };
            strip.DragLeave += (_, _) => { if (sideBar != null) Light(false); };
            strip.Drop += (_, e) =>
            {
                var files = sideBar;
                if (files == null) return;
                e.AcceptedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                e.Handled = true;
                EndSideBar();
                Log.Debug($"drop areas: {files.Count} item(s) from the side bar dropped on the strip for the phone");
                if (window.AppViewModel is { } app) PhoneReading.OfferBatch(app, files);
            };
            EditionHooks.SideBarDragChanged += OnSideBarDrag;
            window.Closed += (_, _) => EditionHooks.SideBarDragChanged -= OnSideBarDrag;
        }

        // What a drag from this window's side bar carries, while it lasts.
        private System.Collections.Generic.IReadOnlyList<string> sideBar;

        private void OnSideBarDrag(System.Collections.Generic.IReadOnlyList<string> paths, UIElement source)
        {
            try
            {
                if (paths == null) { EndSideBar(); return; }
                if (source?.XamlRoot == null || source.XamlRoot != window.RootGrid.XamlRoot) return;
                if (window.AppViewModel is not { } app || !PhoneReading.DropOffered(app, paths)) return;
                sideBar = paths;
                Begin(false, "", PhoneReading.SendCaption);
                // Only the strip is there to be hit; the rest of the window takes the drag as always (a move in the tree).
                overlay.IsHitTestVisible = true;
            }
            catch (Exception ex) { Log.Debug($"drop areas: a drag from the side bar: {ex.Message}"); }
        }

        private void EndSideBar()
        {
            if (sideBar == null) return;
            sideBar = null;
            overlay.IsHitTestVisible = false;
            End();
        }

        /// <summary>The areas shown (the drag came over the window). <paramref name="openOffered"/>: the drag has files a
        /// drop on the main area opens; without, only the strip is drawn.</summary>
        public void Begin(bool openOffered, string openText, string sendText)
        {
            try
            {
                if (overlay.Parent == null) window.RootGrid.Children.Add(overlay);
                openLabel.Text = openText;
                stripLabel.Text = sendText;
                open.Visibility = openOffered ? Visibility.Visible : Visibility.Collapsed;
                overlay.Visibility = Visibility.Visible;
                shown = true;
                lit = null;
                Light(false);
                if (!openOffered) AutomationProperties.SetItemStatus(openLabel, "");
            }
            catch (Exception ex) { Log.Debug($"drop areas: not shown: {ex.Message}"); }
        }

        /// <summary>Where the pointer is (screen pixels, as the drop target gets them): true over the strip. The area under
        /// it is lit.</summary>
        public bool Over(int x, int y)
        {
            if (!shown) return false;
            var over = false;
            try
            {
                if (GetClientRect(window.Handle, out var client))
                {
                    var corner = new POINT { x = client.right, y = client.bottom };
                    var origin = new POINT();
                    ClientToScreen(window.Handle, ref origin);
                    ClientToScreen(window.Handle, ref corner);
                    var height = (int)Math.Round(StripHeight * window.ScalingFactor);
                    over = x >= origin.x && x < corner.x && y >= corner.y - height && y < corner.y;
                }
                Light(over);
            }
            catch (Exception ex) { Log.Debug($"drop areas: the pointer's place: {ex.Message}"); }
            return over;
        }

        /// <summary>The areas gone (the drag left, or ended).</summary>
        public void End()
        {
            shown = false;
            try { overlay.Visibility = Visibility.Collapsed; }
            catch (Exception ex) { Log.Debug($"drop areas: not hidden: {ex.Message}"); }
        }

        // The area under the pointer in the accent colour, its words white; the other one faint.
        private void Light(bool overStrip)
        {
            if (lit == overStrip) return;
            lit = overStrip;
            var accent = Application.Current.Resources.TryGetValue("SystemAccentColor", out var value) && value is global::Windows.UI.Color color
                ? color : Microsoft.UI.Colors.DodgerBlue;
            Brush Solid(byte alpha) => new SolidColorBrush(global::Windows.UI.Color.FromArgb(alpha, accent.R, accent.G, accent.B));
            var white = new SolidColorBrush(Microsoft.UI.Colors.White);
            void Paint(Border area, TextBlock label, FontIcon icon, bool on)
            {
                area.Background = Solid(on ? (byte)0xE6 : (byte)0x40);
                area.BorderBrush = Solid(on ? (byte)0xFF : (byte)0x99);
                label.Foreground = white;
                icon.Foreground = white;
                label.FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                AutomationProperties.SetItemStatus(label, on ? "lit" : "");
            }
            Paint(open, openLabel, openIcon, !overStrip);
            Paint(strip, stripLabel, stripIcon, overStrip);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int left, top, right, bottom; }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    }
}
#endif
