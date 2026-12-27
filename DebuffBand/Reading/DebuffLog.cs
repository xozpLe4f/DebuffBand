using System.Globalization;
using System.IO;
using System.Text;

namespace DebuffBand.Reading;

/// <summary>
/// 不具合を調べるための記録。直近の分だけを、決まった大きさの配列に持つ。
/// キャラクターの名前と番号は残さず、付けた相手は種類だけを残す。
/// </summary>
internal sealed class DebuffLog
{
    private const int Capacity = 4000;
    private const uint NoEntity = 0xE0000000;

    private readonly Entry[] entries = new Entry[Capacity];
    private int written;

    private readonly record struct Entry(double TimeMs, string What, uint Id, string Source, float Remaining, int Param, double AgeMs);

    /// <summary>デバフに起きたこと。</summary>
    public void Add(double nowMs, in DebuffEvent change, uint myId)
        => Put(new Entry(nowMs, change.Change.ToString(), change.Id, KindOf(change.SourceId, myId), change.Remaining, change.Param, change.AgeMs));

    /// <summary>エリア移動や戦闘不能など、まわりで起きたこと。</summary>
    public void Add(double nowMs, string what) => Put(new Entry(nowMs, what, 0, string.Empty, 0f, 0, 0));

    /// <summary>ゲーム標準の文字。誰に出たかは、自分、味方、敵などの種類だけを残す。param の欄は文字の種類の番号。</summary>
    public void Add(double nowMs, int kind, uint statusId, bool isMyQueue, string target, bool hidden)
        => Put(new Entry(nowMs, hidden ? "TextHidden" : "TextKept", statusId, isMyQueue ? $"to {target}, mine" : $"to {target}", 0f, kind, 0));

    public int Save(string path, string header, DebuffBook book)
    {
        var text = new StringBuilder();
        text.AppendLine(header);
        text.AppendLine("time\twhat\tid\tname\tsource\tremaining\tparam\tmaxstacks\tpermanent\tage");
        var count = System.Math.Min(written, Capacity);
        for (var i = written - count; i < written; i++)
        {
            var entry = entries[i % Capacity];
            var info = book.Find(entry.Id);
            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.TimeMs / 1000:0.000}\t{entry.What}\t{entry.Id}\t{info?.Name}\t{entry.Source}\t{entry.Remaining:0.00}\t{entry.Param}\t{info?.MaxStacks}\t{info?.IsPermanent}\t{entry.AgeMs / 1000:0.000}"));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        return count;
    }

    private void Put(in Entry entry) => entries[written++ % Capacity] = entry;

    private static string KindOf(uint sourceId, uint myId)
    {
        if (sourceId is 0 or NoEntity) return "none";
        if (sourceId == myId) return "me";
        return (sourceId >> 24) == 0x10 ? "player" : "npc";
    }
}
