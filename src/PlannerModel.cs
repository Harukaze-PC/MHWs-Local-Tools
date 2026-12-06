using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class PlanPiece
{
    internal string Key, Name, WeaponType;
    internal int Part, Defense;
    internal Dictionary<string, int> Skills = new Dictionary<string, int>();
    internal Dictionary<string, int> Sets = new Dictionary<string, int>();
    internal List<PlanSlot> Slots = new List<PlanSlot>();
    public override string ToString() { return Name; }
}

internal sealed class PlanSlot
{
    internal int Level;
    internal bool Weapon;
}

internal sealed class PlanJewel
{
    internal int Id, Count, Level;
    internal bool Weapon;
    internal string Name;
    internal Dictionary<string, int> Skills = new Dictionary<string, int>();
    public override string ToString() { return Name; }
}

internal sealed class PlanGoal
{
    internal string Name;
    internal int Level;
    internal bool Required, IsSet;
}

internal sealed class PlanRequest
{
    internal PlanPiece Weapon;
    internal List<PlanPiece>[] Candidates = Enumerable.Range(0, 7).Select(i => new List<PlanPiece>()).ToArray();
    internal PlanPiece[] Locked = new PlanPiece[7];
    internal List<PlanJewel> Jewels = new List<PlanJewel>();
    internal List<PlanGoal> Goals = new List<PlanGoal>();
    // Socket addresses use part * 10 + the zero-based position on that part.
    internal Dictionary<int, int> Pinned = new Dictionary<int, int>();
}

internal sealed class PlanResult
{
    internal PlanPiece[] Pieces;
    internal Dictionary<int, int> Mounted;
    internal Dictionary<string, int> Skills, Sets;
    internal int Defense;
    internal bool Complete;
}

internal static class PlanRules
{
    internal static PlanPiece Empty(int part)
    {
        return new PlanPiece { Key = "empty:" + part, Part = part,
            Name = part == 0 ? "未指定武器" : (part == 6 ? "无护石" : "空") };
    }

    static void Add(Dictionary<string, int> values, string name, int amount)
    {
        if (string.IsNullOrWhiteSpace(name) || amount <= 0) return;
        int previous;
        values.TryGetValue(name, out previous);
        values[name] = previous + amount;
    }

    static Dictionary<string, int> SkillLevels(IEnumerable<Skill> skills)
    {
        var result = new Dictionary<string, int>();
        if (skills != null)
            foreach (var skill in skills)
                if (skill != null) Add(result, skill.name, skill.level);
        return result;
    }

    internal static void SetArmorUpgrade(PlanRequest request, bool transcend)
    {
        for (int part = 1; part <= 5; part++) request.Candidates[part].Clear();
        foreach (var original in PlannerCatalog.Armor)
        {
            var piece = transcend ? PlannerCatalog.Transcended(original) : original;
            request.Candidates[piece.Part].Add(piece);
            var locked = request.Locked[piece.Part];
            if (locked != null && locked.Key == piece.Key) request.Locked[piece.Part] = piece;
        }
    }

    internal static PlanRequest MakeRequest(List<Charm> charms, List<DecorationRow> decorations, bool transcend = false)
    {
        var request = new PlanRequest { Weapon = Empty(0) };
        request.Candidates[0].Add(request.Weapon);
        SetArmorUpgrade(request, transcend);
        request.Candidates[6].Add(Empty(6));
        if (charms != null)
        {
            for (int index = 0; index < charms.Count; index++)
            {
                var source = charms[index];
                if (source == null) continue;
                var piece = new PlanPiece { Key = "charm:" + index, Part = 6,
                    Name = (source.name ?? "护石") + " · " + (index + 1),
                    Skills = SkillLevels(source.skills) };
                if (source.slots != null)
                    foreach (var slot in source.slots)
                        if (slot != null && slot.level >= 1 && slot.level <= 3 &&
                            (slot.type == "weapon" || slot.type == "armor"))
                            piece.Slots.Add(new PlanSlot { Level = slot.level, Weapon = slot.type == "weapon" });
                request.Candidates[6].Add(piece);
            }
        }
        if (decorations != null)
            foreach (var row in decorations)
                if (row != null && row.totalCount > 0 && row.slot >= 1 && row.slot <= 3 &&
                    (row.kind == "weapon" || row.kind == "armor"))
                    request.Jewels.Add(new PlanJewel { Id = row.id, Count = row.totalCount,
                        Level = row.slot, Weapon = row.kind == "weapon", Name = row.name, Skills = SkillLevels(row.skills) });
        return request;
    }

