using System;
using System.Collections.Generic;

namespace DebuffBand.Drawing;

/// <summary>日本語の文章を、決まった幅で折り返す。</summary>
internal static class LineBreaker
{
    /// <summary>行の先頭に置かない文字。前の行の終わりに、少しはみ出させて置く。</summary>
    private const string NeverFirst = "、。,.・:;!?!?)]}」』】〕〉》’”ー…ゃゅょっャュョッァィゥェォ%%";

    /// <summary>上と同じ意味の、全角の「,.:;!?)]}%」。見分けにくいので番号で書く。</summary>
    private const string NeverFirstWide = "\uFF0C\uFF0E\uFF1A\uFF1B\uFF01\uFF1F\uFF09\uFF3D\uFF5D\uFF05";

    /// <summary>はみ出させる文字の上限。これを超えたら折り返す。</summary>
    private const int MaxHanging = 2;

    public static string[] Break(string text, float width, int maxLines, Func<char, float> widthOf)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var start = 0;
            var used = 0f;
            var hanging = 0;
            for (var i = 0; i < paragraph.Length; i++)
            {
                var next = widthOf(paragraph[i]);
                if (i > start && used + next > width)
                {
                    if ((NeverFirst.Contains(paragraph[i]) || NeverFirstWide.Contains(paragraph[i])) && hanging < MaxHanging)
                    {
                        hanging++;
                    }
                    else
                    {
                        lines.Add(paragraph[start..i]);
                        start = i;
                        used = 0f;
                        hanging = 0;
                    }
                }

                used += next;
            }

            if (start < paragraph.Length) lines.Add(paragraph[start..]);
        }

        if (lines.Count <= maxLines) return [.. lines];

        // 入りきらない分は、最後の1文字を「…」に替えて示す。
        var last = lines[maxLines - 1];
        lines[maxLines - 1] = last[..Math.Max(0, last.Length - 1)] + "…";
        return [.. lines[..maxLines]];
    }
}
