using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace IToriBridge.Core;

public static class QrImage
{
    public static BitmapImage Create(string text, int pixelsPerModule = 10)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule, new byte[] { 0x1A, 0x1A, 0x1A }, new byte[] { 0xFF, 0xFF, 0xFF }, true);
        var img = new BitmapImage();
        using var ms = new MemoryStream(png);
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }
}
