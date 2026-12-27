using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace DebuffBand.Ui;

/// <summary>設定画面で使う書体。</summary>
internal enum UiFont
{
    Small,
    Body,
    Heading,
}

/// <summary>書体を用意する側。ゲームなしでも画面を確かめられるように分けてある。</summary>
internal interface IUiFonts
{
    /// <summary>破棄するまで、その書体を使う。</summary>
    IDisposable Push(UiFont font);
}

/// <summary>
/// 設定画面の部品。位置と長さは、拡大率が1のときのピクセルで、画面の左上から測る。
/// 部品の見た目はすべて自分で描き、押せる範囲の判定だけを ImGui に任せる。DamageWave の設定画面と同じもの。
/// </summary>
internal sealed class Panel(IUiFonts fonts)
{
    private const float DisabledAlpha = 0.4f;

    private readonly Dictionary<string, float> switches = [];
    private ImDrawListPtr list;
    private Vector2 origin;

    /// <summary>窓を開く前に <see cref="Measure"/> を使うときだけ、先に決めておく。ふだんは <see cref="Begin"/> が決める。</summary>
    public float Scale { get; set; } = 1f;

    public Rgb Accent { get; set; } = Theme.Text;

    /// <summary>false の間に描いた部品は薄くなり、押せない。</summary>
    public bool Enabled { get; set; } = true;

    public ImDrawListPtr List => list;

    /// <summary>今の ImGui の窓に描き始める。</summary>
    public void Begin(Vector2 topLeft, float scale)
    {
        list = ImGui.GetWindowDrawList();
        origin = topLeft;
        Scale = scale;
        Enabled = true;
    }

    public Vector2 At(float x, float y) => Round(origin + (new Vector2(x, y) * Scale));

    // ------------------------------------------------------------------
    // 図形と文字
    // ------------------------------------------------------------------

    public void Fill(float x, float y, float width, float height, Rgb color, float radius = 0f, ImDrawFlags corners = ImDrawFlags.RoundCornersAll, float alpha = 1f)
        => list.AddRectFilled(At(x, y), At(x + width, y + height), Pack(color, alpha), radius * Scale, radius > 0f ? corners : ImDrawFlags.RoundCornersNone);

    public void Frame(float x, float y, float width, float height, Rgb color, float radius, float thickness)
    {
        // 線の太さの分だけ内側に寄せ、外側の寸法をそろえる。
        var inset = new Vector2(thickness * Scale / 2f);
        list.AddRect(At(x, y) + inset, At(x + width, y + height) - inset, Pack(color), radius * Scale, ImDrawFlags.RoundCornersAll, thickness * Scale);
    }

    public void Circle(float x, float y, float radius, Rgb color) => list.AddCircleFilled(origin + (new Vector2(x, y) * Scale), radius * Scale, Pack(color), 32);

    public void Stroke(float x1, float y1, float x2, float y2, Rgb color, float thickness)
        => list.AddLine(origin + (new Vector2(x1, y1) * Scale), origin + (new Vector2(x2, y2) * Scale), Pack(color), thickness * Scale);

    /// <summary>1行の文字。y は行の真ん中の高さ。</summary>
    public void Text(float x, float y, string text, Rgb color, UiFont font = UiFont.Body)
    {
        using (fonts.Push(font))
        {
            var height = ImGui.GetFontSize();
            var place = origin + (new Vector2(x, y) * Scale) - new Vector2(0f, height * 0.535f);
            list.AddText(Round(place), Pack(color), text);
        }
    }

    public void TextCenter(float x, float y, string text, Rgb color, UiFont font = UiFont.Body) => Text(x - (Measure(text, font) / 2f), y, text, color, font);

    public void TextRight(float x, float y, string text, Rgb color, UiFont font = UiFont.Body) => Text(x - Measure(text, font), y, text, color, font);

