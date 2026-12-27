using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using DebuffBand.Drawing;
using DebuffBand.Reading;

namespace DebuffBand.Ui;

/// <summary>設定画面から、プラグインの側に頼むこと。</summary>
internal interface ISettingsHost
{
    string Version { get; }

    /// <summary>伝えるべき問題。なければ null。</summary>
    string? Problem { get; }

    /// <summary>ゲーム画面に見本を出しているか。</summary>
    bool Testing { get; set; }

    /// <summary>保存できたら true。</summary>
    bool Save();

    /// <summary>設定画面を隠して、位置を決め始める。</summary>
    void StartPlacing();

    /// <summary>標準の文字を消せない理由。問題がなければ null。</summary>
    string? StandardProblem { get; }

    DebuffInfo? InfoOf(uint id);

    IDalamudTextureWrap? IconOf(uint icon);
}

/// <summary>
/// 設定画面の中身。変えた内容はすぐ表示に効き、操作を終えたときに保存する。
/// list はゲーム画面と同じ大きさの一覧、mini はデザインを選ぶ絵に使う小さい一覧。
/// </summary>
internal sealed class SettingsView(Settings settings, BandList list, BandList mini, IUiFonts fonts, ISettingsHost host)
{
    /// <summary>拡大率が1のときの、画面の大きさ。</summary>
    public const float Width = 940f;
    public const float Height = 690f;

    /// <summary>デザインを選ぶ絵の、一覧の拡大率。</summary>
    public const float MiniScale = 0.64f;

    private const float Head = 56f;
    private const float Side = 184f;
    private const float Main = Width - Side;
    private const float StageHeight = 204f;
    private const float Top = Head + StageHeight;
    private const float Left = Side + 24f;
    private const float Right = Width - 24f;
    private const float Column = 330f;
    private const float Second = Right - Column;
    private const float Foot = Height - 28f;
    private const float Radius = 14f;

    private enum Page
    {
        Design,
        Content,
        Place,
        Hide,
    }

    private static readonly (Page Page, string Label)[] Pages = [(Page.Design, "デザイン"), (Page.Content, "表示する内容"), (Page.Place, "位置と動き"), (Page.Hide, "隠すデバフ")];

    /// <summary>選ぶ絵の並び。左上から右へ、下の段へと続く。</summary>
    private static readonly (BandDesign Design, string Note)[] Designs =
    [
        (BandDesign.Line, "細い光の線で縁取る、飾りの少ない帯"),
        (BandDesign.Plate, "金の枠に光が走り、下のゲージが減っていく"),
        (BandDesign.Star, "光の線から帯が開き、流れ星のように抜ける"),
        (BandDesign.Gear, "歯車が帯を引き出し、1秒ごとに回る"),
    ];

    private static readonly string[] LineNames = ["1行", "2行", "3行"];
    private static readonly string[] HoldNames = ["消えるまで", "決めた秒数だけ"];
    private static readonly string[] AlignNames = ["左の端をそろえる", "行ごとに中央"];
    private static readonly string[] FromNames = ["左から", "右から"];
    private static readonly string[] ToNames = ["左へ", "右へ"];
    private static readonly string[] HideNames = ["表示する", "隠す"];

    private readonly Panel ui = new(fonts);
    private readonly StageSample stage = new();

    /// <summary>デザインを選ぶ絵に出す1行。残り時間だけがくり返し減る。</summary>
    private readonly DebuffRow[] cardRow = [new() { Id = 202, BornMs = double.NegativeInfinity, ShownMs = double.NegativeInfinity, Total = 12f, Stacks = 2 }];

    /// <summary>「隠すデバフ」に並べるもの。押す直前に並びがずれないよう、一覧にマウスがある間は変えない。</summary>
    private readonly List<uint> kinds = [];
    private readonly Dictionary<uint, (string Effect, string Short)> shortened = [];
    private float shortenedFor;
    private bool overRows;

