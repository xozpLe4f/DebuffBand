using System;
using DebuffBand.Drawing;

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

/// <summary>設定画面の色。差し色だけは、選んでいるデザインに合わせて変わる。</summary>
internal static class Theme
{
    public static readonly Rgb Side = Rgb.From(0x151B29);
    public static readonly Rgb Surface = Rgb.From(0x1C2435);
    public static readonly Rgb Raise = Rgb.From(0x2A354C);
    public static readonly Rgb Hover = Rgb.From(0x344160);
    public static readonly Rgb Line = Rgb.From(0x323E58);
    public static readonly Rgb Text = Rgb.From(0xEEF2F9);
    public static readonly Rgb Sub = Rgb.From(0xA9B5CC);
    public static readonly Rgb Plate = Rgb.From(0x121826);
    public static readonly Rgb Warn = Rgb.From(0xFFB27A);
    public static readonly Rgb Ink = Rgb.From(0x101624);
    public static readonly Rgb White = Rgb.From(0xFFFFFF);

    /// <summary>デザインを選ぶ絵の、後ろの色。</summary>
    public static readonly Rgb Sky = Rgb.From(0x243044);

    /// <summary>見本が動く場所にかける色。後ろのゲーム画面が透ける濃さにする。</summary>
    public static readonly Rgb Shade = Rgb.From(0x0C111E);
    public const float StageShade = 0.34f;

    public static Rgb AccentOf(BandDesign design) => design switch
    {
        BandDesign.Star => Rgb.From(0x9CCBFF),
        BandDesign.Gear => Rgb.From(0xE5AE6C),
        BandDesign.Line => Rgb.From(0xCBD6EC),
        _ => Rgb.From(0xF0CD7E),
    };

    /// <summary>差し色の上にのせる文字の色。</summary>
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
