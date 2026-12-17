using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Utilities;

namespace Typedown.Core.Controls
{
    /// <summary>The mark of a remote folder or document, drawn as <see cref="RemoteLook"/> says (the user's list, 73).</summary>
    public sealed partial class RemoteMark : UserControl
    {
        /// <summary>Before a tab's title: not drawn while the title itself starts with ☁ (<see cref="RemoteLook.TitleMark"/>).</summary>
        public bool InTitle { get; set; }

        public RemoteMark()
        {
            InitializeComponent();
            Update();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RemoteLook.Changed -= Update;
            RemoteLook.Changed += Update;
            Update();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e) => RemoteLook.Changed -= Update;

        private void Update()
        {
            var style = RemoteLook.Style;
            Root.Visibility = InTitle && RemoteLook.TitleMark ? Visibility.Collapsed : Visibility.Visible;
            Plain.Glyph = Accent.Glyph = OnBadge.Glyph = RemoteLook.Glyph;
            Plain.Visibility = style is RemoteLookStyle.Cloud or RemoteLookStyle.NetworkDrive ? Visibility.Visible : Visibility.Collapsed;
            Accent.Visibility = style == RemoteLookStyle.AccentCloud ? Visibility.Visible : Visibility.Collapsed;
            Badge.Visibility = OnBadge.Visibility = style == RemoteLookStyle.Badge ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
