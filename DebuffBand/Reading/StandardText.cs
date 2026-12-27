using System;
using Dalamud.Game.Gui.FlyText;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.STD;

namespace DebuffBand.Reading;

/// <summary>
/// 自分に付いたデバフの、ゲーム標準の飛び出す文字を消す。
/// ゲームは、出す文字をキャラクターごとの列に入れる。その関数1つに割り込み、自分の列に入るデバフの文字だけを入れさせない。
/// 使わない設定の間は、割り込みそのものを外しておく。迷うときと、一覧を描けていないときは、標準の文字をそのまま出す。
/// </summary>
internal sealed unsafe class StandardText(IGameInteropProvider interop, IPluginLog log, DebuffLog records, Func<double> clock, Func<nint> findFunction, Func<nint> findMyQueue) : IDisposable
{
    /// <summary>一覧をこの時間描けていなければ、デバフを見落とさないよう、標準の文字に任せる。</summary>
    public const double StallMs = 500;

    private ErrorBreaker breaker = new();

    /// <summary>外したあとも、呼び出しの途中だった処理が使えるように残しておく。</summary>
    private Hook<ScreenLog.Delegates.AddScreenLogEntry>? hook;
    private bool failed;
    private double coveredMs = double.NegativeInfinity;

    /// <summary>割り込んでいるか。</summary>
    public bool Active => hook is { IsDisposed: false };

    /// <summary>頼まれているのに消せない理由。問題がなければ null。</summary>
    public string? Problem => breaker.Tripped ? "エラーが続いたため、標準の文字に戻しました。入れ直すと、もう一度試します。"
        : failed ? "今のゲームでは使えませんでした。標準の文字は、そのまま出ます。" : null;

    /// <summary>ゲームの関数の場所。見つからなければ 0。</summary>
    public static nint FindFunction() => (nint)ScreenLog.Addresses.AddScreenLogEntry.Value;

    /// <summary>自分に出る文字の列。自分がいなければ 0。</summary>
    public static nint FindMyQueue()
    {
        var control = Control.Instance();
        return control == null || control->LocalPlayer == null ? 0 : (nint)(&control->LocalPlayer->ScreenLogManager);
    }

    /// <summary>1件を消してよいか。「効果なし」など、付かなかったことを知らせる文字は残す。</summary>
    public static bool ShouldHide(int kind, bool isMyQueue, ScreenLogRelationKind target, bool covered)
        => covered && isMyQueue && target == ScreenLogRelationKind.LocalPlayer && IsDebuff(kind);

    public static bool IsDebuff(int kind) => kind is (int)FlyTextKind.Debuff or (int)FlyTextKind.DebuffFading;

    /// <summary>今のデバフの一覧を描けたときに、毎フレーム呼ぶ。</summary>
    public void Covered() => coveredMs = clock();

    /// <summary>毎フレーム呼ぶ。設定に合わせて、割り込みを入れたり外したりする。</summary>
    public void Want(bool wanted)
    {
        if (!wanted)
        {
            // 入れ直したときに、もう一度試せるようにする。
            if (failed || breaker.Tripped) (failed, breaker) = (false, new ErrorBreaker());
            hook?.Dispose();
            return;
        }

        if (breaker.Tripped)
        {
            hook?.Dispose();
            return;
        }

        if (Active || failed) return;
        try
        {
            var function = findFunction();
            if (function == 0) throw new InvalidOperationException("The game function for fly texts was not found. The game may have been updated.");
            hook = interop.HookFromAddress<ScreenLog.Delegates.AddScreenLogEntry>(function, OnEntry);
            hook.Enable();
            log.Information("Hiding the standard texts of the player's own debuffs");
        }
        catch (Exception ex)
        {
            failed = true;
            hook?.Dispose();
            log.Error(ex, "Could not hide the standard debuff texts");
        }
    }

    public void Dispose() => hook?.Dispose();

    private void OnEntry(StdDeque<ScreenLogEntry>* queue, ScreenLogEntry* entry)
    {
        var hide = false;
        try
        {
            // 途中で何か起きたら、hide は false のままなので標準の文字が出る。
            if (entry != null && IsDebuff(entry->ScreenLogKind)) hide = Decide(queue, entry);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Reading a standard debuff text failed");
            if (breaker.Report(clock())) log.Error("Errors kept happening; the standard debuff texts are back");
        }

        if (!hide) hook!.OriginalDisposeSafe(queue, entry);
    }

    private bool Decide(StdDeque<ScreenLogEntry>* queue, ScreenLogEntry* entry)
    {
        var now = clock();
        var mine = (nint)queue is not 0 and var place && place == findMyQueue();
        var hide = ShouldHide(entry->ScreenLogKind, mine, entry->TargetRelation, !breaker.Tripped && now - coveredMs <= StallMs);
        records.Add(now, entry->ScreenLogKind, (uint)entry->Value1, mine, entry->TargetRelation.ToString(), hide);
        return hide;
    }
}