    /// <summary>width で折り返す文字。y は1行目の真ん中の高さ。使った行数を返す。</summary>
    public int Paragraph(float x, float y, float width, string text, Rgb color, float lineHeight = 19f)
    {
        var lines = Wrap(text, width, UiFont.Small);
        for (var i = 0; i < lines.Count; i++) Text(x, y + (i * lineHeight), lines[i], color, UiFont.Small);
        return lines.Count;
    }

    /// <summary>width に収まらない文章を、途中で切って「…」を付ける。</summary>
    public string Shorten(string text, float width, UiFont font)
    {
        using (fonts.Push(font))
        {
            var room = width * Scale;
            if (ImGui.CalcTextSize(text).X <= room) return text;
            room -= ImGui.CalcTextSize("…").X;
            var used = 0f;
            for (var i = 0; i < text.Length; i++)
            {
                used += ImGui.CalcTextSize(text[i].ToString()).X;
                if (used > room) return text[..i] + "…";
            }

            return text;
        }
    }

    public float Measure(string text, UiFont font)
    {
        using (fonts.Push(font)) return ImGui.CalcTextSize(text).X / Scale;
    }

    private List<string> Wrap(string text, float width, UiFont font)
    {
        var lines = new List<string>();
        var from = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            // 句読点は、次の行の頭に送らない。
            var hanging = i < text.Length && text[i] is '、' or '。' or ')';
            if (i < text.Length && (hanging || Measure(text[from..(i + 1)], font) <= width)) continue;
            // 英単語は途中で切らず、手前の空白で折り返す。
            var end = i;
            if (i < text.Length && char.IsAsciiLetterOrDigit(text[i]) && char.IsAsciiLetterOrDigit(text[i - 1]))
            {
                var space = text.LastIndexOf(' ', i - 1, i - from);
                if (space > from) end = space + 1;
            }

            lines.Add(text[from..end].TrimEnd());
            from = end;
            i = end;
        }