    private Page page = Page.Design;

    /// <summary>スライダーを動かしている途中の大きさ。文字の画像を何度も作り直さないよう、離したときに決める。</summary>
    private float? sizeDraft;

    /// <summary>変えたあと、まだ保存していない。操作している間は待ち、手を離したときに一度だけ保存する。</summary>
    private bool unsaved;
    private bool saveFailed;
    private double now;

    /// <summary>「×」が押されたか。</summary>
    public bool CloseRequested { get; private set; }

    public void OnClose()
    {
        host.Testing = false;
        overRows = false;
        if (unsaved) Save();
        sizeDraft = null;
    }

    /// <summary>今の ImGui の窓に描く。listScale は、ゲーム画面の一覧の拡大率。</summary>
    public void Draw(Vector2 topLeft, float scale, float listScale, double nowMs)
    {
        now = nowMs;
        CloseRequested = false;
        ui.Begin(topLeft, scale);
        ui.Accent = Theme.AccentOf(settings.Design);

        DrawHead();
        DrawSide();
        if (page != Page.Hide) DrawStage(listScale);
        var top = page == Page.Hide ? Head : Top;
        ui.Fill(Side, top, Main, Height - top, Theme.Surface, Radius, ImDrawFlags.RoundCornersBottomRight);
        switch (page)
        {
            case Page.Design: DrawDesigns(); break;
            case Page.Content: DrawContent(); break;
            case Page.Place: DrawPlace(); break;
            default: DrawHide(); break;
        }

        if (unsaved && !ImGui.IsAnyItemActive()) Save();
    }

    // ------------------------------------------------------------------
    // 枠
    // ------------------------------------------------------------------

    private void DrawHead()
    {
        const string label = "デバフを表示する";
        ui.Fill(0f, 0f, Width, Head, Theme.Side, Radius, ImDrawFlags.RoundCornersTop);
        ui.Text(24f, Head / 2f, "DebuffBand", Theme.Text, UiFont.Heading);

        var close = Width - 48f;
        var toggle = close - 16f - 48f - ui.Measure(label, UiFont.Body);
        DragWindow(toggle - 12f);
        if (ui.Switch("enabled", label, toggle, Head / 2f, settings.Enabled, labelFirst: true))
        {
            settings.Enabled = !settings.Enabled;
            unsaved = true;
        }

        if (ui.Press("close", close, 11f, 34f, 34f, out var hovered)) CloseRequested = true;
        if (hovered) ui.Fill(close, 11f, 34f, 34f, Theme.Hover, 8f);
        var cross = hovered ? Theme.Text : Theme.Sub;
        ui.Stroke(close + 12f, 23f, close + 22f, 33f, cross, 2f);
        ui.Stroke(close + 22f, 23f, close + 12f, 33f, cross, 2f);

        // 伝えるべき問題があるときだけ、上の空いているところに出す。
        var problem = host.Problem ?? (saveFailed ? "設定を保存できませんでした。今の設定は、ゲームを終えると失われます。" : null);
        if (problem is not null) ui.Paragraph(Left, 19f, toggle - 24f - Left, problem, Theme.Warn, 18f);
    }

    /// <summary>上の帯をつかんで、窓を動かす。題名の帯がない窓なので、自分で動かす。</summary>
    private void DragWindow(float width)
    {
        ui.Press("drag", 0f, 0f, width, Head, out _);
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) return;

