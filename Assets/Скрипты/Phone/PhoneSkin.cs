using System;
using UnityEngine;

internal sealed class PhoneSkin : IDisposable
{
    internal enum Icon { Call, Chat, Shop, Back, Reject, Bottle, Upgrade, Orders, Send }

    internal static readonly Color Ink = new Color32(242, 247, 248, 255);
    internal static readonly Color Muted = new Color32(161, 181, 190, 255);
    internal static readonly Color Surface = new Color32(13, 22, 30, 255);
    internal static readonly Color Card = new Color32(25, 39, 50, 255);
    internal static readonly Color Teal = new Color32(25, 115, 93, 255);
    internal static readonly Color Green = new Color32(37, 132, 95, 255);
    internal static readonly Color Copper = new Color32(151, 81, 46, 255);
    internal static readonly Color Red = new Color32(172, 49, 62, 255);

    private readonly Sprite[] _icons = new Sprite[9];
    internal readonly Sprite Rounded;
    internal readonly Sprite Circle;
    internal readonly Sprite Wallpaper;
    internal readonly Sprite ScreenShape;
    internal readonly Sprite RingSignal;

    internal PhoneSkin()
    {
        Rounded = MakeSprite("Phone rounded surface", 64, 64,
            (x, y) => WhiteAlpha(Box(x, y, 0, 0, 31f, 31f, 14f)), new Vector4(16, 16, 16, 16));
        Circle = MakeSprite("Phone circular surface", 64, 64,
            (x, y) => WhiteAlpha(Mathf.Sqrt(x * x + y * y) - 30.5f));
        Wallpaper = MakeSprite("Phone wallpaper", 128, 256, WallpaperPixel);
        ScreenShape = MakeSprite("Phone screen shape", 64, 64,
            (x, y) => WhiteAlpha(Box(x, y, 0, 0, 31.5f, 31.5f, 24f)), Vector4.one * 26f, readable: true);
        RingSignal = MakeSprite("Phone ring signal", 48, 32, (x, y) =>
        {
            var point = new Vector2(Mathf.Abs(x), y + 13f);
            return WhiteAlpha(Mathf.Min(Arc(point, 13f), Arc(point, 22f)));
        });
    }

    internal Sprite GetIcon(Icon icon)
    {
        int index = (int)icon;
        if (!_icons[index])
            _icons[index] = MakeSprite(icon.ToString(), 64, 64,
                (x, y) => WhiteAlpha(IconDistance(icon, x, y)));
        return _icons[index];
    }

