using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class PlannerSearch
{
    sealed partial class Search
    {
        const int MaxJewelCacheEntries = 32768;

        sealed class JewelGroup
        {
            internal readonly List<Gem> Members = new List<Gem>();
            internal int[] Skills;
            internal int Bucket, Stock;
        }

        JewelGroup[] exactGroups;
        // After choosing the quantities of groups [0, i), only groups [i, end) remain.
        // These tables bound their stock and their best contribution per socket, separately per goal.
        int[][] remainingStock, remainingYield;

        void PrepareExactJewels()
        {
            var groups = new Dictionary<string, JewelGroup>();
            foreach (var gem in gems.OrderBy(g => g.Jewel.Id))
            {
                int bucket = Bucket(gem.Jewel.Weapon, gem.Jewel.Level);
                string key = Key(gem.Skills, new[] { bucket });
                JewelGroup group;
                if (!groups.TryGetValue(key, out group))
                    groups.Add(key, group = new JewelGroup { Skills = gem.Skills, Bucket = bucket });
                group.Members.Add(gem);
                group.Stock = (int)Math.Min(int.MaxValue, (long)group.Stock + gem.Stock);
            }
            // Choosing high-gain groups first provides an incumbent. Every quantity, including zero,
            // remains available regardless of its position in this order.
            exactGroups = groups.Values.OrderByDescending(g => g.Skills.Where((n, i) => goals[i].Required).Sum(n => (long)n))
                .ThenByDescending(g => g.Skills.Sum(n => (long)n)).ThenBy(g => g.Members[0].Jewel.Id).ToArray();
            int count = exactGroups.Length, buckets = 2 * slotLevels;
            remainingStock = new int[count + 1][];
            remainingYield = new int[count + 1][];
            remainingStock[count] = new int[goals.Count];
            remainingYield[count] = new int[goals.Count * buckets];
            for (int i = count - 1; i >= 0; i--)
            {
                var group = exactGroups[i];
                var stock = remainingStock[i] = (int[])remainingStock[i + 1].Clone();
                var gains = remainingYield[i] = (int[])remainingYield[i + 1].Clone();
                int end = group.Bucket < slotLevels ? slotLevels : buckets;
                for (int goal = 0; goal < goals.Count; goal++)
                {
                    int gain = group.Skills[goal];
                    stock[goal] = (int)Math.Min(goalCaps[goal], stock[goal] + (long)gain * group.Stock);
                    for (int b = group.Bucket; b < end; b++)
                        gains[goal * buckets + b] = Math.Max(gains[goal * buckets + b], gain);
                }
            }
        }

        void ExactJewels(Gear gear)
        {
            if (Stop()) return;
            if (exactGroups == null) PrepareExactJewels();
            var addresses = FreeSlots(gear).OrderBy(s => Slot(gear, s).Level).ThenBy(s => s).ToArray();
            var remaining = (int[])gear.Slots.Clone();
            var mounted = new Dictionary<int, int>(pinned);
            var seen = new HashSet<string>[exactGroups.Length];
            int cacheEntries = 0;
            EnumerateJewels(gear, addresses, remaining, mounted, seen, ref cacheEntries, 0, gear.Skills);
        }

        bool JewelsCanImprove(int index, int[] levels, int[] remaining)
        {
            var upper = new int[goals.Count];
            for (int g = 0; g < goals.Count; g++)
            {
                int limit = Math.Min(goalCaps[g] - levels[g], remainingStock[index][g]);
                long capacity = 0;
                for (int b = 0; b < remaining.Length && capacity < limit; b++)
                    capacity += (long)remaining[b] * remainingYield[index][g * remaining.Length + b];
                upper[g] = levels[g] + (int)Math.Min(limit, capacity);
            }
            return CanImprove(upper);
        }

        int UsefulCopies(JewelGroup group, int[] levels, int[] remaining)
        {
            int end = group.Bucket < slotLevels ? slotLevels : remaining.Length;
            int sockets = 0;
            for (int b = group.Bucket; b < end; b++) sockets += remaining[b];
            if (sockets == 0) return 0;
            int needed = 0;
            for (int g = 0; g < goals.Count; g++)
            {
                int gain = group.Skills[g];
                int missing = goalCaps[g] - levels[g];
                if (gain > 0 && missing > 0) needed = Math.Max(needed, 1 + (missing - 1) / gain);
            }
            return Math.Min(needed, Math.Min(group.Stock, sockets));
        }

        void EnumerateJewels(Gear gear, int[] addresses, int[] remaining, Dictionary<int, int> mounted,
            HashSet<string>[] seen, ref int cacheEntries, int index, int[] levels)
        {
            if (Stop()) return;
            if (CanImprove(levels))
                Record(gear, levels, addresses.Where(s => !mounted.ContainsKey(s)).ToList(), mounted);
            int copies = 0;
            while (index < exactGroups.Length &&
                (copies = UsefulCopies(exactGroups[index], levels, remaining)) == 0) index++;
            if (index == exactGroups.Length || !JewelsCanImprove(index, levels, remaining)) return;
            // Identical remaining socket counts can accept the same continuations. All unprocessed
            // groups still have their full stock on both visits; no inventory history is needed.
            string state = Key(levels, remaining);
            if (seen[index] != null && seen[index].Contains(state)) return;
            // A full cache disables further insertions, never the exploration of a new state.
            if (cacheEntries < MaxJewelCacheEntries)
            {
                if (seen[index] == null) seen[index] = new HashSet<string>();
                seen[index].Add(state);
                cacheEntries++;
            }

            var group = exactGroups[index];
            var jewel = group.Members[0].Jewel;
            // Within a socket family, fitting a copy in the smallest available socket is exact:
            // a later jewel that could use that socket can also use any larger one we leave free.
            var chosen = addresses.Where(s => !mounted.ContainsKey(s) && PlanRules.Fits(Slot(gear, s), jewel))
                .Take(copies).ToArray();
            int filled = 0;
            foreach (var member in group.Members)
            {
                for (int n = 0; n < member.Stock && filled < chosen.Length; n++)
                {
                    int address = chosen[filled++];
                    mounted.Add(address, member.Jewel.Id);
                    var slot = Slot(gear, address);
                    remaining[Bucket(slot.Weapon, slot.Level)]--;
                }
                if (filled == chosen.Length) break;
            }
            for (int quantity = filled; quantity >= 0; quantity--)
            {
                int[] next = levels;
                if (quantity > 0)
                {
                    next = new int[levels.Length];
                    for (int g = 0; g < next.Length; g++)
                        next[g] = (int)Math.Min(goalCaps[g], levels[g] + (long)quantity * group.Skills[g]);
                }
                EnumerateJewels(gear, addresses, remaining, mounted, seen, ref cacheEntries, index + 1, next);
                if (stopped) return;
                if (quantity > 0)
                {
                    int address = chosen[quantity - 1];
                    var slot = Slot(gear, address);
                    remaining[Bucket(slot.Weapon, slot.Level)]++;
                    mounted.Remove(address);
                }
            }
        }
    }
}
