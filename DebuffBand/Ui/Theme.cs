using System;

namespace DebuffBand.Ui;

/// <summary>0〜255 の色。</summary>
internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb From(uint hex) => new((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    public Rgb Lighter(float amount) => Lerp(this, new Rgb(255, 255, 255), amount);

    public static Rgb Lerp(Rgb a, Rgb b, float t) => new(
        (byte)(a.R + ((b.R - a.R) * t) + 0.5f),
        (byte)(a.G + ((b.G - a.G) * t) + 0.5f),
        (byte)(a.B + ((b.B - a.B) * t) + 0.5f));
}

/// <summary>設定画面の色と角の丸み。黒とグレーだけで作り、色が付くのは帯とアイコンだけにする。</summary>
internal static class Theme
{
    public static readonly Rgb Side = Rgb.From(0x0E0E0E);
    public static readonly Rgb Surface = Rgb.From(0x171717);
    public static readonly Rgb Raise = Rgb.From(0x292929);
    public static readonly Rgb Hover = Rgb.From(0x383838);
    public static readonly Rgb Line = Rgb.From(0x303030);
    public static readonly Rgb Text = Rgb.From(0xEFEFEF);
    public static readonly Rgb Sub = Rgb.From(0xA6A6A6);
    public static readonly Rgb Plate = Rgb.From(0x0B0B0B);
    public static readonly Rgb Warn = Rgb.From(0xFFB27A);
    public static readonly Rgb Ink = Rgb.From(0x121212);
    public static readonly Rgb White = Rgb.From(0xFFFFFF);

    /// <summary>選んでいるものの色。</summary>
    public static readonly Rgb Pick = Rgb.From(0xD0D0D0);

    /// <summary>Pick の上にのせる、控えめな文字の色。</summary>
    public static readonly Rgb PickSub = Rgb.From(0x444444);

    /// <summary>同じ選択肢が縦に並ぶ所で、ふだんの選び方に使う控えめな色。変えたものだけが Pick で目立つ。</summary>
    public static readonly Rgb Usual = Rgb.From(0x4C4C4C);

    /// <summary>デザインを選ぶ絵の、後ろの色。</summary>
    public static readonly Rgb Sky = Rgb.From(0x2B2B2B);

    /// <summary>見本が動く場所にかける色。後ろのゲーム画面が透ける濃さにする。</summary>
    public static readonly Rgb Shade = Rgb.From(0x000000);
    public const float StageShade = 0.34f;

    /// <summary>部品の角の丸み。</summary>
    public const float Corner = 2f;

    /// <summary>窓の角の丸み。</summary>
    public const float WindowCorner = 4f;

    /// <summary>選んでいるものの上にのせる文字の色。</summary>
    public static Rgb On(Rgb accent) => Contrast(accent, Ink) >= Contrast(accent, White) ? Ink : White;

    private static float Contrast(Rgb a, Rgb b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (MathF.Max(x, y) + 0.05f) / (MathF.Min(x, y) + 0.05f);
    }

    private static float Luminance(Rgb color)
    {
        return (0.2126f * Linear(color.R)) + (0.7152f * Linear(color.G)) + (0.0722f * Linear(color.B));

        static float Linear(byte value)
        {
            var v = value / 255f;
            return v <= 0.03928f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        }
    }
}
