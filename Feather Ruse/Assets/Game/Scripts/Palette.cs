using UnityEngine;

/// <summary>
/// Feather Ruse look: rounded low-poly birds in chunky knitwear, in a lantern-lit market at blue dusk.
/// The one place for colours outside the Blender palette texture.
/// </summary>
public static class Palette
{
    public static readonly Color Snow = Hex(0xEAF2F8);
    public static readonly Color Night = Hex(0x1B2233);
    public static readonly Color Dusk = Hex(0x3C5078);
    public static readonly Color DuskGround = Hex(0x4A3F4E);
    public static readonly Color Lantern = Hex(0xFFD9A0);
    public static readonly Color Gold = Hex(0xF4C04E);
    public static readonly Color Berry = Hex(0xC8393B);
    public static readonly Color Pine = Hex(0x2F7D5B);
    public static readonly Color Teal = Hex(0x2A8C9A);
    public static readonly Color Plum = Hex(0x5B3A63);

    /// <summary>Scarf colours. Agents and flock birds draw from the same list, so colour is never a tell.</summary>
    public static readonly Color[] Scarves = { Berry, Pine, Gold, Teal, Plum };

    public static Color Alpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);

    static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
}
