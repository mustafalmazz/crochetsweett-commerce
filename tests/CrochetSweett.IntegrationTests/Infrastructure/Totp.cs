using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Authenticator uygulamasının yaptığı hesap (RFC 6238, SHA1, 30 sn, 6 hane). Sadece testler için.</summary>
internal static class Totp
{
    public static string Compute(string base32Key, DateTimeOffset now)
    {
#pragma warning disable CA5350 // RFC 6238 / authenticator uygulamaları SHA1 kullanır; test amaçlı.
        using var hmac = new HMACSHA1(Base32Decode(base32Key));
#pragma warning restore CA5350
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, now.ToUnixTimeSeconds() / 30);
        var hash = hmac.ComputeHash(counter);
        var offset = hash[^1] & 0x0F;
        var binary = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & 0x7FFFFFFF) % 1_000_000;
        return binary.ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = input.Replace(" ", string.Empty, StringComparison.Ordinal).TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            var value = alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0)
            {
                throw new FormatException($"Geçersiz base32 karakteri: {c}");
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        return [.. output];
    }
}
