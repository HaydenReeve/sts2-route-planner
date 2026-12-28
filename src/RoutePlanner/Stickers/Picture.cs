using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace RoutePlanner.Stickers;

/// <summary>
///     A picture as the game loads it: red, green, blue, and alpha for each pixel, one byte each.
/// </summary>
public sealed record Picture(int Width, int Height, byte[] Pixels)
{
    /// <summary>
    ///     Returns a 32-character lowercase SHA-256 hex prefix of the width, height, and RGBA8 pixels.
    /// </summary>
    public string Hash()
    {
        Span<byte> size = stackalloc byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(size[..4], Width);
        BinaryPrimitives.WriteInt32LittleEndian(size[4..], Height);
        using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(size);
        sha.AppendData(Pixels);
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = sha.GetHashAndReset(digest);
        return Convert.ToHexStringLower(digest[..16]);
    }
}