    private static Color WallpaperPixel(float x, float y)
    {
        Color color = Color.Lerp(new Color32(8, 15, 23, 255), new Color32(21, 44, 54, 255),
            Mathf.SmoothStep(0, 1, (y + 128) / 256));
        float dx = (x - 37f) / 98f;
        float dy = (y + 53f) / 112f;
        float glow = Mathf.Clamp01(1 - dx * dx - dy * dy);
        color = Color.Lerp(color, new Color32(22, 91, 82, 255), glow * glow * 0.62f);
        float curve = Mathf.Sqrt(Mathf.Pow((x + 101) * 0.84f, 2) + Mathf.Pow(y + 155, 2));
        float ring = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(curve - 145f) / 3.5f);
        return Color.Lerp(color, new Color32(143, 111, 77, 255), ring * 0.23f);
    }

    private static float IconDistance(Icon icon, float x, float y)
    {
        switch (icon)
        {
            case Icon.Call:
            case Icon.Reject:
                if (icon == Icon.Reject)
                {
                    float along = (x + y) * 0.707107f;
                    y = (y - x) * 0.707107f;
                    x = along;
                }
                return Mathf.Min(Mathf.Min(Stroke(x, y, -16, 13, -11, 0, 3.4f),
                        Stroke(x, y, -11, 0, 0, -11, 3.4f)),
                    Mathf.Min(Stroke(x, y, 0, -11, 14, -16, 3.4f),
                        Mathf.Min(Box(x, y, -13, 12, 6, 8, 3), Box(x, y, 13, -13, 8, 6, 3))));
            case Icon.Chat:
                return Mathf.Min(Box(x, y, 0, 3, 21, 16, 7), Stroke(x, y, -12, -9, -15, -18, 3.5f));
            case Icon.Shop:
                return Mathf.Min(Box(x, y, 0, -5, 18, 14, 4), Mathf.Max(
                    Mathf.Abs(Mathf.Sqrt(x * x + (y - 10) * (y - 10)) - 9) - 2.4f, 9 - y));
            case Icon.Back:
                return Mathf.Min(Stroke(x, y, 7, 15, -8, 0, 2.7f), Stroke(x, y, -8, 0, 7, -15, 2.7f));
            case Icon.Send:
                return Mathf.Min(Stroke(x, y, 0, -16, 0, 15, 2.7f),
                    Mathf.Min(Stroke(x, y, -13, 3, 0, 16, 2.7f), Stroke(x, y, 0, 16, 13, 3, 2.7f)));
            case Icon.Bottle:
                return Mathf.Min(Box(x, y, 0, -7, 11, 15, 4), Box(x, y, 0, 11, 5, 11, 2));
            case Icon.Upgrade:
                float pot = Box(x, y, 0, -12, 12, 8, 3);
                float left = Stroke(x, y, -11, 15, -3, 5, 4);
                float right = Stroke(x, y, 13, 16, 3, 6, 4);
                return Mathf.Min(Mathf.Min(left, right), Mathf.Min(pot, Stroke(x, y, 0, -5, 0, 12, 2)));
            default:
                float border = Mathf.Abs(Box(x, y, 0, 0, 15, 19, 3)) - 2;
                float lines = Mathf.Min(Box(x, y, 0, 6, 8, 1.5f, 1), Box(x, y, 0, -4, 8, 1.5f, 1));
                return Mathf.Min(border, lines);
        }
    }

    private static float Box(float x, float y, float centerX, float centerY, float width, float height, float radius)
    {
        float a = Mathf.Abs(x - centerX) - width + radius;
        float b = Mathf.Abs(y - centerY) - height + radius;
        return new Vector2(Mathf.Max(a, 0), Mathf.Max(b, 0)).magnitude + Mathf.Min(Mathf.Max(a, b), 0) - radius;
    }

    private static float Stroke(float x, float y, float x1, float y1, float x2, float y2, float radius)
    {
        Vector2 start = new Vector2(x - x1, y - y1);
        Vector2 edge = new Vector2(x2 - x1, y2 - y1);
        return (start - edge * Mathf.Clamp01(Vector2.Dot(start, edge) / edge.sqrMagnitude)).magnitude - radius;
    }

    private static float Arc(Vector2 point, float radius)
    {
        var endDirection = new Vector2(0.707107f, 0.707107f);
        float distance = point.x > point.y ? (point - endDirection * radius).magnitude :
            Mathf.Abs(point.magnitude - radius);
        return distance - 1.8f;
    }

    private static Color WhiteAlpha(float distance) => new(1, 1, 1, Mathf.Clamp01(0.5f - distance));

    private static Sprite MakeSprite(string name, int width, int height, Func<float, float, Color> pixel,
        Vector4 border = default, bool readable = false)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            pixels[y * width + x] = pixel(x + 0.5f - width * 0.5f, y + 0.5f - height * 0.5f);
        texture.SetPixels32(pixels);
        texture.Apply(false, !readable);
        return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
            100, 0, SpriteMeshType.FullRect, border);
    }

    public void Dispose()
    {
        foreach (Sprite icon in _icons) DestroySprite(icon);
        DestroySprite(Rounded);
        DestroySprite(Circle);
        DestroySprite(Wallpaper);
        DestroySprite(ScreenShape);
        DestroySprite(RingSignal);
    }

    private static void DestroySprite(Sprite sprite)
    {
        if (!sprite) return;
        UnityEngine.Object.Destroy(sprite.texture);
        UnityEngine.Object.Destroy(sprite);
    }
}
