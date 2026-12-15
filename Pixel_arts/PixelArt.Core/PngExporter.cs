// Записывает пиксельные документы в формат PNG без внешних библиотек.
using System.IO.Compression;

namespace PixelArt.Core;

// Реализует PNG-экспорт изображения из палитры и пиксельных индексов.
public static class PngExporter
{
    // Создаёт PNG заданного масштаба, увеличивая каждый исходный пиксель.
    public static void Export(PixelDocument image, string path, int scale)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
        {
            for (var y = 0; y < image.Height; y++)
            {
                z.WriteByte(0);
                for (var x = 0; x < image.Width; x++)
                {
                    var c = image.Pixels[y * image.Width + x];
                    var rgba = c < 0 ? new byte[] { 0, 0, 0, 0 } : Parse(image.Palette[c]);
                    for (var k = 0; k < scale; k++)
                        z.Write(rgba);
                }
            }
        }
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        using var ms = new MemoryStream();
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
        {
            bw.Write(ToBig(image.Width * scale));
            bw.Write(ToBig(image.Height));
            bw.Write((byte)8);
            bw.Write((byte)6);
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((byte)0);
        }
        Chunk(fs, "IHDR", ms.ToArray());
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", []);
    }

    static byte[] Parse(string hex) =>
        new[]
        {
            Convert.ToByte(hex.Substring(1, 2), 16),
            Convert.ToByte(hex.Substring(3, 2), 16),
            Convert.ToByte(hex.Substring(5, 2), 16),
            (byte)255,
        };

    static byte[] ToBig(int n) =>
        System.Net.IPAddress.HostToNetworkOrder(n) is var v ? BitConverter.GetBytes(v) : [];

    static void Chunk(Stream s, string type, byte[] data)
    {
        var name = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(ToBig(data.Length));
        s.Write(name);
        s.Write(data);
        var bytes = name.Concat(data).ToArray();
        uint crc = 0xffffffff;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? 0xedb88320 ^ (crc >> 1) : crc >> 1;
        }
        s.Write(ToBig(unchecked((int)~crc)));
    }
}
