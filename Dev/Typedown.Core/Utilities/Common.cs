using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Typedown.Core.Models;
using Typedown.Core.Models.RuntimeModels;
using Config = Typedown.Core.Config;
using Windows.System;

namespace Typedown.Core.Utilities
{
    public static class Common
    {
        public static T GetBreakPointValue<T>(this double width, T largeValue, T mediumValue, T smallValue)
        {
            if (width >= 1008)
                return largeValue;
            if (width >= 641)
                return mediumValue;
            return smallValue;
        }

        // Through the shell, as Explorer opens it. Not Process.Start(url) first: on .NET it never runs the shell, so it
        // always failed (and was logged) before the second try; nor with & written as ^&, cmd's escape, which the shell
        // does not take - a link with a query came out with ^ in it.
        public static void OpenUrl(string url)
        {
            if (OpenUrlOverride?.Invoke(url) == true) return;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        /// <summary>The test host's (Services/Automation/TestHostHooks): what would have opened is kept, and no browser comes up over the cases.</summary>
        public static Func<string, bool> OpenUrlOverride;

        /// <summary>The test host's: the place that would have been shown in Explorer is kept, and no Explorer comes up.</summary>
        public static Func<string, bool> OpenFileLocationOverride;

        /// <summary>
        /// A web or mail address (LocalLink.IsWebAddress) opened in the browser or the mail program; anything else - an
        /// app's protocol, a file:// address, a path - refused (an address a server handed back, the audit's M3).
        /// </summary>
        public static void OpenWebAddress(string url)
        {
            if (!LocalLink.IsWebAddress(url)) throw new ArgumentException("Not a web address: " + url);
            OpenUrl(url.Trim());
        }

        /// <summary>
        /// The file or folder chosen in an Explorer window of its folder. Only a place that is there, and with no '"' in
        /// it: the path was written into Explorer's command line between quotes, so a '"' in it (an image's address in a
        /// document) ended the path and what followed was taken as more of Explorer's arguments (the audit of 2026-12-23,
        /// L10). Now one argument of its own; nothing else shows nothing.
        /// </summary>
        public static void OpenFileLocation(string filePath)
        {
            if (!CanShowLocation(filePath))
            {
                Log.Debug($"not shown in Explorer (not there, or a '\"' in it): {LogText.Address(filePath)}");
                return;
            }
            if (OpenFileLocationOverride?.Invoke(filePath) == true) return;
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            start.ArgumentList.Add("/select,");
            // No separator at the end: in quotes, "C:\a b\" reads as an escaped quote.
            start.ArgumentList.Add(System.IO.Path.TrimEndingDirectorySeparator(filePath));
            Process.Start(start);
        }

        /// <summary>Whether <see cref="OpenFileLocation"/> shows this place: a full path to a file or a folder that is there, no '"' in it.</summary>
        public static bool CanShowLocation(string filePath) =>
            !string.IsNullOrEmpty(filePath) && !filePath.Contains('"') && System.IO.Path.IsPathFullyQualified(filePath)
            && (File.Exists(filePath) || Directory.Exists(filePath));

        /// <summary>The file opened in the program Windows has for it.</summary>
        public static void OpenFile(string filePath)
        {
            Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
        }

        public static ulong SimpleHash(string str)
        {
            ulong hashedValue = 3074457345618258791ul;
            for (int i = 0; i < str.Length; i++)
            {
                hashedValue += str[i];
                hashedValue *= 3074457345618258799ul;
            }
            return hashedValue;
        }

        public static string SimpleHash2(string str)
        {
            var hash = MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(str));
            var result = hash.ToBase36String();
            return result.Substring(0, Math.Min(6, result.Length));
        }

        public static string ToBase36String(this byte[] toConvert)
        {
            const string alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";
            var dividend = new BigInteger(toConvert);
            var builder = new StringBuilder();
            while (dividend != 0)
            {
                dividend = BigInteger.DivRem(dividend, 36, out var remainder);
                builder.Insert(0, alphabet[Math.Abs(((int)remainder))]);
            }
            return builder.ToString();
        }

        public static string DefaultMarkdwn { get => "\n"; }

        public static string GetShortcutKeyText(this ShortcutKey key)
        {
            return string.Join('+', GetShortcutKeyTextList(key));
        }

        /// <summary>The modifier keys held down now, on this thread (a KeyRoutedEventArgs carries none).</summary>
        public static VirtualKeyModifiers CurrentModifiers()
        {
            static bool Down(VirtualKey key) =>
                Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            var result = VirtualKeyModifiers.None;
            if (Down(VirtualKey.Control)) result |= VirtualKeyModifiers.Control;
            if (Down(VirtualKey.Menu)) result |= VirtualKeyModifiers.Menu;
            if (Down(VirtualKey.Shift)) result |= VirtualKeyModifiers.Shift;
            if (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows)) result |= VirtualKeyModifiers.Windows;
            return result;
        }

