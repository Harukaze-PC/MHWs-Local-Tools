using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

internal static class PlannerBuildText
{
    static readonly string[] Parts = { "武器", "头部", "胸部", "腕部", "腰部", "腿部", "护石" };

    static string Skills(Dictionary<string, int> values)
    {
        return String.Join("、", values.OrderByDescending(p => p.Value).ThenBy(p => p.Key)
            .Select(p => p.Key + " Lv" + p.Value));
    }

    internal static string SetCount(string name, int count)
    {
        int[] thresholds;
        int active = PlannerCatalog.SetThresholds.TryGetValue(name, out thresholds) ?
            thresholds.Where(n => n <= count).DefaultIfEmpty(0).Max() : 0;
        return count + " 件" + (active == 0 ? "（未触发）" : "（已触发 " + active + " 件档）");
    }

    internal static string EquipmentName(PlanPiece piece)
    {
        if (piece == null) return "空";
        return piece.Name + (PlannerCatalog.IsTranscended(piece) ? "（极限强化满级）" : "");
    }

    internal static string Describe(PlanResult result, IEnumerable<PlanJewel> jewels, PlanPiece[] locks = null)
    {
        var lookup = jewels.ToDictionary(j => j.Id);
        var text = new StringBuilder();
        text.AppendLine("装备与镶嵌    防具防御 " + result.Defense);
        for (int part = 0; part < result.Pieces.Length; part++)
        {
            var piece = result.Pieces[part];
            text.Append(Parts[part] + "  " + EquipmentName(piece));
            if (piece != null)
            {
                if (part == 0 && !String.IsNullOrWhiteSpace(piece.WeaponType)) text.Append("（" + piece.WeaponType + "）");
                if (locks != null && locks[part] != null && locks[part].Key == piece.Key) text.Append(" [锁]");
                var innate = new List<string>();
                if (piece.Skills.Count > 0) innate.Add(Skills(piece.Skills));
                innate.AddRange(piece.Sets.Select(p => p.Key + " ×" + p.Value));
                if (innate.Count > 0) text.Append("  ·  " + String.Join("、", innate));
            }
            text.AppendLine();
            if (piece == null || piece.Slots.Count == 0) continue;
            var slots = new List<string>();
            for (int i = 0; i < piece.Slots.Count; i++)
            {
                int id;
                string decoration = "空";
                if (result.Mounted.TryGetValue(part * 10 + i, out id))
                {
                    var jewel = lookup[id];
                    decoration = jewel.Name + (jewel.Skills.Count == 0 ? "" : "（" + Skills(jewel.Skills) + "）");
                }
                var slot = piece.Slots[i];
                slots.Add((slot.Weapon ? "武" : "防") + slot.Level + " " + decoration);
            }
            text.AppendLine("    " + String.Join("   /   ", slots));
        }
        text.AppendLine();
        text.AppendLine("实际技能  " + (result.Skills.Count == 0 ? "无" : Skills(result.Skills)));
        if (result.Sets.Count > 0)
            text.AppendLine("系列 / 组合  " + String.Join("、", result.Sets.OrderByDescending(p => p.Value).ThenBy(p => p.Key)
                .Select(p => p.Key + " " + SetCount(p.Key, p.Value))));
        return text.ToString().TrimEnd();
    }
}
