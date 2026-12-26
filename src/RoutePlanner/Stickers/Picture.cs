namespace RoutePlanner.Stickers;

/// <summary>
///     A picture as the game loads it: red, green, blue, and alpha for each pixel, one byte each.
/// </summary>
public sealed record Picture(int Width, int Height, byte[] Pixels);
