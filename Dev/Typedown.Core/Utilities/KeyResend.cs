using System;
using System.Collections.Generic;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A key the keyboard hook kept from the page while the window's thread was busy, and that nothing then took as a
    /// shortcut: sent again (SendInput) as it was pressed, so no key is lost without a word. The modifiers it was pressed
    /// with may have changed by then (let go, or others pressed): those it had and are not down now are pressed around
    /// it and let go after; those down now that it did not have are let go around it and pressed again after. What is
    /// held at the end is what was held before the key was sent again.
    /// </summary>
    public static class KeyResend
    {
        /// <summary>Marks the input sent again (KEYBDINPUT.dwExtraInfo): the hook lets it through untouched.</summary>
        public const uint Mark = 0x54594B52; // "TYKR"

        // As Windows.System.VirtualKeyModifiers: Control 1, Menu 2, Shift 4, Windows 8.
        private static readonly (int Bit, ushort Vk)[] Modifiers = { (1, 0x11), (2, 0x12), (4, 0x10), (8, 0x5B) };

        /// <summary>The key events to send: (virtual key, key up), in order.</summary>
        /// <param name="wanted">The modifiers the key was pressed with.</param>
        /// <param name="downNow">The modifiers down as it is sent again.</param>
        public static List<(ushort Vk, bool Up)> Plan(int wanted, int downNow, ushort key)
        {
            var before = new List<(ushort, bool)>();
            var after = new List<(ushort, bool)>();
            foreach (var (bit, vk) in Modifiers)
            {
                var want = (wanted & bit) != 0;
                var down = (downNow & bit) != 0;
                if (want && !down) { before.Add((vk, false)); after.Insert(0, (vk, true)); }
                else if (!want && down) { before.Add((vk, true)); after.Insert(0, (vk, false)); }
            }
            var plan = new List<(ushort, bool)>(before) { (key, false), (key, true) };
            plan.AddRange(after);
            return plan;
        }
    }
}
