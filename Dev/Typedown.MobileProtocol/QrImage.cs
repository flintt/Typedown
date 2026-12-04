using QRCoder;

namespace Typedown.MobileProtocol;

/// <summary>A pairing code drawn as a PNG (protocol §7): black on white with the standard quiet zone, error correction M.</summary>
public static class QrImage
{
    public static byte[] Png(string text, int pixelsPerModule = 8)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }

    /// <summary>The code's width in modules, its quiet zone (4 a side) included: what <see cref="Png"/> draws
    /// <c>pixelsPerModule</c> pixels each.</summary>
    public static int Modules(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return data.ModuleMatrix.Count;
    }
}
