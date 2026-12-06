using System;
using System.Collections.Generic;
using System.Linq;

// Compare the normal search entry point with every legal gear and socket choice on small inventories.
internal static class PlannerAccuracyAudit
{
    static readonly string[] Skills = { "跑者", "体术", "击晕术", "恶臭耐性" };

    static int Compare(int[] a, int[] b)
    {
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        return 0;
    }

    static int[] Grade(PlanRequest plan, PlanResult result)
    {
        var score = new int[4];
        foreach (var g in plan.Goals)
        {
            int deficit = Math.Max(0, g.Level - PlanRules.Actual(result, g));
            int offset = g.Required ? 0 : 2;
            score[offset] += deficit;
            if (deficit > 0) score[offset + 1]++;
        }
        return score;
    }

    sealed class Exhaustive
    {
        readonly PlanRequest plan;
        readonly PlanPiece[] pieces = new PlanPiece[7];
        readonly Dictionary<int, int> mounted = new Dictionary<int, int>();
        readonly int[] stock;
        internal int[] Best;

        internal Exhaustive(PlanRequest plan)
        {
            this.plan = plan;
            stock = plan.Jewels.Select(j => j.Count).ToArray();
            ChoosePart(0);
        }

        void ChoosePart(int part)
        {
            if (part == pieces.Length) { Fill(0, 0); return; }
            if (part == 0 || plan.Locked[part] != null) {
                pieces[part] = plan.Locked[part] ?? plan.Weapon;
                ChoosePart(part + 1);
                return;
            }
            foreach (var candidate in plan.Candidates[part]) {
                pieces[part] = candidate;
                ChoosePart(part + 1);
            }
        }

        void Fill(int part, int index)
        {
            if (part == pieces.Length) {
                if (!plan.Pinned.All(p => mounted.ContainsKey(p.Key) && mounted[p.Key] == p.Value)) return;
                var grade = Grade(plan, PlanRules.Create(pieces, mounted, plan.Jewels, plan.Goals));
                if (Best == null || Compare(grade, Best) < 0) Best = grade;
                return;
            }
            if (index == pieces[part].Slots.Count) { Fill(part + 1, 0); return; }
            int address = part * 10 + index;
            int pin;
            bool fixedJewel = plan.Pinned.TryGetValue(address, out pin);
            if (!fixedJewel) Fill(part, index + 1);
            var slot = pieces[part].Slots[index];
            for (int j = 0; j < stock.Length; j++) {
                var jewel = plan.Jewels[j];
                if (stock[j] == 0 || (fixedJewel && jewel.Id != pin) ||
                    slot.Weapon != jewel.Weapon || slot.Level < jewel.Level) continue;
                mounted[address] = jewel.Id;
                stock[j]--;
                Fill(part, index + 1);
                stock[j]++;
                mounted.Remove(address);
            }
        }
    }

    static PlanRequest Mixed(int seed)
    {
        var random = new Random(seed);
        var plan = new PlanRequest { Weapon = PlanRules.Empty(0) };
        plan.Weapon.Slots.Add(new PlanSlot { Weapon = true, Level = 2 });
        for (int part = 1; part <= 6; part++)
        {
            for (int choice = 0; choice < (part <= 2 || part == 6 ? 3 : 1); choice++)
            {
                var piece = new PlanPiece { Key = part + "/" + choice, Part = part };
                if (part <= 2 || part == 6) {
                    piece.Skills[Skills[random.Next(Skills.Length)]] = random.Next(3);
                    if (part != 6 && random.Next(2) == 0) piece.Sets["测试套装"] = 1;
                    piece.Slots.Add(new PlanSlot { Weapon = part == 6 && choice == 1, Level = 1 + random.Next(3) });
                }
                plan.Candidates[part].Add(piece);
            }
        }
        if (seed % 3 == 0) plan.Locked[2] = plan.Candidates[2][1];
        for (int id = 0; id < 6; id++) {
            var jewel = new PlanJewel { Id = id, Count = random.Next(3), Level = 1 + random.Next(3), Weapon = id < 3 };
            jewel.Skills[Skills[random.Next(Skills.Length)]] = 1 + random.Next(2);
            if (id % 2 == 0) jewel.Skills[Skills[random.Next(Skills.Length)]] = 1;
            plan.Jewels.Add(jewel);
        }
        if (seed % 4 == 0) plan.Pinned[10] = 3;
        foreach (var skill in Skills) plan.Goals.Add(new PlanGoal { Name = skill, Level = random.Next(1, 4), Required = random.Next(2) == 0 });
        plan.Goals.Add(new PlanGoal { Name = "测试套装", IsSet = true, Required = true, Level = 1 + random.Next(2) });
        return plan;
    }

    static void CheckSmallInventories()
    {
        for (int seed = 0; seed < 100; seed++) {
            var plan = Mixed(seed);
            var oracle = new Exhaustive(plan);
            for (int order = 0; order < 2; order++) {
                var found = PlannerSearch.Run(plan, () => false);
                if ((oracle.Best == null) != (found.Count == 0) ||
                    (found.Count > 0 && Compare(oracle.Best, Grade(plan, found[0])) != 0))
                    throw new Exception("Incorrect optimum in mixed inventory " + seed + ", order " + order);
                foreach (var result in found)
                    if (plan.Pinned.Any(p => !result.Mounted.ContainsKey(p.Key) || result.Mounted[p.Key] != p.Value) ||
                        plan.Locked.Any(p => p != null && result.Pieces[p.Part] != p) ||
                        result.Mounted.GroupBy(p => p.Value).Any(g => g.Count() > plan.Jewels.Single(j => j.Id == g.Key).Count))
                        throw new Exception("Illegal equipment, stock or socket in mixed inventory " + seed);
                plan.Goals.Reverse();
            }
        }
    }

    static void CheckReportedMiss()
    {
        foreach (bool upgraded in new[] { true, false }) {
            var plan = PlanRules.MakeRequest(null, null, upgraded);
            plan.Goals.Add(new PlanGoal { Name = "荣光盛赞", IsSet = true, Required = true, Level = 3 });
            plan.Goals.Add(new PlanGoal { Name = "跑者", Required = true, Level = 3 });
            plan.Goals.Add(new PlanGoal { Name = "恶臭耐性", Required = true, Level = 1 });
            foreach (bool reverse in new[] { false, true }) {
                if (reverse) plan.Goals.Reverse();
                var found = PlannerSearch.Run(plan, () => false);
                if (!found.Any() || found.Any(r => !r.Complete))
                    throw new Exception("Missed the known three-goal armor set");
            }
            // In this order the quick pass historically misses this combination. If it still
            // needs verification, a newly discovered complete set must reach the preview too.
            plan.Goals.Reverse();
            bool displayedComplete = false;
            PlannerSearch.RunWithProgress(plan, () => false,
                partial => displayedComplete |= partial.Any(r => r.Complete));
            if (!displayedComplete) throw new Exception("The completed set never reached the preview");
            List<PlanResult> first = null;
            bool cancelled = false;
            var retained = PlannerSearch.RunWithProgress(plan, () => cancelled,
                partial => { first = partial; cancelled = true; });
            if (first == null || first.Count == 0 || retained.Count == 0 ||
                Compare(Grade(plan, retained[0]), Grade(plan, first[0])) > 0)
                throw new Exception("Stopping after the first results discarded a known build");
        }
    }

    static int Main()
    {
        CheckSmallInventories();
        CheckReportedMiss();
        Console.WriteLine("100 mixed inventories matched exhaustive search in both target orders. Catalog and cancellation regressions passed.");
        return 0;
    }
}
