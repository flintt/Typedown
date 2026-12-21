using System;
using System.Collections.Generic;
using System.Linq;
using Typedown.Core.Utilities;

namespace Typedown.Core.Enums
{
    /// <summary>Settings > General > Markdown file icon: what Explorer shows .md files with (Services.FileTypeIcon).</summary>
    public enum MarkdownFileIcon
    {
        /// <summary>The Markdown document icon shipped with the app (Assets\MarkdownFile.ico), as the Store's package has it.</summary>
        [Locale("General.MarkdownFileIcon.Markdown")]
        Markdown,

        /// <summary>The app's own icon (what the installer gave .md files up to 1.4.6).</summary>
        [Locale("General.MarkdownFileIcon.App")]
        App,

        /// <summary>An .ico or .png the user picked, copied into the app's data folder (SettingsViewModel.MarkdownFileIconPath).</summary>
        [Locale("General.MarkdownFileIcon.Custom")]
        Custom,
    }

    public static partial class Enumerable
    {
        public static IReadOnlyList<MarkdownFileIcon> MarkdownFileIcons { get; } = Enum.GetValues(typeof(MarkdownFileIcon)).Cast<MarkdownFileIcon>().ToList();
    }
}
