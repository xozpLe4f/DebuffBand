using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace DebuffBand.Ui;

/// <summary>設定画面の窓。枠も背景も使わず、中身は <see cref="SettingsView"/> がすべて描く。</summary>
internal sealed class SettingsWindow : Window
{
    /// <summary>ゲームの画面が小さいときに、窓のまわりに残すすき間。</summary>
    private const float Margin = 24f;

    private readonly SettingsView view;
    private readonly UiFonts fonts;
    private readonly Func<(float ListScale, double NowMs)> moment;
    private float scale = 1f;

    /// <summary>窓の名前。### から後ろは、窓を見分けるための印なので、言語が変わっても同じにする。</summary>
    private static string Title => $"{Words.WindowTitle}###DebuffBandPanel";

    public SettingsWindow(SettingsView view, UiFonts fonts, Func<(float ListScale, double NowMs)> moment)
        : base(Title)
    {
        this.view = view;
        this.fonts = fonts;
        this.moment = moment;
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoDocking;

        // 見本が動く場所は後ろのゲーム画面を見せるので、ぼかさない。
        AllowBackgroundBlur = false;
        DisableFadeInFadeOut = true;
        Position = new Vector2(60f, 60f);
        PositionCondition = ImGuiCond.FirstUseEver;
        SizeCondition = ImGuiCond.Always;
    }

    /// <summary>設定画面の拡大率。Dalamud の拡大率に合わせ、画面に収まらないときは、収まるところまで縮める。</summary>
    public static float FitScale()
    {
        var room = ImGui.GetMainViewport().Size - new Vector2(Margin * 2f);
        var fit = MathF.Min(room.X / SettingsView.Width, room.Y / SettingsView.Height);
        return MathF.Round(Math.Clamp(MathF.Min(ImGuiHelpers.GlobalScale, fit), 0.5f, 4f), 2);
    }

    public override void PreDraw()
    {
        WindowName = Title;
        scale = FitScale();
        fonts.Use(scale);
        Size = new Vector2(SettingsView.Width, SettingsView.Height) * scale / ImGuiHelpers.GlobalScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
    }

    public override void PostDraw() => ImGui.PopStyleVar(2);

    public override void Draw()
    {
        if (!fonts.Ready) return;
        var (listScale, now) = moment();
        view.Draw(ImGui.GetWindowPos(), scale, listScale, now);
        if (view.CloseRequested) IsOpen = false;
    }

    public override void OnClose() => view.OnClose();
}
