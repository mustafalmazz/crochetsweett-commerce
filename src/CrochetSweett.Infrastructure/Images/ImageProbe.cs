using System.Buffers.Binary;
using CrochetSweett.Application.Images;

namespace CrochetSweett.Infrastructure.Images;

/// <summary>
/// Yüklenen dosyanın gerçekten desteklenen bir görsel olduğunu ilk baytlarından doğrular (uzantıya/Content-Type'a güvenilmez)
/// ve mümkünse boyutlarını okur. SVG bilerek desteklenmez (script içerebilir).
/// </summary>
internal static class ImageProbe
{
    public const long MaxBytes = 15 * 1024 * 1024;

    public static ImageInfo Inspect(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("Akış konumlanabilir olmalı.", nameof(stream));
        }

        if (stream.Length == 0 || stream.Length > MaxBytes)
        {
            throw new InvalidImageException($"Görsel boş olamaz ve en fazla {MaxBytes / (1024 * 1024)} MB olabilir.");
        }

        var start = stream.Position;
        try
        {
            var header = new byte[64 * 1024];
            var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            var span = header.AsSpan(0, read);

            if (span.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && span.Length >= 24)
            {
                return new ImageInfo("png", (int)BinaryPrimitives.ReadUInt32BigEndian(span[16..]), (int)BinaryPrimitives.ReadUInt32BigEndian(span[20..]));
            }

            if (span.Length >= 3 && span[0] == 0xFF && span[1] == 0xD8 && span[2] == 0xFF)
            {
                var (w, h) = ReadJpegSize(span);
                return new ImageInfo("jpg", w, h);
            }

            if (span.Length >= 30 && span[..4].SequenceEqual("RIFF"u8) && span[8..12].SequenceEqual("WEBP"u8))
            {
                var (w, h) = ReadWebpSize(span);
                return new ImageInfo("webp", w, h);
            }

            if (span.Length >= 12 && span[4..8].SequenceEqual("ftyp"u8) && IsHeifBrand(span[8..12]))
            {
                // iPhone fotoğrafları. Boyut Cloudinary'den gelir.
                return new ImageInfo("heic", 0, 0);
            }

            throw new InvalidImageException("Desteklenen biçimler: JPG, PNG, WEBP, HEIC.");
        }
        finally
        {
            stream.Position = start;
        }
    }

    private static bool IsHeifBrand(ReadOnlySpan<byte> brand) =>
        brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8) || brand.SequenceEqual("mif1"u8) || brand.SequenceEqual("msf1"u8);

    private static (int Width, int Height) ReadJpegSize(ReadOnlySpan<byte> data)
    {
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = data[i + 1];
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..]);
            var isStartOfFrame = marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
            if (isStartOfFrame)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..]);
                return (width, height);
            }

            i += 2 + length;
        }

        return (0, 0); // boyut başlığı ilk 64 KB'ta değil; sağlayıcı boyutu verir
    }

    private static (int Width, int Height) ReadWebpSize(ReadOnlySpan<byte> data)
    {
        var chunk = data[12..16];
        if (chunk.SequenceEqual("VP8X"u8))
        {
            return (1 + (data[24] | (data[25] << 8) | (data[26] << 16)), 1 + (data[27] | (data[28] << 8) | (data[29] << 16)));
        }

        if (chunk.SequenceEqual("VP8 "u8))
        {
            return (BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF);
        }

        if (chunk.SequenceEqual("VP8L"u8))
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        return (0, 0);
    }
}

internal sealed record ImageInfo(string Extension, int Width, int Height);
