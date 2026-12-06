using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class PlannerSearch
{
    sealed partial class Search
    {
        // Reaching this limit only stops inserting into the cache. The traversal still visits every
        // promising branch, so a large inventory costs time rather than unbounded cache memory.
        const int MaxGearCacheEntries = 32768;
        List<Item>[] exactOptions;
        int[] exactParts, relevantBuckets, bucketLimits;
        int[][] remainingSkills, remainingWithJewels;
        HashSet<string>[] seenGear;
        int gearCacheEntries;

        void VerifyEquipment(List<Item>[] choices)
        {
            relevantBuckets = gems.Select(g => Bucket(g.Jewel.Weapon, g.Jewel.Level)).Distinct().OrderBy(b => b).ToArray();
            bucketLimits = relevantBuckets.Select(b => (int)Math.Min(Int32.MaxValue,
                gems.Where(g => g.Jewel.Weapon == (b >= slotLevels) && g.Jewel.Level >= b % slotLevels + 1)
                    .Sum(g => (long)g.Stock))).ToArray();

            exactOptions = new List<Item>[choices.Length];
            for (int part = 0; part < choices.Length; part++)
            {
                exactOptions[part] = ReduceChoices(choices[part]);
                if (Stop()) return;
            }
            // Fixed equipment first. A partial state near a forced slot then gets its exact contribution.
            exactParts = Enumerable.Range(0, choices.Length).OrderBy(part => exactOptions[part].Count).ToArray();
            BuildGearBounds();
            seenGear = exactParts.Select(part => new HashSet<string>()).ToArray();
            VisitGear(0, new int[goals.Count], new int[slotLevels * 2], new PlanPiece[exactParts.Length]);
        }

        // Each entry counts slots of this type at or above a useful jewel size. If all those slots
        // already fit every copy of that size or larger, any excess cannot change feasibility.
        int[] SocketCapacity(int[] slots)
        {
            var capacity = new int[relevantBuckets.Length];
            for (int i = 0; i < relevantBuckets.Length; i++)
            {
                int first = relevantBuckets[i];
                int last = first < slotLevels ? slotLevels : 2 * slotLevels;
                for (int b = first; b < last; b++) capacity[i] += slots[b];
                capacity[i] = Math.Min(capacity[i], bucketLimits[i]);
            }
            return capacity;
        }

        static bool AtLeast(int[] left, int[] right)
        {
            for (int i = 0; i < left.Length; i++) if (left[i] < right[i]) return false;
            return true;
        }

        List<Item> ReduceChoices(List<Item> options)
        {
            var result = new List<Item>();
            var capacities = new List<int[]>();
            foreach (var item in options.OrderByDescending(i => GearScore(i.Skills, i.Slots))
                .ThenByDescending(i => i.Piece == null ? 0 : i.Piece.Defense))
            {
                if (Stop()) break;
                int[] capacity = SocketCapacity(item.Slots);
                // Only the four goal criteria are being proved. The quick phase keeps alternative
                // equipment for display; a dominating piece can substitute for this one in the proof.
                bool dominated = false;
                for (int i = 0; i < result.Count; i++)
                    if (AtLeast(result[i].Skills, item.Skills) && AtLeast(capacities[i], capacity))
                    { dominated = true; break; }
                if (dominated) continue;
                for (int i = result.Count - 1; i >= 0; i--)
                    if (AtLeast(item.Skills, result[i].Skills) && AtLeast(capacity, capacities[i]))
                    { result.RemoveAt(i); capacities.RemoveAt(i); }
                result.Add(item);
                capacities.Add(capacity);
            }
            return result;
        }

        int JewelPotential(int goal, int[] slots)
        {
            int sum = 0;
            for (int b = 0; b < slots.Length; b++) sum += slots[b] * supply[goal][b];
            return sum;
        }

        void BuildGearBounds()
        {
            int parts = exactParts.Length;
            remainingSkills = new int[parts + 1][];
            remainingWithJewels = new int[parts + 1][];
            remainingSkills[parts] = new int[goals.Count];
            remainingWithJewels[parts] = new int[goals.Count];
            for (int depth = parts - 1; depth >= 0; depth--)
            {
                var skill = new int[goals.Count];
                var combined = new int[goals.Count];
                foreach (Item item in exactOptions[exactParts[depth]])
                    for (int g = 0; g < goals.Count; g++)
                    {
                        skill[g] = Math.Max(skill[g], item.Skills[g]);
                        combined[g] = Math.Max(combined[g], item.Skills[g] + JewelPotential(g, item.Slots));
                    }
                remainingSkills[depth] = AddSkills(remainingSkills[depth + 1], skill);
                remainingWithJewels[depth] = AddSkills(remainingWithJewels[depth + 1], combined);
            }
        }

        bool GearCanImprove(int depth, int[] levels, int[] slots)
        {
            var optimistic = new int[goals.Count];
            for (int g = 0; g < goals.Count; g++)
            {
                // Both relaxations are upper bounds. One ignores competition for finite stock,
                // the other ignores socket sizes. Both allow each goal to choose its own best armor.
                long sockets = (long)JewelPotential(g, slots) + remainingWithJewels[depth][g];
                long stock = (long)stockLevels[g] + remainingSkills[depth][g];
                optimistic[g] = (int)Math.Min(goalCaps[g], levels[g] + Math.Min(sockets, stock));
            }
            return CanImprove(optimistic);
        }

        void VisitGear(int depth, int[] levels, int[] slots, PlanPiece[] pieces)
        {
            if (Stop() || !GearCanImprove(depth, levels, slots)) return;
            if (depth == exactParts.Length)
            {
                var gear = new Gear { Pieces = (PlanPiece[])pieces.Clone(), Skills = levels, Slots = slots,
                    Defense = pieces.Where(p => p != null).Sum(p => p.Defense) };
                if (gems.Count == 0) Record(gear, levels, FreeSlots(gear), pinned);
                else ExactJewels(gear);
                return;
            }

            var seen = seenGear[depth];
            string key = Key(levels, SocketCapacity(slots));
            if (seen.Contains(key)) return;
            if (gearCacheEntries < MaxGearCacheEntries) { seen.Add(key); gearCacheEntries++; }
            int part = exactParts[depth];
            foreach (Item item in exactOptions[part])
            {
                if (Stop() || !CanImprove(goalCaps)) return;
                pieces[part] = item.Piece;
                int[] nextSlots = new int[slots.Length];
                for (int b = 0; b < slots.Length; b++) nextSlots[b] = slots[b] + item.Slots[b];
                VisitGear(depth + 1, AddSkills(levels, item.Skills), nextSlots, pieces);
            }
        }
    }
}
