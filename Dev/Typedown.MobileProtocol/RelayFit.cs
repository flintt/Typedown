namespace Typedown.MobileProtocol;

/// <summary>What to do with a sealed document before it goes to the relay: send it, pack its pictures smaller, or say it
/// does not fit.</summary>
public enum FitAction { Send, Shrink, TooLarge }

/// <summary>How far a document's pictures are made smaller at a step: the longer side in pixels at most, and the JPEG
/// quality (1-100) they are written with.</summary>
public sealed record ShrinkStep(int MaxSide, int Quality);

/// <summary>
/// Fitting a document to the relay's limit per document (protocol §9, "limits", document_bytes): the decision is made
/// here, without pictures or Windows (the PC's PhoneReading does the decoding and encoding), so it can be tested anywhere.
/// The pictures are made smaller in steps, each smaller than the one before, never below the last (still readable on a
/// phone); the text, its formulas and diagrams are never touched. A relay without limits: always sent, as before.
/// </summary>
public static class RelayFit
{
    /// <summary>The steps, from the lightest: a 4000-pixel photo is about 2.5 MB as a JPEG at 85, 150 KB at the last.</summary>
    public static readonly IReadOnlyList<ShrinkStep> Steps =
    [
        new(2400, 85), new(1920, 80), new(1600, 75), new(1280, 70), new(1024, 65), new(800, 60),
    ];

    /// <summary>What is left for the sealing and the zip's own bytes beyond what was measured: a step aims a little below
    /// the limit.</summary>
    public const double Aim = 0.95;

    /// <summary>
    /// The next thing to do with a document sealed at <paramref name="sealedBytes"/>, of which <paramref name="pictureBytes"/>
    /// are pictures that can be made smaller, after <paramref name="lastStep"/> (-1: none yet; else an index of
    /// <see cref="Steps"/>). Send when it fits or there is no limit; TooLarge when nothing smaller is left to try - no
    /// picture to shrink, the last step done, or the rest alone (the text, the page, the pictures that cannot be made
    /// smaller) larger than the limit; else Shrink, at a step that skips ahead when the pictures must lose much.
    /// </summary>
    public static (FitAction Action, int Step) Next(long sealedBytes, long? documentLimit, long pictureBytes, int lastStep)
    {
        if (documentLimit is not { } limit || limit <= 0 || sealedBytes <= limit) return (FitAction.Send, lastStep);
        if (pictureBytes <= 0 || lastStep >= Steps.Count - 1) return (FitAction.TooLarge, lastStep);
        var rest = Math.Max(0, sealedBytes - pictureBytes);
        if (rest >= limit * Aim) return (FitAction.TooLarge, lastStep);
        var share = (limit * Aim - rest) / pictureBytes;
        var step = Math.Max(lastStep + 1, FirstStepFor(share));
        return (FitAction.Shrink, Math.Min(step, Steps.Count - 1));
    }

    /// <summary>The first step worth trying when the pictures must come to this share of what they are now: a step
    /// roughly halves them, so one that must lose much does not try the light ones first (each step decodes them all).</summary>
    public static int FirstStepFor(double share) =>
        share >= 0.6 ? 0 : share >= 0.35 ? 1 : share >= 0.2 ? 2 : share >= 0.1 ? 3 : 4;

    /// <summary>Whether a picture is made smaller at all: the raster formats (an SVG is text, a GIF may move).</summary>
    public static bool Shrinkable(string mime) => mime is "image/png" or "image/jpeg" or "image/webp" or "image/bmp";

    /// <summary>A picture's size at a step: the longer side brought to the step's at most, the shape kept (never larger).</summary>
    public static (int Width, int Height) Scaled(int width, int height, ShrinkStep step)
    {
        var longer = Math.Max(width, height);
        if (longer <= step.MaxSide || longer <= 0) return (width, height);
        var scale = (double)step.MaxSide / longer;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>Bytes as megabytes for the reader: whole from 10 on, one decimal below, never 0 for something there
    /// ("0.1"). <paramref name="up"/>: rounded up - a document over a limit never reads as the limit itself ("2.1 MB; up
    /// to 2 MB", not "2 MB; up to 2 MB"). The caller formats it in the reader's culture.</summary>
    public static double Megabytes(long bytes, bool up = false)
    {
        var mb = bytes / (1024.0 * 1024.0);
        if (bytes > 0 && mb < 0.1) return 0.1;
        if (!up) return mb >= 10 ? Math.Round(mb, MidpointRounding.AwayFromZero) : Math.Round(mb, 1, MidpointRounding.AwayFromZero);
        return mb >= 10 ? Math.Ceiling(mb) : Math.Ceiling(mb * 10) / 10;
    }
}
