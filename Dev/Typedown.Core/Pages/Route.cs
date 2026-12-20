using System;
using System.Linq;
using Typedown.Core.Pages.SettingPages;

namespace Typedown.Core.Pages
{
    public static class Route
    {
        public static Type GetRootPageType(string name) => name switch
        {
            "Main" => typeof(MainPage),
            "Settings" => typeof(SettingsPage),
            _ => null
        };

        public static Type GetSettingsPageType(string name) => name switch
        {
            "About" => typeof(AboutPage),
            "CloudStorage" => typeof(CloudStoragePage),
            "Editor" => typeof(EditorPage),
            "ExportConfig" => typeof(ExportConfigPage),
            "Export" => typeof(ExportPage),
            "General" => typeof(GeneralPage),
            "Image" => typeof(ImagePage),
            "ImageUpload" => typeof(ImageUploadPage),
            "Shortcut" => typeof(ShortcutPage),
            "UploadConfig" => typeof(UploadConfigPage),
            "View" => typeof(ViewPage),
            // An edition's own category (EditionHooks.AddSettingsCategory): one page that shows what the edition builds.
            _ => Utilities.EditionHooks.FindSettingsCategory(name) != null ? typeof(EditionSettingsPage) : null
        };

        /// <summary>
        /// The name a settings section is reached by (the reverse of <see cref="GetSettingsPageType"/>), or null; an edition's
        /// category is named by its page (<see cref="EditionSettingsPage.Category"/>), not by its type.
        /// </summary>
        public static string GetSettingsPageName(Type type) =>
            new[] { "About", "CloudStorage", "Editor", "ExportConfig", "Export", "General", "Image", "ImageUpload", "Shortcut", "UploadConfig", "View" }
                .FirstOrDefault(name => GetSettingsPageType(name) == type);
    }
}
