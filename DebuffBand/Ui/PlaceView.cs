using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using DebuffBand.Drawing;
using DebuffBand.Reading;

namespace DebuffBand.Ui;

/// <summary>
/// 一覧の位置を、画面の上でつかんで決める。動かない見本を点線で囲み、上に「決定」などを出す。
/// finish は、終わったときに呼ぶ。
/// </summary>
internal sealed class PlaceView(Settings settings, BandList list, IUiFonts fonts, Action finish)
{
    private const string Guide = "一覧をつかんで、好きな場所へ動かしてください。";
    private const float BarHeight = 60f;
    private const float BarMargin = 28f;
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing;

    /// <summary>一覧と点線の間。</summary>
    private static readonly Vector2 Around = new(12f, 8f);

    private readonly Panel ui = new(fonts);
    private readonly DebuffTracker tracker = new(BandList.LeavingMs);
    private (float X, float Y) before;

    public bool Active { get; private set; }

    public void Start(double nowMs)
    {
        before = (settings.X, settings.Y);
        tracker.Limit = settings.Limit;
        SampleDebuffs.FillStill(tracker, nowMs);
        Active = true;
    }

    /// <summary>元の位置に戻して終わる。</summary>
    public void Cancel()
    {
        if (!Active) return;
        (settings.X, settings.Y) = before;
        End();
    }

    public void Draw(Vector2 screenPos, Vector2 screenSize, float uiScale, float listScale, double nowMs)
    {
        if (!Active) return;
        tracker.Update(SampleDebuffs.Still, nowMs);
        var anchor = screenPos + (screenSize * new Vector2(settings.X, settings.Y));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var barOnTop = true;
        if (list.Draw(ImGui.GetBackgroundDrawList(), anchor, listScale, BandLook.Of(settings), tracker.Rows, nowMs, tracker.More) is { } box)
        {
            // 窓の位置は整数に丸められるので、点線が欠けないように先にそろえる。
            var (min, max) = (Round(box.Min - (Around * uiScale)), Round(box.Max + (Around * uiScale)));
            DrawBox(min, max, screenSize, uiScale);

            // 一覧と重なるときは、案内を下へよける。
            barOnTop = min.Y > screenPos.Y + ((BarMargin + BarHeight + 12f) * uiScale);
        }

        DrawBar(screenPos, screenSize, uiScale, barOnTop);
        ImGui.PopStyleVar(3);
    }

    private void DrawBox(Vector2 min, Vector2 max, Vector2 screenSize, float uiScale)
    {
        ImGui.SetNextWindowPos(min);
        ImGui.SetNextWindowSize(max - min);
        if (ImGui.Begin("DebuffBand place box", Flags))
        {
            ui.Begin(min, uiScale);
            ui.Accent = Theme.AccentOf(settings.Design);
            ImGui.SetCursorScreenPos(min);
            ImGui.InvisibleButton("box", max - min);
            var held = ImGui.IsItemActive();
            if (held || ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) Move(ImGui.GetIO().MouseDelta, (max - min) / 2f, screenSize);
            Dashes(min, max, uiScale);
        }

        ImGui.End();
    }

    private static Vector2 Round(Vector2 at) => new(MathF.Round(at.X), MathF.Round(at.Y));

    /// <summary>点線の囲みが、画面からはみ出さないように動かす。</summary>
    private void Move(Vector2 by, Vector2 half, Vector2 screenSize)
    {
        var least = Vector2.Min(half, screenSize / 2f);
        var at = Vector2.Max(least, Vector2.Min((new Vector2(settings.X, settings.Y) * screenSize) + by, screenSize - least));
        (settings.X, settings.Y) = (at.X / screenSize.X, at.Y / screenSize.Y);
    }

    private void Dashes(Vector2 min, Vector2 max, float uiScale)
    {
        var color = ui.Pack(ui.Accent);
        var (dash, step, thick) = (8f * uiScale, 14f * uiScale, MathF.Max(1f, 2f * uiScale));
        for (var x = min.X; x < max.X; x += step)
        {
            var end = MathF.Min(max.X, x + dash);
            ui.List.AddRectFilled(new Vector2(x, min.Y), new Vector2(end, min.Y + thick), color);
            ui.List.AddRectFilled(new Vector2(x, max.Y - thick), new Vector2(end, max.Y), color);
        }

        for (var y = min.Y; y < max.Y; y += step)
        {
            var end = MathF.Min(max.Y, y + dash);
            ui.List.AddRectFilled(new Vector2(min.X, y), new Vector2(min.X + thick, end), color);
            ui.List.AddRectFilled(new Vector2(max.X - thick, y), new Vector2(max.X, end), color);
        }
    }

    private void DrawBar(Vector2 screenPos, Vector2 screenSize, float uiScale, bool onTop)
    {
        ui.Scale = uiScale;
        var text = ui.Measure(Guide, UiFont.Body);
        var width = 20f + text + 20f + 112f + 10f + 80f + 10f + 64f + 14f;
        var size = new Vector2(width, BarHeight) * uiScale;
        var place = screenPos + new Vector2((screenSize.X - size.X) / 2f, onTop ? BarMargin * uiScale : screenSize.Y - size.Y - (BarMargin * uiScale));
        ImGui.SetNextWindowPos(place);
        ImGui.SetNextWindowSize(size);
        if (ImGui.Begin("DebuffBand place bar", Flags))
        {
            ui.Begin(place, uiScale);
            ui.Accent = Theme.AccentOf(settings.Design);
            ui.Fill(0f, 0f, width, BarHeight, Theme.Side, 12f);
            ui.Text(20f, BarHeight / 2f, Guide, Theme.Text);
            var left = 20f + text + 20f;
            if (ui.Button("home", "初期の位置", left, 12f, 112f))
            {
                var initial = new Settings();
                (settings.X, settings.Y) = (initial.X, initial.Y);
            }

            if (ui.Button("cancel", "やめる", left + 122f, 12f, 80f)) Cancel();
            else if (ui.Button("done", "決定", left + 212f, 12f, 64f, strong: true)) End();
        }

        ImGui.End();
    }

    private void End()
    {
        Active = false;
        tracker.Clear();
        finish();
    }
}
