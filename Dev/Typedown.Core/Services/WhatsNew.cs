using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;

namespace Typedown.Core.Services
{
    /// <summary>
    /// "What's new": a document of the release's new features, shipped beside the app (Resources\WhatsNew: whats-new.md
    /// in Simplified Chinese, whats-new.en.md for every other language; an edition's own whats-new.edition.md and
    /// .edition.en.md in their place where it ships them), opened as Help > User guide opens the guide - a copy in the
    /// app's data folder - and shown in reading mode (SettingsViewModel.ReadingHeld). The first start after an update
    /// (WhatsNewVersion: the first three numbers newer than the version last seen) offers it in a card at the window's
    /// bottom right, kept in the notices list too: the document is not opened by itself, the session the start restores
    /// is left as it was. Help > What's new and Settings > About open it at any time.
    /// </summary>
    public static class WhatsNew
    {
        public const string CardId = "whatsNew";

        private static string ShippedFolder => Path.Combine(AppContext.BaseDirectory, "Resources", "WhatsNew");

        private static string CopyFolder => Path.Combine(Config.LocalAppDataFolder, "whats-new");

        /// <summary>The path is the copy of the document Prepare wrote (shown in reading mode).</summary>
        public static bool IsShippedCopy(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                var folder = Path.GetFullPath(CopyFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return Path.GetFullPath(path).StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                    && path.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>The document for an interface language copied to the app's data folder (with the pictures it shows); its path.</summary>
        public static string Prepare(string language)
        {
            var shipped = ShippedFolder;
            bool exists(string name) => File.Exists(Path.Combine(shipped, name));
            var common = GuidePages.For("whats-new", language, exists);
            var edition = GuidePages.For("whats-new.edition", language, exists);
            var source = Path.Combine(shipped, exists(edition) ? edition : common);
            var folder = CopyFolder;
            Directory.CreateDirectory(folder);
            // Named as the common one, whichever it is: the tab says whats-new.md, not .edition.
            var target = Path.Combine(folder, common);
            // Under the edition's name where the common one says Typedown, as the guide's copy is.
            UserGuide.CopyBranded(source, target);
            var text = File.ReadAllText(source);
            // The pictures it shows, by relative path (![…](whats-new/remote-folders.png)), go with it.
            foreach (Match link in Regex.Matches(text, @"!\[[^\]]*\]\(([\w./-]+\.(?:png|jpg|jpeg|gif|webp|svg))\)", RegexOptions.IgnoreCase))
            {
                var relative = link.Groups[1].Value;
                if (relative.Contains("..")) continue;
                var from = Path.Combine(shipped, relative);
                if (!File.Exists(from)) continue;
                var to = Path.Combine(folder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
            }
            return target;
        }

        /// <summary>The document opened in the window, in the interface's language.</summary>
        public static async Task OpenAsync(AppViewModel app)
        {
            if (app == null) return;
            try
            {
                var path = Prepare(UserGuide.InterfaceLanguage());
                await app.FileViewModel.OpenFile(path);
            }
            catch (Exception ex)
            {
                Log.Debug($"what's new: the document could not be opened: {ex.Message}");
            }
        }

        private static int checkedAtStart;

        /// <summary>
        /// Once a process, with its first window: the version this build is against the one last seen. A first start
        /// writes it down; the first after an update (Settings > About has it on) offers the document in a card.
        /// </summary>
        public static async Task CheckAtStartAsync(AppViewModel app)
        {
            if (app == null || System.Threading.Interlocked.Exchange(ref checkedAtStart, 1) == 1) return;
            try
            {
                var settings = app.SettingsViewModel;
                var current = UpdateCheck.CurrentVersion;
                // The test host starts with settings a case wrote (a used app's, never a first start's): it says what is
                // new only where a case asked for it (WE01), by a file in its test root - the other cases' starts
                // and restarts on a host of a newer version saw a card they did not expect.
                var armed = !Config.IsAutomationTestHost || File.Exists(Path.Combine(Config.AutomationTestRoot, "whats-new-armed.txt"));
                var usedBefore = settings.SettingsHadValuesAtStart;
                var action = armed
                    ? WhatsNewVersion.Decide(settings.WhatsNewSeen, current, usedBefore, settings.ShowWhatsNew)
                    : WhatsNewVersion.Parse(settings.WhatsNewSeen) is { } seen && seen == current ? WhatsNewAction.None : WhatsNewAction.Record;
                Log.Debug($"what's new: this build {current}, seen {(string.IsNullOrEmpty(settings.WhatsNewSeen) ? "none" : settings.WhatsNewSeen)}, used before {usedBefore}, on {settings.ShowWhatsNew}: {action}");
                if (action == WhatsNewAction.None) return;
                // Shown or not, it counts as seen: the card comes once, not at every start until it is answered.
                settings.WhatsNewSeen = WhatsNewVersion.Stored(current);
                if (action != WhatsNewAction.Show) return;
                // After the session's documents are open: a card made while the window is still filling went unseen.
                await Task.Delay(TimeSpan.FromSeconds(2));
                ShowCard(app, current);
            }
            catch (Exception ex)
            {
                Log.WriteLocal("WhatsNew", ex.ToString());
            }
        }

        private static void ShowCard(AppViewModel app, Version current)
        {
            var said = string.Format(Locale.GetString("WhatsNewCard.Updated"), Config.AppName, WhatsNewVersion.Release(current).ToString(3));
            var text = new TextBlock
            {
                Text = said,
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                MaxWidth = 280,
            };
            AutomationProperties.SetAutomationId(text, "WhatsNewCardText");
            var show = new Button { Content = Locale.GetString("WhatsNewCard.Show") };
            AutomationProperties.SetAutomationId(show, "WhatsNewCardShow");
            show.Click += async (_, _) =>
            {
                EditionHooks.CloseCard(app, CardId);
                await OpenAsync(app);
            };
            var dismiss = new Button { Content = Locale.GetString("WhatsNewCard.Dismiss") };
            AutomationProperties.SetAutomationId(dismiss, "WhatsNewCardDismiss");
            dismiss.Click += (_, _) =>
            {
                // Seen already (written when it came); said again, in case another build's start wrote over it since.
                app.SettingsViewModel.WhatsNewSeen = WhatsNewVersion.Stored(current);
                EditionHooks.CloseCard(app, CardId);
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(show);
            buttons.Children.Add(dismiss);
            var content = new StackPanel { Spacing = 10 };
            content.Children.Add(text);
            content.Children.Add(buttons);
            // In the notices list too, with its button: closed from the window, it can still be opened from there.
            EditionHooks.ShowCard(app, new EditorBar
            {
                Id = CardId,
                Content = content,
                HistoryText = said,
                HistoryActions = new[] { new NoticeAction { Text = Locale.GetString("WhatsNewCard.Show"), AutomationId = "NoticeWhatsNewShow", Run = () => _ = OpenAsync(app) } },
            });
        }
    }
}