        /// <summary>
        /// Whether a key that reached a control is the "close panel" shortcut (Settings > Shortcuts, Esc by default): the
        /// find bar's and a dialog's close.
        /// </summary>
        public static bool IsClosePanelKey(this Microsoft.UI.Xaml.FrameworkElement element, VirtualKey key)
        {
            ShortcutKey close = null;
            try { close = element.GetService<ViewModels.SettingsViewModel>()?.ShortcutClosePanel; }
            catch (Exception) { /* no services here (a dialog outside a window's tree): Esc */ }
            close ??= new(VirtualKeyModifiers.None, VirtualKey.Escape);
            return ViewModels.SettingsViewModel.Matches(close, key, CurrentModifiers());
        }

        public static List<string> GetShortcutKeyTextList(this ShortcutKey key)
        {
            if (key == null) return new();
            var result = new List<string>();
            if (key.Modifiers.HasFlag(VirtualKeyModifiers.Control))
                result.Add(GetVirtualKeyNameText(VirtualKey.Control));
            if (key.Modifiers.HasFlag(VirtualKeyModifiers.Menu))
                result.Add(GetVirtualKeyNameText(VirtualKey.Menu));
            if (key.Modifiers.HasFlag(VirtualKeyModifiers.Shift))
                result.Add(GetVirtualKeyNameText(VirtualKey.Shift));
            if (key.Modifiers.HasFlag(VirtualKeyModifiers.Windows))
                result.Add("Win");
            result.Add(GetVirtualKeyNameText(key.Key));
            return result;
        }

        public static string GetVirtualKeyNameText(this VirtualKey key)
        {
            if (key == VirtualKey.Delete)
                return "Delete";
            // The digits of a shortcut that stands for nine (switch to a tab by its place).
            if (key == Models.ShortcutKey.AnyDigit)
                return "1–9";
            // The click of a shortcut that is one (open a link).
            if (key == Models.ShortcutKey.Click)
                return Locale.GetString("ShortcutClick");
            if (key == VirtualKey.LeftWindows || key == VirtualKey.RightWindows)
                return "Win";
            var buffer = new StringBuilder(32);
            var scanCode = PInvoke.MapVirtualKey((uint)key, PInvoke.MapVirtualKeyMapTypes.MAPVK_VK_TO_VSC);
            var lParam = scanCode << 16;
            PInvoke.GetKeyNameText(lParam, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        public static void CopyProperties<T>(this T source, T target)
        {
            foreach (var prop in typeof(T).GetProperties())
            {
                if (prop.CanRead && prop.CanWrite)
                {
                    var oldValue = prop.GetValue(target);
                    var newValue = prop.GetValue(source);
                    if (!(oldValue?.Equals(newValue) ?? oldValue == newValue))
                        prop.SetValue(target, newValue);
                }
            }
        }

        public static bool FileContentEqual(string filePath, byte[] content)
        {
            try
            {
                if (new FileInfo(filePath).Length != content.Length)
                    return false;
                return File.ReadAllBytes(filePath).SequenceEqual(content);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool FileContentEqual(string filePath1, string filePath2)
        {
            try
            {
                if (new FileInfo(filePath1).Length != new FileInfo(filePath2).Length)
                    return false;
                return File.ReadAllBytes(filePath1).SequenceEqual(File.ReadAllBytes(filePath2));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// A temporary file of ours, in our own data folder rather than the user's %TEMP%: printing wrote the
        /// page there and, under some accounts, got "access to the path is denied" for its trouble (a Store
        /// review, non-administrator account). Falls back to %TEMP% only if our folder cannot be used. Deleted after use;
        /// what a crash left is deleted at the next start (<see cref="SweepTempFiles"/>).
        /// </summary>
        public static string GetTempFileName(string extension)
        {
            try
            {
                var folder = TempFolder;
                Directory.CreateDirectory(folder);
                return Path.Combine(folder, Guid.NewGuid() + extension);
            }
            catch (Exception)
            {
                return Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
            }
        }

        private static string TempFolder => Path.Combine(Config.GetLocalFolderPath(), "temp");

        /// <summary>The temporary files a crash left with a document's or a script's content, older than a day, deleted
        /// (the audit of 2026-12-23, L13). Off the window's thread; never throws.</summary>
        public static void SweepTempFiles() => System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var removed = TempFiles.Sweep(TempFolder, Path.GetTempPath(), DateTime.UtcNow, TempFiles.MaxAge);
                if (removed > 0) Log.Debug($"temp: {removed} left-over temporary file(s) deleted");
            }
            catch (Exception ex) { Log.Debug($"temp: sweep failed: {ex.Message}"); }
        });

        public static HtmlImgTag MatchHtmlImg(string html)
        {
            if (string.IsNullOrEmpty(html))
                return null;
            var tagRegex = @"(?<=<!--StartFragment-->\s*)(<img)[^>]*(/>|>)(?=\s*<!--EndFragment-->)";
            var tagMatch = Regex.Match(html, tagRegex, RegexOptions.IgnoreCase);
            if (!tagMatch.Success)
                return null;
            var tag = tagMatch.ToString();
            var attrMatch = (string attr) => Regex.Match(tag, @"(?<=" + attr + @"=(""|'))[^""']*(?=(""|'))", RegexOptions.IgnoreCase);
            var src = attrMatch("src").ToString();
            var alt = attrMatch("alt").ToString();
            var title = attrMatch("title").ToString();
            return new(src, alt, title);
        }
    }
}
