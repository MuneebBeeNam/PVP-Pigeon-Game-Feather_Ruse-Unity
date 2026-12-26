using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>How the in-match controls look: dark glass discs with a bright rim, and icons drawn from the game's own models.</summary>
public partial class GameUI
{
    /// <summary>In the order the project builder fills them.</summary>
    enum Icon { Hide, Peck, Flap, Fire, Reload, Zoom, Menu, Skip, Settings, Tick }

    [Tooltip("In the order of the Icon list.")]
    [SerializeField] Sprite[] icons;

    Sprite glass, glassOn, trigger, stickBase, stickKnob, plate, plateOn, triggerPlate, rim;

    void PaintStyle()
    {
        Color light = Palette.Text, warm = Color.Lerp(Palette.Amber, Color.white, 0.25f);
        glass = Disc(Palette.Slate.Alpha(0.8f), Palette.Ink.Alpha(0.72f), light.Alpha(0.75f));
        glassOn = Disc(Palette.Amber, Color.Lerp(Palette.Amber, Palette.Rust, 0.6f), Color.white);
        trigger = Disc(Color.Lerp(Palette.Rust, Palette.Amber, 0.45f).Alpha(0.95f), Color.Lerp(Palette.Rust, Palette.Ink, 0.15f).Alpha(0.92f), warm);
        stickKnob = Disc(Color.Lerp(Palette.Steel, light, 0.55f).Alpha(0.95f), Palette.Slate.Alpha(0.95f), light);
        rim = Paint(192, (x, y) => Color.white.Alpha(Inside(0.98f, R(x, y)) - Inside(0.9f, R(x, y))), Vector4.zero);
        stickBase = Paint(256, (x, y) =>
        {
            float r = R(x, y), line = Inside(0.985f, r) - Inside(0.962f, r);
            // Four small arrowheads just inside the edge.
            float along = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)), across = Mathf.Min(Mathf.Abs(x), Mathf.Abs(y));
            float arrow = Mathf.Clamp01((0.9f - along - across * 0.9f) * 90f) * Mathf.Clamp01((along - 0.79f) * 90f);
            Color under = Palette.Ink.Alpha(Inside(0.97f, r) * Mathf.Lerp(0.22f, 0.5f, r));
            return Over(under, light.Alpha(Mathf.Max(line * 0.6f, arrow * 0.8f)));
        }, Vector4.zero);
        plate = Plate(Palette.Slate.Alpha(0.78f), Palette.Ink.Alpha(0.74f), light.Alpha(0.4f));
        triggerPlate = Plate(Color.Lerp(Palette.Rust, Palette.Amber, 0.4f), Color.Lerp(Palette.Rust, Palette.Ink, 0.12f), warm.Alpha(0.9f));
        plateOn = Plate(Palette.Amber, Color.Lerp(Palette.Amber, Palette.Rust, 0.35f), Color.white.Alpha(0.9f));
    }

    static float R(float x, float y) => Mathf.Sqrt(x * x + y * y);

    /// <summary>1 inside the radius, 0 outside, with a soft edge.</summary>
    static float Inside(float edge, float r) => Mathf.Clamp01((edge - r) * 80f + 0.5f);

    static Color Over(Color under, Color top)
    {
        float a = top.a + under.a * (1f - top.a);
        if (a <= 0f) return Color.clear;
        Color c = (top * top.a + under * (under.a * (1f - top.a))) / a;
        return c.Alpha(a);
    }

    static Sprite Disc(Color top, Color bottom, Color edge) => Paint(192, (x, y) =>
    {
        float r = R(x, y);
        Color fill = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, y * 0.5f + 0.5f));
        fill = Over(fill, Color.white.Alpha(Mathf.Clamp01((y - 0.15f) * 0.22f) * Inside(0.84f, r))); // light from above
        fill.a *= Inside(0.975f, r);
        float line = Inside(0.985f, r) - Inside(0.93f, r);
        return Over(fill, edge.Alpha(edge.a * line));
    }, Vector4.zero);

    static Sprite Plate(Color top, Color bottom, Color edge) => Paint(64, (x, y) =>
    {
        const float round = 0.5f;
        var q = new Vector2(Mathf.Max(0f, Mathf.Abs(x) - 1f + round), Mathf.Max(0f, Mathf.Abs(y) - 1f + round));
        float inside = (round - q.magnitude) * 32f; // pixels from the edge
        Color fill = Color.Lerp(bottom, top, y * 0.5f + 0.5f);
        fill.a *= Mathf.Clamp01(inside);
        return Over(fill, edge.Alpha(edge.a * Mathf.Clamp01(inside) * Mathf.Clamp01(3.5f - inside)));
    }, Vector4.one * 20f);

    /// <summary>A picture from a formula. x and y run from -1 to 1, y upwards.</summary>
    static Sprite Paint(int size, Func<float, float, Color> pixel, Vector4 border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = pixel((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    /// <summary>A round touch button with an icon, and a word under it when the icon needs one.</summary>
    HoldButton Round(Transform parent, Icon icon, string caption, Sprite look, Vector2 at, float size)
    {
        Image img = Picture(parent, icon.ToString(), look, Color.white, true);
        Place(img.rectTransform, new Vector2(1f, 0f), at, new Vector2(size, size));
        bool words = caption != null;
        Image sign = Picture(img.transform, "Icon", icons[(int)icon], Palette.Text);
        Place(sign.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, words ? size * 0.09f : 0f), Vector2.one * (size * (words ? 0.5f : 0.58f)));
        if (words) Label(img.transform, caption, Mathf.Max(22f, size * 0.135f), Palette.Text, new Vector2(0, -size * 0.27f), new Vector2(size * 0.7f, size * 0.2f), TMPro.FontStyles.Bold);
        HoldButton b = img.gameObject.AddComponent<HoldButton>();
        b.Look = img;
        b.Lit = look == trigger ? null : glassOn;
        return b;
    }
}
