using System;

namespace Typedown.Core.Utilities
{
    /// <summary>The ways a remote folder or document can be marked (the user's list, 73: the cloud was hard to see).</summary>
    public enum RemoteLookStyle
    {
        /// <summary>The outline cloud in the text's colour (the root button, the menus) and ☁ before a tab's title.</summary>
        Cloud,
        /// <summary>The cloud in the accent colour, a little larger; the tab has the same icon.</summary>
        AccentCloud,
        /// <summary>A network drive (as File Explorer marks a network location), in the text's colour.</summary>
        NetworkDrive,
        /// <summary>A white cloud on a small accent-coloured badge.</summary>
        Badge,
    }

    /// <summary>How remote folders and documents are marked (root button, root menu, tabs, Settings > Cloud storage).</summary>
    public static class RemoteLook
    {
        private static RemoteLookStyle style = RemoteLookStyle.Cloud;

        /// <summary>The treatment shown; the test host switches it to compare them on the same screen.</summary>
        public static RemoteLookStyle Style
        {
            get => style;
            set
            {
                if (style == value) return;
                style = value;
                Changed?.Invoke();
            }
        }

        public static string Glyph => style == RemoteLookStyle.NetworkDrive ? "\uE8CE" : "\uE753";

        /// <summary>The tab's title starts with ☁ (the first treatment); the others draw <see cref="Controls.RemoteMark"/> instead.</summary>
        public static bool TitleMark => style == RemoteLookStyle.Cloud;

        /// <summary>The treatment changed (on the window's thread): the marks shown draw themselves again.</summary>
        public static event Action Changed;
    }
}