    internal static bool Fits(PlanSlot slot, PlanJewel jewel)
    {
        return slot != null && jewel != null && slot.Weapon == jewel.Weapon &&
            jewel.Level >= 1 && jewel.Level <= slot.Level;
    }

    internal static void RefitJewels(PlanPiece piece, Dictionary<int, int> mounted, Dictionary<int, PlanJewel> jewels)
    {
        int first = piece.Part * 10;
        var previous = mounted.Where(p => p.Key / 10 == piece.Part)
            .OrderByDescending(p => jewels[p.Value].Level).ThenBy(p => p.Key).ToArray();
        if (previous.All(p => p.Key - first < piece.Slots.Count && Fits(piece.Slots[p.Key - first], jewels[p.Value]))) return;

        // Place larger jewels first so a smaller jewel cannot take their only compatible socket.
        foreach (var copy in previous) mounted.Remove(copy.Key);
        foreach (var copy in previous)
        {
            var jewel = jewels[copy.Value];
            var fitting = Enumerable.Range(0, piece.Slots.Count)
                .Where(i => !mounted.ContainsKey(first + i) && Fits(piece.Slots[i], jewel))
                .OrderByDescending(i => first + i == copy.Key).ThenBy(i => piece.Slots[i].Level);
            foreach (int hole in fitting)
            {
                mounted[first + hole] = jewel.Id;
                break;
            }
        }
    }

    internal static int Actual(PlanResult result, PlanGoal goal)
    {
        int value;
        return (goal.IsSet ? result.Sets : result.Skills).TryGetValue(goal.Name, out value) ? value : 0;
    }

    internal static PlanResult Create(PlanPiece[] pieces, Dictionary<int, int> mounted,
        List<PlanJewel> jewels, List<PlanGoal> goals)
    {
        var result = new PlanResult { Pieces = (PlanPiece[])pieces.Clone(), Mounted = new Dictionary<int, int>(),
            Skills = new Dictionary<string, int>(), Sets = new Dictionary<string, int>() };
        foreach (var piece in pieces)
        {
            if (piece == null) continue;
            result.Defense += piece.Defense;
            foreach (var item in piece.Skills) Add(result.Skills, item.Key, item.Value);
            foreach (var item in piece.Sets) Add(result.Sets, item.Key, item.Value);
        }
        if (mounted != null && mounted.Count > 0)
        {
            var lookup = jewels.ToDictionary(jewel => jewel.Id);
            var used = new Dictionary<int, int>();
            foreach (var pair in mounted.OrderBy(x => x.Key))
            {
                int part = pair.Key / 10, position = pair.Key % 10, count;
                PlanJewel jewel;
                if (pair.Key < 0 || part >= pieces.Length || pieces[part] == null ||
                    position >= pieces[part].Slots.Count || !lookup.TryGetValue(pair.Value, out jewel) ||
                    !Fits(pieces[part].Slots[position], jewel)) continue;
                used.TryGetValue(jewel.Id, out count);
                if (count >= jewel.Count) continue;
                used[jewel.Id] = count + 1;
                result.Mounted.Add(pair.Key, jewel.Id);
                foreach (var skill in jewel.Skills) Add(result.Skills, skill.Key, skill.Value);
            }
        }
        foreach (var skill in result.Skills.Keys.ToArray())
        {
            int cap;
            if (PlannerCatalog.SkillCaps.TryGetValue(skill, out cap)) result.Skills[skill] = Math.Min(cap, result.Skills[skill]);
        }
        result.Complete = goals == null || goals.All(g => !g.Required || Actual(result, g) >= g.Level);
        return result;
    }
}
