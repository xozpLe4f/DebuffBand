using DebuffBand.Drawing;
using DebuffBand.Reading;

namespace DebuffBand.Ui;

/// <summary>設定画面の上で、くり返し動く見本。設定を変えたら、違いの分かる場面から見せ直せる。</summary>
internal sealed class StageSample
{
    /// <summary>2つとも並んで、動きが落ち着いた場面。</summary>
    public const double Settled = 2.6;

    /// <summary>1つ目が消える少し前。</summary>
    public const double Leaving = 6.3;

    private const double StepMs = 40;

    private readonly DebuffTracker tracker = new(BandList.LeavingMs);
    private readonly SeenDebuff[] buffer = new SeenDebuff[8];
    private double startMs = double.NegativeInfinity;
    private bool one;

    /// <summary>今の場面。始めからの秒数。</summary>
    public double At(double nowMs) => (nowMs - startMs) / 1000;

    private SampleDebuffs Script => one ? SampleDebuffs.StageOne : SampleDebuffs.Stage;

    /// <summary>今の一覧と、その動きの基準になる時刻。single なら、1つだけにする。</summary>
    public (DebuffTracker Tracker, double NowMs) Rows(Settings settings, double nowMs, bool single = false)
    {
        var over = nowMs < startMs || At(nowMs) >= Script.LoopSeconds;
        if (over || single != one)
        {
            one = single;
            Play(settings, over ? 0 : At(nowMs), nowMs);
        }

        var ms = nowMs - startMs;
        BandLook.Apply(settings, tracker);
        tracker.Update(Script.At(ms / 1000, buffer), ms);
        return (tracker, ms);
    }

    /// <summary>from 秒の場面から見せ直す。そこまでの付き外れは、早送りして作る。</summary>
    public void Play(Settings settings, double from, double nowMs)
    {
        startMs = nowMs - (from * 1000);
        tracker.Clear();
        BandLook.Apply(settings, tracker);
        for (var ms = 0.0; ms < from * 1000; ms += StepMs) tracker.Update(Script.At(ms / 1000, buffer), ms);
    }
}
