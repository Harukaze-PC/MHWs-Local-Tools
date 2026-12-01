using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal static class SkillEffects
{
    sealed class Entry
    {
        public string kind { get; set; }
        public string description { get; set; }
        public Rank[] ranks { get; set; }
        internal bool IsSet { get { return kind != "skill"; } }
    }

    sealed class Rank
    {
        public int level { get; set; }
        public string name { get; set; }
        public string description { get; set; }
    }

    static readonly Dictionary<string, Entry> Entries = CharmFiles.Serializer()
        .Deserialize<Dictionary<string, Entry>>(CharmFiles.Resource("skillEffects"));
    static readonly string[] Names = Entries.Keys.OrderByDescending(n => n.Length).ToArray();
    static readonly Regex FollowingLevel = new Regex(
        @"\G[ \t　]*(?:(?:Lv\.?|×|\+)[ \t　]*(?<level>\d+)|(?<level>\d+)(?:[ \t　]*/[ \t　]*\d+)?[ \t　]*[级件])", RegexOptions.IgnoreCase);

    static string Label(Entry entry, int level)
    {
        return entry.IsSet ? level + " 件" : "Lv" + level;
    }

    static string RankText(Entry entry, Rank rank)
    {
        return Label(entry, rank.level) + "　" +
            (String.IsNullOrEmpty(rank.name) ? "" : rank.name + "　") + rank.description;
    }

    static Rank Active(Entry entry, int level)
    {
        return entry.ranks.LastOrDefault(r => r.level <= level);
    }

    internal static bool Matches(string name, string query)
    {
        if (String.IsNullOrEmpty(query)) return true;
        Entry entry;
        if (name == null || !Entries.TryGetValue(name, out entry)) return false;
        return Contains(name, query) || Contains(entry.description, query) ||
            entry.ranks.Any(r => Contains(r.name, query) || Contains(r.description, query));
    }

    static bool Contains(string text, string query)
    {
        return !String.IsNullOrEmpty(text) && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    internal static string Summary(string name, int level)
    {
        Entry entry;
        if (name == null || !Entries.TryGetValue(name, out entry)) return "";
        var rank = Active(entry, level);
        if (rank == null || rank.description == "发动技能效果") return entry.description;
        return (String.IsNullOrEmpty(rank.name) ? "" : rank.name + "　") + rank.description;
    }

    internal static string Describe(string name, int level)
    {
        Entry entry;
        if (String.IsNullOrEmpty(name) || !Entries.TryGetValue(name, out entry)) return "";
        string kind = entry.kind == "series" ? "系列技能" : (entry.kind == "group" ? "组合技能" : SkillCatalog.Kind(name));
        var lines = new List<string> { name + "　·　" + kind };
        if (!String.IsNullOrWhiteSpace(entry.description)) lines.Add(entry.description);
        Rank active = Active(entry, level);
        if (entry.IsSet && level > 0 && active == null) lines.Add(level + " 件，尚未触发");
        foreach (var rank in entry.ranks)
            lines.Add((rank == active ? "▶ " : "") + RankText(entry, rank));
        return String.Join(Environment.NewLine, lines);
    }

    // Compact text for a single contribution on a charm, decoration or piece of armor.
    internal static string AtLevel(string name, int level)
    {
        Entry entry;
        if (String.IsNullOrEmpty(name) || !Entries.TryGetValue(name, out entry)) return "";
        var rank = Active(entry, level);
        if (rank == null && entry.IsSet)
            return name + "　" + level + " 件（未触发）" + Environment.NewLine + RankText(entry, entry.ranks[0]);
        if (rank == null) return name + (String.IsNullOrWhiteSpace(entry.description) ? "" : "　" + entry.description);
        return name + "　" + RankText(entry, rank) +
            (String.IsNullOrWhiteSpace(entry.description) || rank.description == entry.description ? "" : Environment.NewLine + entry.description);
    }

    // Only match whole displayed names. This avoids treating the 防御 in 基础防御 or 攻击 in 攻击珠 as skill links.
    static bool IsIdeograph(char value) { return value >= '\u3400' && value <= '\u9fff'; }

    static int FindAt(string text, int index, string name)
    {
        int first = Math.Max(0, index - name.Length + 1);
        int stop = Math.Min(text.Length - name.Length, index);
        for (int pos = first; pos <= stop; pos++)
        {
            if (text[pos] != name[0] || String.CompareOrdinal(text, pos, name, 0, name.Length) != 0) continue;
            int end = pos + name.Length;
            if ((pos > 0 && IsIdeograph(text[pos - 1])) || (end < text.Length && IsIdeograph(text[end]))) continue;
            return pos;
        }
        return -1;
    }

    internal static string NameAt(string text, int charIndex)
    {
        if (text == null || charIndex < 0 || charIndex >= text.Length || Char.IsWhiteSpace(text[charIndex])) return null;
        foreach (string name in Names)
            if (FindAt(text, charIndex, name) >= 0) return name;
        return null;
    }

    internal static int LevelAt(string text, int charIndex, string name)
    {
        if (String.IsNullOrEmpty(name) || text == null || charIndex < 0 || charIndex >= text.Length) return 0;
        int pos = FindAt(text, charIndex, name);
        if (pos < 0) return 0;
        Match match = FollowingLevel.Match(text, pos + name.Length);
        int level;
        return match.Success && Int32.TryParse(match.Groups["level"].Value, out level) ? level : 0;
    }
}
