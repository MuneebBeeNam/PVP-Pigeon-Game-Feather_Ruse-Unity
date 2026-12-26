using UnityEngine;

/// <summary>
/// Feather Ruse interface colours: dark slate panels, off-white text, amber for anything that wants attention.
/// The one place for colours outside the Blender textures.
/// </summary>
public static class Palette
{
    public static readonly Color Text = Hex(0xEEF1F3);
    public static readonly Color Ink = Hex(0x12161B);
    public static readonly Color Slate = Hex(0x39434F);
    public static readonly Color Steel = Hex(0x55626F);
    public static readonly Color Amber = Hex(0xF2A33A);
    public static readonly Color Rust = Hex(0xC2492B);

    public static Color Alpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);

    static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
}