        return lines;
    }

    private static Vector2 Round(Vector2 at) => new(MathF.Round(at.X), MathF.Round(at.Y));

    public uint Pack(Rgb color, float alpha = 1f)
    {
        var a = (uint)((alpha * (Enabled ? 1f : DisabledAlpha) * 255f) + 0.5f);
        return (a << 24) | ((uint)color.B << 16) | ((uint)color.G << 8) | color.R;
    }

    // ------------------------------------------------------------------
    // 押せる部品
    // ------------------------------------------------------------------

    /// <summary>押せる範囲。押されたら true。</summary>
    public bool Press(string id, float x, float y, float width, float height, out bool hovered)
    {
        hovered = false;
        if (!Enabled) return false;
        ImGui.SetCursorScreenPos(At(x, y));
        var pressed = ImGui.InvisibleButton(id, At(x + width, y + height) - At(x, y));
        hovered = ImGui.IsItemHovered();
        return pressed;
    }

    /// <summary>ボタン。y は上端。strong なら、差し色で目立たせる。</summary>
    public bool Button(string id, string text, float x, float y, float width, float height = 36f, bool strong = false)
    {
        var pressed = Press(id, x, y, width, height, out var hovered);
        Fill(x, y, width, height, strong ? hovered ? Accent.Lighter(0.25f) : Accent : hovered ? Theme.Hover : Theme.Raise, 8f);
        TextCenter(x + (width / 2f), y + (height / 2f), text, strong ? Theme.On(Accent) : Theme.Text);
        return pressed;
    }

    /// <summary>目立たせない、下線だけのボタン。y は文字の真ん中の高さで、right なら x は右端。</summary>
    public bool Link(string id, string text, float x, float y, bool right = false)
    {
        var width = Measure(text, UiFont.Small);
        if (right) x -= width;
        var pressed = Press(id, x - 4f, y - 13f, width + 8f, 26f, out var hovered);
        var color = hovered ? Theme.Text : Theme.Sub;
        Text(x, y, text, color, UiFont.Small);
        if (Enabled) Fill(x, y + 10f, width, 1f, color);
        return pressed;
    }

    /// <summary>入と切のスイッチ。y は真ん中の高さ。label が前なら、つまみは文字の右に付く。押されたら true。</summary>
    public bool Switch(string id, string label, float x, float y, bool on, bool labelFirst = false)
    {
        const float width = 38f;
        const float gap = 10f;
        var text = Measure(label, UiFont.Body);
        var pressed = Press(id, x, y - 15f, width + gap + text, 30f, out _);

        // 切り替わりは、つまみが滑る短い動きで見せる。
        var target = on ? 1f : 0f;
        var step = ImGui.GetIO().DeltaTime / 0.11f;
        var now = switches.TryGetValue(id, out var last) ? last + Math.Clamp(target - last, -step, step) : target;
        switches[id] = now;

        var left = labelFirst ? x + text + gap : x;
        Text(labelFirst ? x : x + width + gap, y, label, Theme.Text);
        Fill(left, y - 11f, width, 22f, Rgb.Lerp(Theme.Hover, Accent, now), 11f);
        Circle(left + 11f + (16f * now), y, 8f, Rgb.Lerp(Theme.Sub, Theme.On(Accent), now));
        return pressed;
    }

    /// <summary>
    /// 横のスライダー。y は文字の真ん中の高さで、全体の高さは約 38。動かしている間は true を返し、value が変わる。
    /// released は、動かし終えて手を離したとき。
    /// </summary>
    public bool Slider(string id, string label, float x, float y, float width, ref float value, float min, float max, float step, string shown, out bool released)
    {
        const float knob = 8f;
        var rail = y + 22f;
        var changed = false;
        released = false;
        var hot = false;
        if (Enabled)
        {
            Press(id, x - knob, rail - 11f, width + (knob * 2f), 22f, out hot);
            released = ImGui.IsItemDeactivated();
            if (ImGui.IsItemActive())
            {
                hot = true;
                var along = (ImGui.GetMousePos().X - At(x, 0f).X) / (width * Scale);
                var next = Math.Clamp(min + (MathF.Round((max - min) * Math.Clamp(along, 0f, 1f) / step) * step), min, max);
                changed = MathF.Abs(next - value) > step / 4f;
                if (changed) value = next;
            }
        }

        var filled = Math.Clamp((value - min) / (max - min), 0f, 1f) * width;
        Text(x, y, label, Theme.Sub, UiFont.Small);
        TextRight(x + width, y, shown, Theme.Text, UiFont.Small);
        Fill(x, rail - 2f, width, 4f, Theme.Raise, 2f);
        if (filled > 1f) Fill(x, rail - 2f, filled, 4f, Accent, 2f);
        Circle(x + filled, rail, hot ? knob + 1f : knob, Theme.Text);
        return changed;
    }

    /// <summary>並んだ選択肢から1つを選ぶ。columns 個ごとに折り返す。選び直されたら、その番号を返す。</summary>
    public int? Choose(string id, ReadOnlySpan<string> options, float x, float y, float width, int current, int columns, float rowHeight = 32f, UiFont font = UiFont.Body)
    {
        const float edge = 3f;
        const float gap = 2f;
        var rows = (options.Length + columns - 1) / columns;
        var cell = (width - (edge * 2f) - (gap * (columns - 1))) / columns;
        int? chosen = null;
        Fill(x, y, width, (edge * 2f) + (rows * rowHeight) + ((rows - 1) * gap), Theme.Raise, 8f);
        for (var i = 0; i < options.Length; i++)
        {
            var (row, column) = Math.DivRem(i, columns);
            var left = x + edge + (column * (cell + gap));
            var top = y + edge + (row * (rowHeight + gap));
            var pressed = Press($"{id}.{i}", left, top, cell, rowHeight, out var hovered);
            if (i == current) Fill(left, top, cell, rowHeight, Accent, 6f);
            else if (pressed) chosen = i;
            TextCenter(left + (cell / 2f), top + (rowHeight / 2f), options[i], i == current ? Theme.On(Accent) : hovered ? Theme.Text : Theme.Sub, font);
        }

        return chosen;
    }
}
