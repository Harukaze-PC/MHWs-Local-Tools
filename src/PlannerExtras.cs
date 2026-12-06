using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

internal static class PlannerExtras
{
    internal static int Target(PlanRequest request, string skill)
    {
        return request.Goals.Where(g => !g.IsSet && g.Name == skill).Select(g => g.Level).DefaultIfEmpty(0).Max();
    }

    internal static int Level(PlanResult result, string skill)
    {
        int level;
        return result.Skills.TryGetValue(skill, out level) ? level : 0;
    }

    internal static int[] ChangedPieces(PlanResult before, PlanResult after)
    {
        return Enumerable.Range(1, 6).Where(part => Key(before.Pieces[part]) != Key(after.Pieces[part])).ToArray();
    }

    static string Key(PlanPiece piece) { return piece == null ? null : piece.Key; }

    internal static int[] ChangedSockets(PlanResult before, PlanResult after)
    {
        return before.Mounted.Keys.Union(after.Mounted.Keys).Where(slot => {
            int oldId, newId;
            return !before.Mounted.TryGetValue(slot, out oldId) ||
                !after.Mounted.TryGetValue(slot, out newId) || oldId != newId;
        }).OrderBy(slot => slot).ToArray();
    }

    internal static Dictionary<string, PlanResult> FreeUpgrades(PlanRequest source, PlanResult initial)
    {
        var upgrades = new Dictionary<string, PlanResult>();
        var used = initial.Mounted.Values.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        var free = new List<KeyValuePair<int, PlanSlot>>();
        for (int part = 0; part < initial.Pieces.Length; part++)
        {
            var piece = initial.Pieces[part];
            if (piece == null) continue;
            for (int i = 0; i < piece.Slots.Count; i++)
            {
                int socket = part * 10 + i;
                if (!initial.Mounted.ContainsKey(socket) && !source.Pinned.ContainsKey(socket))
                    free.Add(new KeyValuePair<int, PlanSlot>(socket, piece.Slots[i]));
            }
        }
        foreach (var jewel in source.Jewels)
        {
            int count;
            used.TryGetValue(jewel.Id, out count);
            if (count >= jewel.Count) continue;
            var slot = free.Where(s => PlanRules.Fits(s.Value, jewel)).OrderBy(s => s.Value.Level).FirstOrDefault();
            if (slot.Value == null) continue;
            var mounted = new Dictionary<int, int>(initial.Mounted);
            mounted.Add(slot.Key, jewel.Id);
            var option = PlanRules.Create(initial.Pieces, mounted, source.Jewels, source.Goals);
            foreach (var skill in jewel.Skills.Keys)
            {
                PlanResult previous;
                if (Level(option, skill) > Level(upgrades.TryGetValue(skill, out previous) ? previous : initial, skill))
                    upgrades[skill] = option;
            }
        }
        return upgrades;
    }

    internal static PlanResult Find(PlanRequest source, PlanResult initial, PlanResult previous, string skill, int cap,
        Func<bool> cancelled, Action<int, bool> report)
    {
        bool verified;
        var best = FindBest(source, initial, previous, skill, cap, cancelled, report, out verified);
        if (cancelled()) throw new OperationCanceledException();
        return best;
    }

    internal static PlanResult FindBest(PlanRequest source, PlanResult initial, PlanResult previous, string skill, int cap,
        Func<bool> cancelled, Action<int, bool> report, out bool verified, bool finishVerification = false)
    {
        if (!source.Goals.All(g => PlanRules.Actual(initial, g) >= g.Level))
            throw new ArgumentException("请先选择一套满足全部现有目标的配装。");

        // The current build remains a legal lower bound when the player stops the trial.
        var best = previous ?? initial;
        int bestLevel = Math.Min(cap, Level(best, skill));
        int bestPieces = ChangedPieces(initial, best).Length, bestSockets = ChangedSockets(initial, best).Length;
        var elapsed = Stopwatch.StartNew();
        const int budgetMs = 15000;
        verified = bestLevel == cap;
        for (int pass = 0; pass < 2 && !verified && !cancelled(); pass++)
        {
            bool sameEquipment = pass == 0;
            var request = new PlanRequest {
                Weapon = source.Weapon, Candidates = source.Candidates, Jewels = source.Jewels,
                Locked = sameEquipment ? (PlanPiece[])initial.Pieces.Clone() : source.Locked,
                Pinned = source.Pinned,
                Goals = source.Goals.Where(g => g.IsSet || g.Name != skill)
                    .Select(g => new PlanGoal { Name = g.Name, Level = g.Level, IsSet = g.IsSet, Required = true })
                    .ToList()
            };
            // Holding the other targets fixed and maximizing this single preference obtains
            // its highest reachable level in one search, including when the cap is unattainable.
            request.Goals.Add(new PlanGoal { Name = skill, Level = cap, Required = false });
            report(cap, sameEquipment);
            long deadline = sameEquipment ? 900L : (finishVerification ? long.MaxValue : budgetMs);
            bool interrupted = false;
            var found = PlannerSearch.Run(request, () => {
                interrupted = elapsed.ElapsedMilliseconds >= deadline || cancelled();
                return interrupted;
            });
            foreach (var option in found)
            {
                int level = Math.Min(cap, Level(option, skill));
                if (level < bestLevel || !source.Goals.All(g => PlanRules.Actual(option, g) >= g.Level)) continue;
                int pieces = ChangedPieces(initial, option).Length;
                int sockets = ChangedSockets(initial, option).Length;
                if (level == bestLevel && (pieces > bestPieces || (pieces == bestPieces && sockets >= bestSockets))) continue;
                best = option;
                bestLevel = level;
                bestPieces = pieces;
                bestSockets = sockets;
            }
            verified = bestLevel == cap || (!sameEquipment && !interrupted);
        }
        return best;
    }
}
