using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>The relay's limits as the PC keeps them, and the decision to send a document, pack its pictures smaller, or
/// say it does not fit (RelayFit): no pictures, no network.</summary>
[TestClass]
public class RelayFitTests
{
    const long MB = 1024 * 1024;

    [TestMethod]
    public void LimitsKeptInTheStateReadBackTheSame()
    {
        var withEnd = new RelayLimits("pro", 10 * MB, 25 * MB, 7, 100, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var state = new JsonObject { ["inbox"] = "x", ["limits"] = withEnd.ToJson() };
        Assert.AreEqual(withEnd, RelayLimits.From(JsonNode.Parse(state.ToJsonString()) as JsonObject));
        Assert.AreEqual("2027-01-01T00:00:00Z", (string?)state["limits"]!["until"]);
        var free = new RelayLimits("free", 2 * MB, 5 * MB, 3, 20, null);
        var kept = free.ToJson();
        Assert.IsFalse(kept.ContainsKey("until"), "no end: no until");
        Assert.AreEqual(free, RelayLimits.From(new JsonObject { ["limits"] = kept }));
        // A state from before (no limits): none known, today's behaviour.
        Assert.IsNull(RelayLimits.From(new JsonObject { ["inbox"] = "x" }));
    }

    [TestMethod]
    public void ADocumentThatFitsOrHasNoLimitIsSent()
    {
        Assert.AreEqual(FitAction.Send, RelayFit.Next(2 * MB, 2 * MB, MB, -1).Action, "exactly the limit fits");
        Assert.AreEqual(FitAction.Send, RelayFit.Next(50 * MB, null, 40 * MB, -1).Action, "an older relay: no limit, as before");
        Assert.AreEqual(FitAction.Send, RelayFit.Next(MB, 2 * MB, 0, -1).Action);
    }

    [TestMethod]
    public void PicturesAreMadeSmallerInStepsThatOnlyGoForward()
    {
        // Just over: the lightest step first.
        Assert.AreEqual((FitAction.Shrink, 0), RelayFit.Next(2 * MB + 100_000, 2 * MB, 2 * MB, -1));
        // Still over after a step: the next one, never the same again.
        Assert.AreEqual((FitAction.Shrink, 1), RelayFit.Next(2 * MB + 100_000, 2 * MB, 2 * MB, 0));
        // Pictures that must lose much: the light steps skipped.
        var (action, step) = RelayFit.Next(10 * MB, 2 * MB, 19 * MB / 2, -1);
        Assert.AreEqual(FitAction.Shrink, action);
        Assert.AreEqual(3, step, "pictures to come to a tenth: the fourth step first");
        Assert.AreEqual(4, RelayFit.Next(60 * MB, 2 * MB, 59 * MB, -1).Step);
        // Skipped ahead, then on from there.
        Assert.AreEqual(4, RelayFit.Next(3 * MB, 2 * MB, 2 * MB, 3).Step);
    }

    [TestMethod]
    public void WhatCannotBeMadeSmallEnoughIsTooLarge()
    {
        var last = RelayFit.Steps.Count - 1;
        Assert.AreEqual(FitAction.TooLarge, RelayFit.Next(3 * MB, 2 * MB, 2 * MB, last).Action, "the last step done");
        Assert.AreEqual(FitAction.TooLarge, RelayFit.Next(3 * MB, 2 * MB, 0, -1).Action, "no picture to shrink");
        // The text and what cannot shrink are the limit already: no step would help.
        Assert.AreEqual(FitAction.TooLarge, RelayFit.Next(4 * MB, 2 * MB, 2 * MB, -1).Action);
        Assert.AreEqual(FitAction.TooLarge, RelayFit.Next(4 * MB, 2 * MB, 100, -1).Action);
    }

    [TestMethod]
    public void StepsGetSmallerAndKeepThePicturesShape()
    {
        for (var i = 1; i < RelayFit.Steps.Count; i++)
        {
            Assert.IsTrue(RelayFit.Steps[i].MaxSide < RelayFit.Steps[i - 1].MaxSide);
            Assert.IsTrue(RelayFit.Steps[i].Quality <= RelayFit.Steps[i - 1].Quality);
        }
        Assert.IsTrue(RelayFit.Steps[^1].MaxSide >= 800, "never below what a phone shows readably");
        Assert.AreEqual((1600, 1200), RelayFit.Scaled(4000, 3000, new ShrinkStep(1600, 75)));
        Assert.AreEqual((600, 1600), RelayFit.Scaled(1200, 3200, new ShrinkStep(1600, 75)));
        Assert.AreEqual((640, 480), RelayFit.Scaled(640, 480, new ShrinkStep(1600, 75)), "a small one is never made larger");
        Assert.AreEqual((1600, 1), RelayFit.Scaled(8000, 2, new ShrinkStep(1600, 75)), "a sliver keeps a pixel");
    }

    [TestMethod]
    public void OnlyRasterPicturesAreMadeSmaller()
    {
        Assert.IsTrue(RelayFit.Shrinkable("image/png"));
        Assert.IsTrue(RelayFit.Shrinkable("image/jpeg"));
        Assert.IsFalse(RelayFit.Shrinkable("image/svg+xml"), "an SVG is text (a diagram, a formula)");
        Assert.IsFalse(RelayFit.Shrinkable("image/gif"), "a GIF may move");
        Assert.IsFalse(RelayFit.Shrinkable("application/octet-stream"));
    }

    [TestMethod]
    public void MegabytesForTheReader()
    {
        Assert.AreEqual(2.0, RelayFit.Megabytes(2 * MB));
        Assert.AreEqual(10.0, RelayFit.Megabytes(10 * MB));
        Assert.AreEqual(0.1, RelayFit.Megabytes(1000), "something there is never 0");
        Assert.AreEqual(0.0, RelayFit.Megabytes(0));
        // Over a limit by a little: said above it, not as the limit itself.
        Assert.AreEqual(2.1, RelayFit.Megabytes(2 * MB + 1000, up: true));
        Assert.AreEqual(2.0, RelayFit.Megabytes(2 * MB + 1000));
        Assert.AreEqual(13.0, RelayFit.Megabytes(12 * MB + 1, up: true));
    }
}
