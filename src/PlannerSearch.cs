using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class PlannerSearch
{
    // These bounds apply only to the initial search for useful candidates.
    const int BeamWidth = 72;
    const int JewelBudget = 180;
    internal const int ResultLimit = 30;

    internal static List<PlanResult> Run(PlanRequest request, Func<bool> cancelled)
    {
        return RunWithProgress(request, cancelled, null);
    }

    internal static List<PlanResult> RunWithProgress(PlanRequest request, Func<bool> cancelled,
        Action<List<PlanResult>> report)
    {
        return new Search(request, cancelled).Run(report);
    }

    sealed class Item
    {
        internal PlanPiece Piece;
        internal int[] Skills, Slots;
    }

    sealed class Gear
    {
        internal PlanPiece[] Pieces;
        internal int[] Skills, Slots;
        internal int Defense;
        internal double Score;
    }

    sealed class Gem
    {
        internal PlanJewel Jewel;
        internal int[] Skills;
        internal int Stock;
    }

    sealed class Fill
    {
        internal int Gem, Slot, Level;
        internal double Gain;
    }

    sealed class Answer
    {
        internal Gear Gear;
        internal int[] Skills;
        internal Dictionary<int, int> Mounted;
        internal GoalQuality Quality;
        internal int Space;
    }

    struct GoalQuality : IComparable<GoalQuality>
    {
        internal long RequiredMissing, OptionalMissing;
        internal int RequiredHit, OptionalHit;

        public int CompareTo(GoalQuality other)
        {
            int c = RequiredMissing.CompareTo(other.RequiredMissing);
            if (c == 0) c = other.RequiredHit.CompareTo(RequiredHit);
            if (c == 0) c = OptionalMissing.CompareTo(other.OptionalMissing);
            if (c == 0) c = other.OptionalHit.CompareTo(OptionalHit);
            return c;
        }
    }

    sealed partial class Search
    {
        readonly PlanRequest request;
        readonly Func<bool> cancelled;
        readonly List<PlanGoal> goals;
        readonly int[] goalCaps;
        readonly Dictionary<int, int> pinned;
        readonly Dictionary<int, PlanJewel> byId = new Dictionary<int, PlanJewel>();
        readonly List<Gem> gems = new List<Gem>();
        readonly Dictionary<string, List<Answer>> answers = new Dictionary<string, List<Answer>>();
        int slotLevels;
        int[][] supply;
        int[] stockLevels;
        GoalQuality? best;
        Action<List<PlanResult>> reportFirstComplete;
        bool stopped;

        internal Search(PlanRequest request, Func<bool> cancelled)
        {
            this.request = request;
            this.cancelled = cancelled;
            goals = request.Goals;
            goalCaps = goals.Select(g => {
                int cap;
                return !g.IsSet && PlannerCatalog.SkillCaps.TryGetValue(g.Name, out cap) ? Math.Min(cap, g.Level) : g.Level;
            }).ToArray();
            pinned = request.Pinned ?? new Dictionary<int, int>();
        }

        bool Stop()
        {
            if (!stopped && cancelled != null) stopped = cancelled();
            return stopped;
        }

        internal List<PlanResult> Run(Action<List<PlanResult>> report)
        {
            if (Stop() || !PrepareJewels()) return new List<PlanResult>();
            var beam = new List<Gear> { new Gear {
                Pieces = new PlanPiece[7], Skills = new int[goals.Count], Slots = new int[slotLevels * 2]
            } };
            var choices = new List<Item>[7];
            for (int part = 0; part < choices.Length; part++)
            {
                var options = choices[part] = Choices(part);
                if (Stop() || options.Count == 0) return new List<PlanResult>();
                var unique = new Dictionary<string, Gear>();
                foreach (Gear prev in beam)
                {
                    if (Stop()) return new List<PlanResult>();
                    foreach (Item item in options)
                    {
                        int[] skills = AddSkills(prev.Skills, item.Skills);
                        int[] slots = new int[prev.Slots.Length];
                        for (int i = 0; i < slots.Length; i++) slots[i] = prev.Slots[i] + item.Slots[i];
                        string signature = Key(skills, slots);
                        int defense = prev.Defense + (item.Piece == null ? 0 : item.Piece.Defense);
                        Gear old;
                        if (unique.TryGetValue(signature, out old) && defense <= old.Defense) continue;
                        PlanPiece[] pieces = (PlanPiece[])prev.Pieces.Clone();
                        pieces[part] = item.Piece;
                        unique[signature] = new Gear { Skills = skills, Slots = slots, Pieces = pieces,
                            Defense = defense, Score = GearScore(skills, slots) };
                    }
                }
                beam = Trim(unique.Values);
            }
            foreach (Gear gear in beam)
            {
                if (Stop()) break;
                var slots = FreeSlots(gear);
                var mounted = new Dictionary<int, int>(pinned);
                var skipped = new bool[goals.Count];
                Fit(gear, gear.Skills, slots, mounted, gems.Select(g => g.Stock).ToArray(), skipped, JewelBudget);
            }
            if (Stop()) return Results();
            if (report != null) {
                report(Results());
                if (!best.HasValue || best.Value.RequiredMissing > 0) reportFirstComplete = report;
            }
            if (!Stop() && CanImprove(goalCaps)) VerifyEquipment(choices);
            return Results();
        }

        List<int> FreeSlots(Gear gear)
        {
            var slots = new List<int>();
            for (int part = 0; part < gear.Pieces.Length; part++)
            {
                PlanPiece item = gear.Pieces[part];
                if (item == null || item.Slots == null) continue;
                for (int s = 0; s < item.Slots.Count; s++)
                    if (item.Slots[s].Level > 0 && !pinned.ContainsKey(part * 10 + s)) slots.Add(part * 10 + s);
            }
            return slots;
        }

        bool PrepareJewels()
        {
            foreach (PlanJewel j in request.Jewels)
                if (!byId.ContainsKey(j.Id)) byId.Add(j.Id, j);
            var used = new Dictionary<int, int>();
            foreach (var pin in pinned)
            {
                PlanJewel j;
                if (pin.Key < 0 || pin.Key >= 70 || !byId.TryGetValue(pin.Value, out j)) return false;
                int n;
                used.TryGetValue(j.Id, out n);
                if (n >= j.Count) return false;
                used[j.Id] = n + 1;
            }
            slotLevels = 3;
            foreach (PlanJewel j in byId.Values)
            {
                int n;
                used.TryGetValue(j.Id, out n);
                if (n >= j.Count || j.Level < 1) continue;
                var skills = new int[goals.Count];
                for (int i = 0; i < goals.Count; i++)
                    if (!goals[i].IsSet) skills[i] = Math.Min(goalCaps[i], Value(j.Skills, goals[i].Name));
                if (!skills.Any(v => v > 0)) continue;
                gems.Add(new Gem { Jewel = j, Skills = skills, Stock = j.Count - n });
                slotLevels = Math.Max(slotLevels, j.Level);
            }
            // supply[goal][slot category] bounds what any one decoration can add there.
            supply = new int[goals.Count][];
            stockLevels = new int[goals.Count];
            for (int i = 0; i < goals.Count; i++)
            {
                supply[i] = new int[slotLevels * 2];
                foreach (Gem gem in gems)
                {
                    stockLevels[i] = (int)Math.Min(goals[i].Level,
                        stockLevels[i] + (long)gem.Stock * gem.Skills[i]);
                    for (int level = gem.Jewel.Level; level <= slotLevels; level++)
                    {
                        int bucket = Bucket(gem.Jewel.Weapon, level);
                        supply[i][bucket] = Math.Max(supply[i][bucket], gem.Skills[i]);
                    }
                }
            }
            return true;
        }

        int Bucket(bool weapon, int level)
        {
            return (weapon ? slotLevels : 0) + Math.Min(level, slotLevels) - 1;
        }

        List<Item> Choices(int part)
        {
            IEnumerable<PlanPiece> source;
            PlanPiece locked = request.Locked == null ? null : request.Locked[part];
            if (locked != null || part == 0) source = new[] { locked ?? request.Weapon };
            else source = request.Candidates[part];
            var unique = new Dictionary<string, Item>();
            var pins = pinned.Where(p => p.Key / 10 == part).ToList();
            foreach (PlanPiece piece in source)
            {
                if (Stop()) break;
                List<PlanSlot> slots = piece == null ? null : piece.Slots;
                if (pins.Any(p => slots == null || p.Key % 10 >= slots.Count ||
                    !PlanRules.Fits(slots[p.Key % 10], byId[p.Value]))) continue;
                int[] skills = new int[goals.Count];
                for (int i = 0; i < skills.Length; i++)
                {
                    PlanGoal goal = goals[i];
                    int level = piece == null ? 0 : Value(goal.IsSet ? piece.Sets : piece.Skills, goal.Name);
                    if (!goal.IsSet)
                        foreach (var pin in pins) level += Value(byId[pin.Value].Skills, goal.Name);
                    skills[i] = Math.Min(level, goalCaps[i]);
                }
                int[] counts = new int[slotLevels * 2];
                if (slots != null)
                    for (int s = 0; s < slots.Count; s++)
                        if (slots[s].Level > 0 && !pinned.ContainsKey(part * 10 + s))
                            counts[Bucket(slots[s].Weapon, slots[s].Level)]++;
                var item = new Item { Piece = piece, Skills = skills, Slots = counts };
                string signature = Key(skills, counts);
                Item old;
                if (!unique.TryGetValue(signature, out old) ||
                    (piece != null && (old.Piece == null || piece.Defense > old.Piece.Defense))) unique[signature] = item;
            }
            return unique.Values.ToList();
        }

        static int Value(Dictionary<string, int> values, string name)
        {
            int n;
            return values != null && values.TryGetValue(name, out n) ? n : 0;
        }

        int[] AddSkills(int[] a, int[] b)
        {
            var sum = new int[a.Length];
            for (int i = 0; i < a.Length; i++) sum[i] = (int)Math.Min(goalCaps[i], (long)a[i] + b[i]);
            return sum;
        }

        // Character keys avoid repeated decimal formatting for the small in-game levels and slot counts.
        static string Key(int[] skills, int[] slots)
        {
            char[] chars = new char[skills.Length + (slots == null ? 0 : slots.Length)];
            for (int i = 0; i < skills.Length; i++) chars[i] = (char)skills[i];
            if (slots != null)
                for (int i = 0; i < slots.Length; i++) chars[skills.Length + i] = (char)slots[i];
            return new string(chars);
        }

        double GearScore(int[] skills, int[] slots)
        {
            double score = 0;
            for (int i = 0; i < goals.Count; i++)
            {
                int possible = 0;
                for (int b = 0; b < slots.Length; b++) possible += slots[b] * supply[i][b];
                possible = Math.Min(possible, stockLevels[i]);
                double effective = skills[i] + 0.56 * Math.Min(possible, goals[i].Level - skills[i]);
                double weight = (goals[i].Required ? 5 : 1) * (goals[i].IsSet ? 1.5 : 1);
                score += weight * effective;
            }
            for (int b = 0; b < slots.Length; b++) score += slots[b] * (1 + b % slotLevels) * 0.035;
            return score;
        }

        List<Gear> Trim(IEnumerable<Gear> candidates)
        {
            List<Gear> sorted = candidates.OrderByDescending(g => g.Score).ThenByDescending(g => g.Defense).ToList();
            if (sorted.Count <= BeamWidth) return sorted;
            var keep = new List<Gear>(sorted.Take(BeamWidth / 2));
            var kept = new HashSet<Gear>(keep);
            // Keep some routes focused on individual targets (e.g. an extra set piece with fewer slots).
            for (int i = 0; i < goals.Count && keep.Count < BeamWidth; i++)
            {
                int best = sorted.Max(g => g.Skills[i]);
                if (best == 0) continue;
                int taken = 0;
                foreach (Gear g in sorted)
                {
                    if (g.Skills[i] < best || !kept.Add(g)) continue;
                    keep.Add(g);
                    if (++taken >= 3 || keep.Count == BeamWidth) break;
                }
            }
            foreach (Gear g in sorted)
            {
                if (keep.Count == BeamWidth) break;
                if (kept.Add(g)) keep.Add(g);
            }
            return keep;
        }

        static PlanSlot Slot(Gear gear, int key)
        {
            return gear.Pieces[key / 10].Slots[key % 10];
        }

        void Fit(Gear gear, int[] levels, List<int> free, Dictionary<int, int> mounted,
            int[] stocks, bool[] skipped, int budget)
        {
            if (Stop()) return;
            if (free.Count == 0)
            {
                Record(gear, levels, free, mounted);
                return;
            }
            var fills = new List<Fill>();
            int[] options = new int[goals.Count];
            var equivalent = new HashSet<string>();
            for (int j = 0; j < gems.Count; j++)
            {
                Gem gem = gems[j];
                if (stocks[j] == 0) continue;
                double gain = 0;
                for (int i = 0; i < levels.Length; i++)
                    if (!skipped[i]) gain += (goals[i].Required ? 5 : 1) * Math.Min(goals[i].Level - levels[i], gem.Skills[i]);
                if (gain == 0) continue;
                int position = -1;
                int smallest = Int32.MaxValue;
                for (int k = 0; k < free.Count; k++)
                {
                    PlanSlot s = Slot(gear, free[k]);
                    if (s.Level < smallest && PlanRules.Fits(s, gem.Jewel)) { position = k; smallest = s.Level; }
                }
                if (position < 0) continue;
                // For a given free slot and requested skills, interchangeable copies need one branch only.
                string signature = Key(gem.Skills, null) + (char)free[position];
                if (!equivalent.Add(signature)) continue;
                fills.Add(new Fill { Gem = j, Slot = position, Level = smallest, Gain = gain });
                for (int i = 0; i < levels.Length; i++)
                    if (!skipped[i] && levels[i] < goals[i].Level && gem.Skills[i] > 0) options[i]++;
            }
            int target = -1;
            for (int i = 0; i < goals.Count; i++)
                if (options[i] > 0 && (target < 0 || (goals[i].Required && !goals[target].Required) ||
                    (goals[i].Required == goals[target].Required && options[i] < options[target]))) target = i;
            if (target < 0)
            {
                Record(gear, levels, free, mounted);
                return;
            }
            var branches = fills.Where(f => gems[f.Gem].Skills[target] > 0)
                .OrderByDescending(f => f.Gain).ThenBy(f => f.Level).ThenByDescending(f => gems[f.Gem].Jewel.Level)
                .ThenBy(f => gems[f.Gem].Jewel.Id).Take(5).ToList();
            // Give the first placement enough depth for a full build. Reserve a budget for tradeoffs.
            // At the end of a branch budget, finish its best path greedily. Stopping here
            // would silently limit the number of jewels a valid endgame build can use.
            int remainder = Math.Max(1, budget - 1);
            bool canSkip = false;
            for (int i = 0; i < options.Length; i++) if (i != target && options[i] > 0) canSkip = true;
            int skipBudget = canSkip && remainder >= 6 ? Math.Max(2, remainder / 5) : 0;
            remainder -= skipBudget;
            for (int b = 0; b < branches.Count && remainder > 0; b++)
            {
                Fill branch = branches[b];
                int childBudget = b == branches.Count - 1 ? remainder : Math.Max(1, (remainder + 1) / 2);
                int key = free[branch.Slot];
                free.RemoveAt(branch.Slot);
                Gem gem = gems[branch.Gem];
                mounted.Add(key, gem.Jewel.Id);
                stocks[branch.Gem]--;
                Fit(gear, AddSkills(levels, gem.Skills), free, mounted, stocks, skipped, childBudget);
                stocks[branch.Gem]++;
                mounted.Remove(key);
                free.Insert(branch.Slot, key);
                if (stopped) return;
                remainder -= childBudget;
            }
            if (skipBudget > 0)
            {
                skipped[target] = true;
                Fit(gear, levels, free, mounted, stocks, skipped, skipBudget);
                skipped[target] = false;
            }
        }

        GoalQuality Quality(int[] levels)
        {
            var rank = new GoalQuality();
            for (int i = 0; i < goals.Count; i++)
            {
                int missing = goals[i].Level - Math.Min(goalCaps[i], levels[i]);
                if (goals[i].Required) { rank.RequiredMissing += missing; if (missing == 0) rank.RequiredHit++; }
                else { rank.OptionalMissing += missing; if (missing == 0) rank.OptionalHit++; }
            }
            return rank;
        }

        bool CanImprove(int[] optimisticLevels)
        {
            return !best.HasValue || Quality(optimisticLevels).CompareTo(best.Value) < 0;
        }

        void Record(Gear gear, int[] levels, List<int> free, Dictionary<int, int> mounted)
        {
            var a = new Answer { Gear = gear, Skills = levels, Quality = Quality(levels) };
            if (!best.HasValue || a.Quality.CompareTo(best.Value) < 0) best = a.Quality;
            foreach (int k in free) a.Space += Slot(gear, k).Level;
            string key = Key(levels, null);
            List<Answer> group;
            if (!answers.TryGetValue(key, out group)) answers.Add(key, group = new List<Answer>());
            int existing = group.FindIndex(v => v.Gear == gear || v.Gear.Pieces.SequenceEqual(gear.Pieces));
            if (existing >= 0)
            {
                if (Compare(group[existing], a) <= 0) return;
                group.RemoveAt(existing);
            }
            if (group.Count == ResultLimit && Compare(group[group.Count - 1], a) <= 0) return;
            a.Mounted = new Dictionary<int, int>(mounted);
            group.Add(a);
            group.Sort(Compare);
            if (group.Count > ResultLimit) group.RemoveAt(ResultLimit);
            if (reportFirstComplete != null && a.Quality.RequiredMissing == 0) {
                reportFirstComplete(Results());
                reportFirstComplete = null;
            }
        }

        static int Compare(Answer a, Answer b)
        {
            int c = a.Quality.CompareTo(b.Quality);
            if (c == 0) c = b.Space.CompareTo(a.Space);
            if (c == 0) c = b.Gear.Defense.CompareTo(a.Gear.Defense);
            return c;
        }

        static bool Dominates(Answer a, Answer b)
        {
            for (int i = 0; i < a.Skills.Length; i++) if (a.Skills[i] < b.Skills[i]) return false;
            return true;
        }

        List<PlanResult> Results()
        {
            var groups = answers.Values.Select(g => g[0]).ToList();
            groups.Sort(Compare);
            var selected = new List<Answer>();
            bool hasComplete = groups.Any(g => g.Quality.RequiredMissing == 0);
            foreach (Answer a in groups)
            {
                if (hasComplete && a.Quality.RequiredMissing > 0) break;
                if (selected.Any(b => Dominates(b, a))) continue;
                selected.Add(a);
                if (selected.Count == ResultLimit) break;
            }
            if (selected.Count < ResultLimit)
            {
                var alternatives = selected.SelectMany(a => answers[Key(a.Skills, null)].Skip(1)).ToList();
                alternatives.Sort(Compare);
                selected.AddRange(alternatives.Take(ResultLimit - selected.Count));
            }
            selected.Sort(Compare);
            return selected.Select(a => PlanRules.Create(a.Gear.Pieces, a.Mounted, request.Jewels, goals)).ToList();
        }
    }
}
