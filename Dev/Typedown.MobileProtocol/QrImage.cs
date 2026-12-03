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
}