        var place = ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta;
        var viewport = ImGui.GetMainViewport();
        var keep = new Vector2(Side, Head) * ui.Scale;
        if ((ImGui.GetIO().ConfigFlags & ImGuiConfigFlags.ViewportsEnable) == 0)
            place = Vector2.Max(viewport.Pos, Vector2.Min(place, viewport.Pos + viewport.Size - keep));
        ImGui.SetWindowPos(place);
    }

    private void DrawSide()
    {
        ui.Fill(0f, Head, Side, Height - Head, Theme.Side, Radius, ImDrawFlags.RoundCornersBottomLeft);
        for (var i = 0; i < Pages.Length; i++)
        {
            var (target, label) = Pages[i];
            var top = 64f + (i * 46f);
            var here = target == page;
            var pressed = ui.Press($"page.{i}", 12f, top, 160f, 42f, out var hovered);
            if (here) ui.Fill(12f, top, 160f, 42f, Theme.Raise, 8f);
            ui.Text(24f, top + 21f, label, here || hovered ? Theme.Text : Theme.Sub);
            if (!pressed || here) continue;
            page = target;
            overRows = false;
            stage.Play(settings, 0, now);
        }

        ui.Text(24f, 586f, "ゲーム画面で試す", Theme.Sub, UiFont.Small);
        if (ui.Button("try", host.Testing ? "止める" : "見本を出す", 12f, 604f, 160f)) host.Testing = !host.Testing;
        ui.Text(24f, Foot + 2f, $"バージョン {host.Version}", Theme.Sub, UiFont.Small);
    }

    /// <summary>
    /// 見本が動く場所。後ろのゲーム画面が透けるので、実際の背景での見え方が分かる。
    /// 大きさは実際と同じ。2つ入りきらなければ1つにし、それでも幅が足りなければ、縮めて見せる。
    /// </summary>
    private void DrawStage(float listScale)
    {
        const float gap = 14f;
        ui.Fill(Side, Head, Main, StageHeight, Theme.Shade, alpha: Theme.StageShade);
        var (tracker, ms) = stage.Rows(settings, now, listScale > ui.Scale * 1.07f);
        var (min, max, center) = (ui.At(Side, Head), ui.At(Width, Top), ui.At(Side + (Main / 2f), Head + (StageHeight / 2f)));
        var factor = MathF.Min(1f, (Main - (gap * 2f)) * ui.Scale / (list.WidthOf(settings.Design) * listScale));
        ui.List.PushClipRect(min, max, true);
        if (factor < 1f)
        {
            using (new ShrinkScope(ui.List, min, max, center, factor)) DrawSample();
            ui.Text(Side + 14f, Top - 14f, $"見本は {factor * 100f:0} % に縮めて表示しています。", Theme.Sub, UiFont.Small);
        }
        else
        {
            DrawSample();
        }

        ui.List.PopClipRect();
        void DrawSample() => list.Draw(ui.List, center, listScale, BandLook.Of(settings), tracker.Rows, ms, tracker.More);
    }
    // ------------------------------------------------------------------
    // デザイン
    // ------------------------------------------------------------------

    /// <summary>それぞれのデザインの帯そのものを、選ぶボタンにする。</summary>
    private void DrawDesigns()
    {
        const float gap = 14f;
        const float width = (Right - Left - gap) / 2f;
        const float height = 184f;
        const float picture = 112f;
        cardRow[0].Remaining = 10f - (float)(now / 1000 % 8);
        for (var i = 0; i < Designs.Length; i++)
        {
            var (design, note) = Designs[i];
            var (row, column) = Math.DivRem(i, 2);
            var (left, top) = (Left + (column * (width + gap)), Top + 20f + (row * (height + gap)));
            var here = settings.Design == design;
            var pressed = ui.Press($"design.{i}", left, top, width, height, out var hovered);
            ui.Fill(left, top, width, height, Theme.Plate, 10f);
            ui.Fill(left, top, width, picture, Theme.Sky, 10f, ImDrawFlags.RoundCornersTop);
            ui.List.PushClipRect(ui.At(left, top), ui.At(left + width, top + picture), true);
            mini.Draw(ui.List, ui.At(left + (width / 2f), top + (picture / 2f)), MiniScale * ui.Scale, new BandLook(design, 1, true, false, 1, 1, 1f), cardRow, now);
            ui.List.PopClipRect();
            ui.Text(left + 16f, top + picture + 24f, BandDesigns.NameOf(design), Theme.Text);
            ui.Text(left + 16f, top + picture + 48f, note, Theme.Sub, UiFont.Small);
            ui.Frame(left, top, width, height, here ? ui.Accent : hovered ? Theme.Hover : Theme.Line, 10f, 2f);
            if (!pressed || here) continue;
            settings.Design = design;
            Commit(0);
        }
    }

    // ------------------------------------------------------------------
    // 表示する内容
    // ------------------------------------------------------------------

    private void DrawContent()
    {
        if (ui.Switch("effect", "効果の文章", Left, Top + 32f, settings.Effect))
        {
            settings.Effect = !settings.Effect;
            Commit(StageSample.Settled);
        }

        ui.Enabled = settings.Effect;
        ui.Text(Left, Top + 72f, "行数の上限", Theme.Sub, UiFont.Small);
        if (Choose("lines", LineNames, Left, Top + 88f, settings.Lines - 1) is { } lines)
        {
            settings.Lines = lines + 1;
            Commit(StageSample.Settled);
        }

        ui.Enabled = true;
        if (ui.Switch("time", "残り時間の数字", Left, Top + 161f, settings.Time))
        {
            settings.Time = !settings.Time;
            Commit(StageSample.Settled);
        }

        ui.Paragraph(Left, Top + 200f, Column, "数字を消しても、線や輪の動きで残り時間が分かります。", Theme.Sub, 21f);

        if (ui.Switch("standard", "ゲーム標準の文字を消す", Left, Top + 268f, settings.HideStandard))
        {
            settings.HideStandard = !settings.HideStandard;
            unsaved = true;
        }

        var problem = settings.HideStandard ? host.StandardProblem : null;
        ui.Paragraph(Left, Top + 307f, Column, problem ?? "自分に付いたデバフの文字だけを消します。敵や味方に付いた分は残ります。", problem is null ? Theme.Sub : Theme.Warn, 21f);

        ui.Text(Second, Top + 30f, "表示する時間", Theme.Sub, UiFont.Small);
        if (Choose("hold", HoldNames, Second, Top + 46f, settings.Hold ? 1 : 0) is { } hold)
        {
            settings.Hold = hold == 1;
            Commit(0);
        }

        ui.Enabled = settings.Hold;
        Slide("seconds", "付いてからの秒数", Second, Top + 110f, settings.Seconds, Settings.MinSeconds, Settings.MaxSeconds, "秒", value => settings.Seconds = value);
        ui.Paragraph(Second, Top + 170f, Column, "デバフが残っていても、この秒数で消します。付け直されると、また出ます。", Theme.Sub, 21f);
        ui.Enabled = true;

        Slide("limit", "同時に出す数の上限", Second, Top + 236f, settings.Limit, Settings.MinLimit, Settings.MaxLimit, "個", value => settings.Limit = value, from: StageSample.Settled);
        ui.Paragraph(Second, Top + 296f, Column, "上限を超えると、新しいものを優先して出し、下に「ほか2件」のように書きます。", Theme.Sub, 21f);

        ui.Text(Left, Foot, "PvP、ムービー、撮影モードでは表示しません。", Theme.Sub, UiFont.Small);
        if (!ResetLink()) return;
        settings.ResetContent();
        Commit(0);
    }

    // ------------------------------------------------------------------
    // 位置と動き
    // ------------------------------------------------------------------

    private void DrawPlace()
    {
        ui.Text(Left, Top + 32f, "位置と大きさ", Theme.Text, UiFont.Heading);
        if (ui.Button("place", "画面で位置を決める", Left, Top + 62f, 176f)) host.StartPlacing();
        ui.Text(Left + 192f, Top + 80f, $"横 {settings.X * 100f:0} %、縦 {settings.Y * 100f:0} %", Theme.Sub, UiFont.Small);

        var size = sizeDraft ?? settings.Size;
        if (ui.Slider("size", "大きさ", Left, Top + 126f, Column, ref size, Settings.MinSize, Settings.MaxSize, Settings.SizeStep, $"{size:0} %", out var released)) sizeDraft = size;
        if (released && sizeDraft is { } chosen)
        {
            settings.Size = (int)MathF.Round(chosen);
            sizeDraft = null;
            Commit(StageSample.Settled);
        }

        ui.Text(Left, Top + 187f, "行のそろえ方", Theme.Sub, UiFont.Small);
        if (Choose("align", AlignNames, Left, Top + 203f, settings.Align == RowAlign.Center ? 1 : 0) is { } align)
        {
            settings.Align = align == 1 ? RowAlign.Center : RowAlign.Left;
            Commit(StageSample.Settled);
        }

        ui.Text(Second, Top + 32f, "動き", Theme.Text, UiFont.Heading);
        ui.Text(Second, Top + 73f, "入る向き", Theme.Sub, UiFont.Small);
        if (Choose("from", FromNames, Second, Top + 89f, settings.From == DebuffBand.Side.Right ? 1 : 0) is { } from)
        {
            settings.From = from == 1 ? DebuffBand.Side.Right : DebuffBand.Side.Left;
            Commit(0);
        }

        ui.Text(Second, Top + 154f, "出る向き", Theme.Sub, UiFont.Small);
        if (Choose("to", ToNames, Second, Top + 170f, settings.To == DebuffBand.Side.Right ? 1 : 0) is { } to)
        {
            settings.To = to == 1 ? DebuffBand.Side.Right : DebuffBand.Side.Left;
            Commit(StageSample.Leaving);
        }

        Slide("speed", "動きの速さ", Second, Top + 234f, settings.Speed, Settings.MinSpeed, Settings.MaxSpeed, "%", value => settings.Speed = value, Settings.SpeedStep);

        if (!ResetLink()) return;
        settings.ResetPlace();
        sizeDraft = null;
        Commit(0);
    }

    // ------------------------------------------------------------------
    // 隠すデバフ
    // ------------------------------------------------------------------

    private void DrawHide()
    {
        const float first = Head + 84f;
        const float last = Foot - 26f;
        const float height = 66f;
        ui.Text(Left, 86f, "隠すデバフ", Theme.Text, UiFont.Heading);
        ui.Text(Left, 112f, "最近自分に付いたデバフが、新しい順に並びます。隠したデバフは、いつもここに残ります。", Theme.Sub, UiFont.Small);
        if (!overRows)
        {
            kinds.Clear();
            kinds.AddRange(settings.Recent.Concat(settings.Hidden.Except(settings.Recent)));
        }

        if (kinds.Count == 0) ui.Text(Left, first + 40f, "まだ何もありません。デバフが付くと、ここに並びます。", Theme.Sub);
        if (shortenedFor != ui.Scale)
        {
            shortened.Clear();
            shortenedFor = ui.Scale;
        }

        // 多いときに中だけを動かせるよう、小さな窓の中に描き、終わったら元の画面に戻す。
        var (home, scale, accent) = (ui.At(0f, 0f), ui.Scale, ui.Accent);
        var overflow = kinds.Count * height > last - first;
        PushScrollStyle(scale);
        ImGui.SetCursorScreenPos(ui.At(Left, first));
        if (ImGui.BeginChild("hide.rows", ui.At(Right, last) - ui.At(Left, first), false, ImGuiWindowFlags.NoBackground))
        {
            overRows = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
            var scroll = ImGui.GetScrollY();
            ui.Begin(home - new Vector2(0f, scroll), scale);
            ui.Accent = accent;
            for (var i = 0; i < kinds.Count; i++)
            {
                var top = first + (i * height);
                if (top + height < first + (scroll / scale) || top > last + (scroll / scale)) continue;
                DrawHideRow(kinds[i], top, overflow ? Right - 20f : Right);
            }

            ImGui.SetCursorScreenPos(ui.At(Left, first + (kinds.Count * height) - 1f));
            ImGui.Dummy(Vector2.One);
        }

        ImGui.EndChild();
        PopScrollStyle();
        ui.Begin(home, scale);
        ui.Accent = accent;

        var count = settings.Hidden.Count;
        ui.Text(Left, Foot, count > 0 ? $"{count}件を隠しています。" : "隠しているデバフはありません。", Theme.Sub, UiFont.Small);
        ui.Enabled = count > 0;
        if (ui.Link("show.all", "すべて表示に戻す", Right, Foot, right: true))
        {
            settings.Hidden.Clear();
            unsaved = true;
        }

        ui.Enabled = true;
    }

    private void DrawHideRow(uint kind, float top, float right)
    {
        const float choice = 220f;
        if (host.InfoOf(kind) is not { } info) return;
        var hidden = settings.Hidden.Contains(kind);
        ui.Fill(Left, top, right - Left, 1f, Theme.Line);

        // 隠しているものは、薄くする。
        ui.Enabled = !hidden;
        if (host.IconOf(info.Icon) is { } icon) ui.List.AddImage(icon.Handle, ui.At(Left, top + 10f), ui.At(Left + 34f, top + 55f), Vector2.Zero, Vector2.One, ui.Pack(Theme.White));
        var note = info.Effect.Length > 0;
        ui.Text(Left + 50f, top + (note ? 23f : 33f), info.Name, Theme.Text);
        if (note) ui.Text(Left + 50f, top + 45f, ShortOf(kind, info.Effect, right - choice - 16f - Left - 50f), Theme.Sub, UiFont.Small);
        ui.Enabled = true;

        if (ui.Choose($"hide.{kind}", HideNames, right - choice, top + 15f, choice, hidden ? 1 : 0, 2, 30f, UiFont.Small) is not { } chosen) return;
        if (chosen == 1) settings.Hidden.Add(kind);
        else settings.Hidden.Remove(kind);
        unsaved = true;
    }

    private string ShortOf(uint kind, string effect, float width)
    {
        if (shortened.TryGetValue(kind, out var known) && known.Effect == effect) return known.Short;
        var line = ui.Shorten(effect.ReplaceLineEndings(" "), width, UiFont.Small);
        shortened[kind] = (effect, line);
        return line;
    }

    private void PushScrollStyle(float scale)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 5f * scale);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, 0u);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, ui.Pack(Theme.Line));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, ui.Pack(Theme.Hover));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, ui.Pack(Theme.Sub));
    }

    private static void PopScrollStyle()
    {
        ImGui.PopStyleColor(4);
        ImGui.PopStyleVar(3);
    }

    // ------------------------------------------------------------------
    // 共通
    // ------------------------------------------------------------------

    private int? Choose(string id, ReadOnlySpan<string> names, float x, float y, int current) => ui.Choose(id, names, x, y, Column, current, names.Length, 30f, UiFont.Small);

    private bool ResetLink() => ui.Link("reset", "このページを初期値に戻す", Right, Foot, right: true);

    private void Slide(string id, string label, float x, float y, int current, int min, int max, string unit, Action<int> set, int step = 1, double from = 0)
    {
        var value = (float)current;
        if (!ui.Slider(id, label, x, y, Column, ref value, min, max, step, $"{current} {unit}", out _)) return;
        set((int)MathF.Round(value));
        Commit(from);
    }

    /// <summary>
    /// 変えたことを覚え、見本を from 秒の場面から見せ直す。保存は、操作が終わってから行う。
    /// 並んだ場面で違いが分かるものは、もう並んでいれば、そのまま続ける。
    /// </summary>
    private void Commit(double from)
    {
        unsaved = true;
        if (from == StageSample.Settled && stage.At(now) is >= StageSample.Settled and < StageSample.Leaving) return;
        stage.Play(settings, from, now);
    }

    private void Save()
    {
        unsaved = false;
        saveFailed = !host.Save();
    }
}
