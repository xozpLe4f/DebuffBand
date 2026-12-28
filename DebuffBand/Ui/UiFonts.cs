using System;
using System.Linq;
using Dalamud;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;

namespace DebuffBand.Ui;

/// <summary>
/// 設定画面の書体の大きさ。ImGui には、文字の大きさではなく1行の高さで伝える。
/// Noto Sans CJK の1行の高さは、文字の大きさの 1.448 倍。
/// </summary>
internal static class UiFontSizes
{
    private const float NotoLine = 1.448f;

    public static float LineHeightOf(UiFont font) => NotoLine * font switch
    {
        UiFont.Small => 14f,
        UiFont.Body => 16f,
        _ => 18f,
    };
}

/// <summary>設定画面の書体を Dalamud に用意してもらう。画面を初めて開くまでは、何も作らない。</summary>
internal sealed class UiFonts(IUiBuilder builder) : IUiFonts, IDisposable
{
    /// <summary>日本語の文字に、デバフの名前と効果に出てくる全角の「-」と、フランス語の「Œ」などを足したもの。</summary>
    private static readonly ushort[] Letters = [.. GlyphRangesJapanese.GlyphRanges.TakeWhile(v => v != 0), 0x0100, 0x017F, 0xFF0D, 0xFF0D, 0];

    private IFontAtlas? atlas;
    private IFontHandle[] handles = [];
    private float scale;

    /// <summary>描き始めてよいか。用意に失敗したときも、Dalamud の書体で描けるので true。</summary>
    public bool Ready => handles.Length > 0 && handles.All(handle => handle.Available || handle.LoadException is not null);

    /// <summary>画面の拡大率に合わせる。変わったときだけ作り直し、できるまでは前の書体を使う。</summary>
    public void Use(float value)
    {
        if (scale == value) return;
        scale = value;
        if (atlas is not null)
        {
            _ = atlas.BuildFontsAsync();
            return;
        }

        atlas = builder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, false, "DebuffBand settings");
        using (atlas.SuppressAutoRebuild())
            handles = [.. Enum.GetValues<UiFont>().Select(font => atlas.NewDelegateFontHandle(step => step.OnPreBuild(kit => Add(kit, font))))];
    }

    public IDisposable Push(UiFont font) => handles[(int)font].Push();

    public void Dispose()
    {
        foreach (var handle in handles) handle.Dispose();
        handles = [];
        atlas?.Dispose();
        atlas = null;
    }

    private void Add(IFontAtlasBuildToolkitPreBuild kit, UiFont font)
        => kit.Font = kit.AddDalamudAssetFont(DalamudAsset.NotoSansCjkMedium, new SafeFontConfig { SizePx = UiFontSizes.LineHeightOf(font) * scale, GlyphRanges = Letters });
}
