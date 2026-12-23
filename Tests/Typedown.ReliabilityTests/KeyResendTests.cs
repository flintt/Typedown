using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The audit of 2026-12-23, P7: a key the hook kept from the page while the window's thread was busy, then taken by
    /// nothing, is sent again as it was pressed, whatever modifiers are down by then; what is held after is what was held.
    /// </summary>
    [TestClass]
    public class KeyResendTests
    {
        private const ushort A = 0x41, Ctrl = 0x11, Alt = 0x12, Shift = 0x10;

        [TestMethod]
        public void TheModifiersLetGoMeanwhileArePressedAroundTheKey()
        {
            // Ctrl+A, Ctrl let go by the time it is sent again.
            CollectionAssert.AreEqual(new (ushort, bool)[] { (Ctrl, false), (A, false), (A, true), (Ctrl, true) }, KeyResend.Plan(1, 0, A));
        }

        [TestMethod]
        public void TheModifiersStillDownAreLeftAlone()
        {
            CollectionAssert.AreEqual(new (ushort, bool)[] { (A, false), (A, true) }, KeyResend.Plan(1, 1, A));
        }

        [TestMethod]
        public void ModifiersPressedSinceAreLetGoAroundTheKeyAndPressedAgain()
        {
            // Ctrl+A pressed; by now Ctrl let go and Shift and Alt pressed.
            CollectionAssert.AreEqual(new (ushort, bool)[]
            {
                (Ctrl, false), (Alt, true), (Shift, true),
                (A, false), (A, true),
                (Shift, false), (Alt, false), (Ctrl, true),
            }, KeyResend.Plan(1, 2 | 4, A));
        }

        [TestMethod]
        public void WhatIsHeldAfterIsWhatWasHeldBefore()
        {
            for (var wanted = 0; wanted < 16; wanted++)
                for (var down = 0; down < 16; down++)
                {
                    var held = new HashSet<ushort>();
                    foreach (var (bit, vk) in new[] { (1, Ctrl), (2, Alt), (4, Shift), (8, (ushort)0x5B) }) if ((down & bit) != 0) held.Add(vk);
                    var before = new HashSet<ushort>(held);
                    var atKey = new HashSet<ushort>();
                    foreach (var (vk, up) in KeyResend.Plan(wanted, down, A))
                    {
                        if (vk == A) { if (!up) atKey = new HashSet<ushort>(held); continue; }
                        if (up) held.Remove(vk); else held.Add(vk);
                    }
                    var expected = new HashSet<ushort>();
                    foreach (var (bit, vk) in new[] { (1, Ctrl), (2, Alt), (4, Shift), (8, (ushort)0x5B) }) if ((wanted & bit) != 0) expected.Add(vk);
                    Assert.IsTrue(atKey.SetEquals(expected), $"wanted {wanted}, down {down}: the key goes with exactly its modifiers");
                    Assert.IsTrue(held.SetEquals(before), $"wanted {wanted}, down {down}: held after as before");
                }
        }
    }
}
