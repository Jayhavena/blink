using System;
using System.Collections.Generic;
using System.Linq;

internal static class Workbench
{
    internal static int NewMatches(IEnumerable<TrialItem> matches, IEnumerable<TrialItem> shown) =>
        matches.Except(shown).Count();

    internal static int FirstHit(string text, string[] words) =>
        words.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase))
            .Where(i => i >= 0).DefaultIfEmpty(-1).Min();

    internal static string Preview(string text, string[] words, int length)
    {
        int start = Math.Max(0, FirstHit(text, words) - Math.Min(length / 3, 16));
        int end = Math.Min(text.Length, start + length);
        if (start > 0 && char.IsLowSurrogate(text[start])) start--;
        if (end < text.Length && char.IsLowSurrogate(text[end])) end++;
        string slice = text[start..end].Replace('\n', ' ').Replace('\r', ' ');
        return (start == 0 ? "" : "…") + slice + (end == text.Length ? "" : "…");
    }
}
