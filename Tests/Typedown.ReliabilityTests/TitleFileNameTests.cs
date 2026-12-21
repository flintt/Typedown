using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>A document not saved yet is offered under its first level-one heading (the user's wish of 2026-12-21).</summary>
    [TestClass]
    public class TitleFileNameTests
    {
        [TestMethod]
        public void TheFirstLevelOneHeadingIsTheName()
        {
            Assert.AreEqual("会议纪要", TitleFileName.Suggest("# 会议纪要\n\n正文"));
            Assert.AreEqual("Title", TitleFileName.Suggest("Some text\n\n## Sub\n\n# Title\n\n# Second"));
            Assert.AreEqual("Closed", TitleFileName.Suggest("# Closed ##\n"));
            Assert.AreEqual("Setext title", TitleFileName.Suggest("Setext title\n===\n"));
            Assert.AreEqual("Windows", TitleFileName.Suggest("\r\n# Windows\r\nline"));
        }

        [TestMethod]
        public void NoHeadingNoName()
        {
            Assert.IsNull(TitleFileName.Suggest(""));
            Assert.IsNull(TitleFileName.Suggest(null));
            Assert.IsNull(TitleFileName.Suggest("## Only second level\n\ntext"));
            Assert.IsNull(TitleFileName.Suggest("#NoSpace is a tag"));
            Assert.IsNull(TitleFileName.Suggest("#\n\ntext"));
            Assert.IsNull(TitleFileName.Suggest("    # indented code"));
            Assert.IsNull(TitleFileName.Suggest("text\n---\n"), "a level-two setext heading");
            Assert.IsNull(TitleFileName.Suggest("- item\n===\n"), "a list item is no setext heading");
        }

        [TestMethod]
        public void FrontMatterAndCodeArePassedOver()
        {
            Assert.AreEqual("Real", TitleFileName.Suggest("---\ntitle: x\n# not this\n---\n# Real"));
            Assert.AreEqual("After", TitleFileName.Suggest("```sh\n# a comment\n```\n# After"));
            Assert.AreEqual("After", TitleFileName.Suggest("~~~~\n# a\n~~~\n# b\n~~~~\n# After"));
            Assert.IsNull(TitleFileName.Suggest("```\n# never closed"));
        }

        [TestMethod]
        public void MarkdownIsTakenOff()
        {
            Assert.AreEqual("Bold and code", TitleFileName.Suggest("# **Bold** and `code`"));
            Assert.AreEqual("A link here", TitleFileName.Suggest("# A [link](http://x/y) here"));
            Assert.AreEqual("snake_case name", TitleFileName.Suggest("# snake_case name"));
            Assert.AreEqual("Tom & Jerry", TitleFileName.Suggest("# Tom &amp; Jerry"));
            Assert.AreEqual("x red", TitleFileName.Suggest("# x <span style=\"c\">red</span>"));
        }

        [TestMethod]
        public void MadeAWindowsName()
        {
            Assert.AreEqual("Part 1 Start", TitleFileName.Suggest("# Part 1: Start"));
            Assert.AreEqual("第一章：开始", TitleFileName.Suggest("# 第一章：开始"));
            Assert.AreEqual("a b c d", TitleFileName.Suggest("# a/b\\c? *d*"));
            Assert.AreEqual("Ends", TitleFileName.Suggest("# Ends..."));
            Assert.IsNull(TitleFileName.Suggest("# ???"));
            Assert.IsNull(TitleFileName.Suggest("# CON"));
            Assert.IsNull(TitleFileName.Suggest("# nul.txt"));
            Assert.AreEqual("Console", TitleFileName.Suggest("# Console"));
            var longName = TitleFileName.Suggest("# " + new string('字', 200));
            Assert.AreEqual(TitleFileName.MaxLength, longName.Length);
            var emoji = TitleFileName.ToFileName(new string('a', TitleFileName.MaxLength - 1) + "😀");
            Assert.IsFalse(char.IsHighSurrogate(emoji[^1]), "a surrogate pair is not split");
        }
    }
}
