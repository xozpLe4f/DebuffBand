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

    /// <summary>プラグインの言語を変える。保存はしない。</summary>
    void UseLanguage(UiLanguage language);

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

    private enum Page
    {
        Design,
        Content,
        Place,
        Hide,
    }

    /// <summary>選ぶ絵の並び。左上から右へ、下の段へと続く。</summary>
    private static readonly BandDesign[] Designs = [BandDesign.Line, BandDesign.Plate, BandDesign.Star, BandDesign.Gear];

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
        ui.Accent = Theme.Pick;

        DrawHead();
        DrawSide();
        ui.Fill(0f, Head - 1f, Width, 1f, Theme.Line);
        ui.Fill(Side - 1f, Head, 1f, Height - Head, Theme.Line);
        if (page != Page.Hide) DrawStage(listScale);
        var top = page == Page.Hide ? Head : Top;
        ui.Fill(Side, top, Main, Height - top, Theme.Surface, Theme.WindowCorner, ImDrawFlags.RoundCornersBottomRight);
        switch (page)
        {
            case Page.Design: DrawDesigns(); break;
            case Page.Content: DrawContent(); break;
            case Page.Place: DrawPlace(); break;
            default: DrawHide(); break;
        }

        ui.Frame(0f, 0f, Width, Height, Theme.Line, Theme.WindowCorner, 1f);
        if (unsaved && !ImGui.IsAnyItemActive()) Save();
    }

    // ------------------------------------------------------------------
    // 枠
    // ------------------------------------------------------------------

    private void DrawHead()
    {
        var label = Words.ShowDebuffs;
        ui.Fill(0f, 0f, Width, Head, Theme.Side, Theme.WindowCorner, ImDrawFlags.RoundCornersTop);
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
        if (hovered) ui.Fill(close, 11f, 34f, 34f, Theme.Hover, Theme.Corner);
        var cross = hovered ? Theme.Text : Theme.Sub;
        ui.Stroke(close + 12f, 23f, close + 22f, 33f, cross, 2f);
        ui.Stroke(close + 22f, 23f, close + 12f, 33f, cross, 2f);

        // 伝えるべき問題があるときだけ、上の空いているところに出す。
        var problem = host.Problem ?? (saveFailed ? Words.SaveFailed : null);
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
        ui.Fill(0f, Head, Side, Height - Head, Theme.Side, Theme.WindowCorner, ImDrawFlags.RoundCornersBottomLeft);
        foreach (var target in Enum.GetValues<Page>())
        {
            var i = (int)target;
            var top = 64f + (i * 46f);
            var here = target == page;
            var pressed = ui.Press($"page.{i}", 12f, top, 160f, 42f, out var hovered);
            if (here) ui.Fill(0f, top, Side, 42f, Theme.Raise);
            ui.Text(24f, top + 21f, NameOf(target), here || hovered ? Theme.Text : Theme.Sub);
            if (!pressed || here) continue;
            page = target;
            overRows = false;
            stage.Play(settings, 0, now);
        }

        // どのページを開いていても見えるところに置き、読めない言語になっていても切り替えられるようにする。
        ui.Text(24f, 506f, Words.LanguageLabel, Theme.Sub, UiFont.Small);
        if (ui.Choose("language", Words.LanguageNames, 12f, 522f, 160f, Words.English ? 1 : 0, Words.LanguageNames.Length, 30f, UiFont.Small) is { } language)
        {
            host.UseLanguage(UiLanguage.Japanese + language);
            unsaved = true;
        }

        ui.Text(24f, 586f, Words.TryOnScreen, Theme.Sub, UiFont.Small);
        if (ui.Button("try", host.Testing ? Words.StopSample : Words.ShowSample, 12f, 604f, 160f)) host.Testing = !host.Testing;
        ui.Text(24f, Foot + 2f, Words.Version(host.Version), Theme.Sub, UiFont.Small);
    }

    private static string NameOf(Page page) => page switch
    {
        Page.Design => Words.DesignPage,
        Page.Content => Words.ContentPage,
        Page.Place => Words.PlacePage,
        _ => Words.HidePage,
    };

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
            ui.Text(Side + 14f, Top - 14f, Words.ShrunkSample(factor * 100f), Theme.Sub, UiFont.Small);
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
            var design = Designs[i];
            var (row, column) = Math.DivRem(i, 2);
            var (left, top) = (Left + (column * (width + gap)), Top + 20f + (row * (height + gap)));
            var here = settings.Design == design;
            var pressed = ui.Press($"design.{i}", left, top, width, height, out var hovered);
            ui.Fill(left, top, width, height, Theme.Plate, Theme.Corner);
            ui.Fill(left, top, width, picture, Theme.Sky, Theme.Corner, ImDrawFlags.RoundCornersTop);
            if (here) ui.Fill(left, top + picture, width, height - picture, ui.Accent, Theme.Corner, ImDrawFlags.RoundCornersBottom);
            ui.List.PushClipRect(ui.At(left, top), ui.At(left + width, top + picture), true);
            mini.Draw(ui.List, ui.At(left + (width / 2f), top + (picture / 2f)), MiniScale * ui.Scale, new BandLook(design, 1, true, false, 1, 1, 1f), cardRow, now);
            ui.List.PopClipRect();
            ui.Text(left + 16f, top + picture + 24f, Words.NameOf(design), here ? Theme.Ink : Theme.Text);
            ui.Text(left + 16f, top + picture + 48f, Words.NoteOf(design), here ? Theme.PickSub : Theme.Sub, UiFont.Small);
            ui.Frame(left, top, width, height, here ? ui.Accent : hovered ? Theme.Hover : Theme.Line, Theme.Corner, 1f);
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
        if (ui.Switch("effect", Words.EffectText, Left, Top + 32f, settings.Effect))
        {
            settings.Effect = !settings.Effect;
            Commit(StageSample.Settled);
        }

        ui.Enabled = settings.Effect;
        ui.Text(Left, Top + 72f, Words.LineLimit, Theme.Sub, UiFont.Small);
        if (Choose("lines", Words.LineNames, Left, Top + 88f, settings.Lines - 1) is { } lines)
        {
            settings.Lines = lines + 1;
            Commit(StageSample.Settled);
        }

        ui.Enabled = true;
        if (ui.Switch("time", Words.TimeNumber, Left, Top + 161f, settings.Time))
        {
            settings.Time = !settings.Time;
            Commit(StageSample.Settled);
        }

        ui.Paragraph(Left, Top + 200f, Column, Words.TimeNumberNote, Theme.Sub, 21f);

        if (ui.Switch("standard", Words.HideStandard, Left, Top + 268f, settings.HideStandard))
        {
            settings.HideStandard = !settings.HideStandard;
            unsaved = true;
        }

        var problem = settings.HideStandard ? host.StandardProblem : null;
        ui.Paragraph(Left, Top + 307f, Column, problem ?? Words.HideStandardNote, problem is null ? Theme.Sub : Theme.Warn, 21f);

        ui.Text(Second, Top + 30f, Words.HoldLabel, Theme.Sub, UiFont.Small);
        if (Choose("hold", Words.HoldNames, Second, Top + 46f, settings.Hold ? 1 : 0) is { } hold)
        {
            settings.Hold = hold == 1;
            Commit(0);
        }

        ui.Enabled = settings.Hold;
        Slide("seconds", Words.HoldSeconds, Second, Top + 110f, settings.Seconds, Settings.MinSeconds, Settings.MaxSeconds, Words.Seconds(settings.Seconds), value => settings.Seconds = value);
        ui.Paragraph(Second, Top + 170f, Column, Words.HoldNote, Theme.Sub, 21f);
        ui.Enabled = true;

        Slide("limit", Words.DebuffLimit, Second, Top + 236f, settings.Limit, Settings.MinLimit, Settings.MaxLimit, Words.Debuffs(settings.Limit), value => settings.Limit = value, from: StageSample.Settled);
        ui.Paragraph(Second, Top + 296f, Column, Words.DebuffLimitNote, Theme.Sub, 21f);

        ui.Text(Left, Foot, Words.NotShownIn, Theme.Sub, UiFont.Small);
        if (!ResetLink()) return;
        settings.ResetContent();
        Commit(0);
    }

    // ------------------------------------------------------------------
    // 位置と動き
    // ------------------------------------------------------------------

    private void DrawPlace()
    {
        ui.Text(Left, Top + 32f, Words.PlaceHeading, Theme.Text, UiFont.Heading);
        if (ui.Button("place", Words.PlaceOnScreen, Left, Top + 62f, 176f)) host.StartPlacing();
        ui.Text(Left + 192f, Top + 80f, Words.PlaceAt(settings.X * 100f, settings.Y * 100f), Theme.Sub, UiFont.Small);

        var size = sizeDraft ?? settings.Size;
        if (ui.Slider("size", Words.Size, Left, Top + 126f, Column, ref size, Settings.MinSize, Settings.MaxSize, Settings.SizeStep, Words.Percent(size), out var released)) sizeDraft = size;
        if (released && sizeDraft is { } chosen)
        {
            settings.Size = (int)MathF.Round(chosen);
            sizeDraft = null;
            Commit(StageSample.Settled);
        }

        ui.Text(Left, Top + 187f, Words.Align, Theme.Sub, UiFont.Small);
        if (Choose("align", Words.AlignNames, Left, Top + 203f, settings.Align == RowAlign.Center ? 1 : 0) is { } align)
        {
            settings.Align = align == 1 ? RowAlign.Center : RowAlign.Left;
            Commit(StageSample.Settled);
        }

        ui.Text(Second, Top + 32f, Words.MotionHeading, Theme.Text, UiFont.Heading);
        ui.Text(Second, Top + 73f, Words.From, Theme.Sub, UiFont.Small);
        if (Choose("from", Words.FromNames, Second, Top + 89f, settings.From == DebuffBand.Side.Right ? 1 : 0) is { } from)
        {
            settings.From = from == 1 ? DebuffBand.Side.Right : DebuffBand.Side.Left;
            Commit(0);
        }

        ui.Text(Second, Top + 154f, Words.To, Theme.Sub, UiFont.Small);
        if (Choose("to", Words.ToNames, Second, Top + 170f, settings.To == DebuffBand.Side.Right ? 1 : 0) is { } to)
        {
            settings.To = to == 1 ? DebuffBand.Side.Right : DebuffBand.Side.Left;
            Commit(StageSample.Leaving);
        }

        Slide("speed", Words.Speed, Second, Top + 234f, settings.Speed, Settings.MinSpeed, Settings.MaxSpeed, Words.Percent(settings.Speed), value => settings.Speed = value, Settings.SpeedStep);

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
        ui.Text(Left, 86f, Words.HidePage, Theme.Text, UiFont.Heading);
        ui.Text(Left, 112f, Words.HideNote, Theme.Sub, UiFont.Small);
        if (!overRows)
        {
            kinds.Clear();
            kinds.AddRange(settings.Recent.Concat(settings.Hidden.Except(settings.Recent)));
        }

        if (kinds.Count == 0) ui.Text(Left, first + 40f, Words.HideEmpty, Theme.Sub);
        if (shortenedFor != ui.Scale)
        {
            shortened.Clear();
            shortenedFor = ui.Scale;
        }

        // 多いときに中だけを動かせるよう、小さな窓の中に描き、終わったら元の画面に戻す。
        var (home, scale) = (ui.At(0f, 0f), ui.Scale);
        var overflow = kinds.Count * height > last - first;
        PushScrollStyle(scale);
        ImGui.SetCursorScreenPos(ui.At(Left, first));
        if (ImGui.BeginChild("hide.rows", ui.At(Right, last) - ui.At(Left, first), false, ImGuiWindowFlags.NoBackground))
        {
            overRows = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
            var scroll = ImGui.GetScrollY();
            ui.Begin(home - new Vector2(0f, scroll), scale);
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
        ui.Accent = Theme.Pick;

        var count = settings.Hidden.Count;
        ui.Text(Left, Foot, Words.HiddenCount(count), Theme.Sub, UiFont.Small);
        ui.Enabled = count > 0;
        if (ui.Link("show.all", Words.ShowAll, Right, Foot, right: true))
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

        // 隠したものだけを目立たせる。
        ui.Accent = hidden ? Theme.Pick : Theme.Usual;
        if (ui.Choose($"hide.{kind}", Words.HideNames, right - choice, top + 15f, choice, hidden ? 1 : 0, 2, 30f, UiFont.Small) is not { } chosen) return;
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
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, Theme.Corner * scale);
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

    private bool ResetLink() => ui.Link("reset", Words.ResetPage, Right, Foot, right: true);

    private void Slide(string id, string label, float x, float y, int current, int min, int max, string shown, Action<int> set, int step = 1, double from = 0)
    {
        var value = (float)current;
        if (!ui.Slider(id, label, x, y, Column, ref value, min, max, step, shown, out _)) return;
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
