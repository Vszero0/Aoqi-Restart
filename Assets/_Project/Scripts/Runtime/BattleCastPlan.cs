using System;
using System.Collections.Generic;
using Aoqi.Core;

namespace Aoqi.Runtime
{
    // A hit label can cover a whole row. Only a second roll against the same target
    // can start a new strike. A bubble sequence instead presents one combined result.
    internal sealed class BattleCastPlan
    {
        internal sealed class Strike
        {
            internal readonly List<string> Targets = new();
            internal int End;
        }

        internal readonly List<Strike> Strikes = new();
        internal readonly List<string> Targets = new();
        internal readonly bool Healing;
        readonly BattleEvent cast;

        internal bool IsPrimary(BattleEvent entry) =>
            entry.SourceId == cast.SourceId && entry.SkillKey == cast.SkillKey;

        internal BattleCastPlan(IReadOnlyList<BattleEvent> events, int start, int extraFrames)
        {
            cast = events[start];
            var strike = new Strike();
            Strikes.Add(strike);
            int index = start + 1;
            for (; events[index].Kind != EventKind.ActionEnded; index++)
            {
                var entry = events[index];
                if (!IsPrimary(entry) || entry.TargetId == null) continue;
                if (entry.Kind != EventKind.HitRolled) continue;
                if (strike.Targets.Contains(entry.TargetId) && Strikes.Count <= extraFrames)
                {
                    strike.End = index;
                    strike = new Strike();
                    Strikes.Add(strike);
                }
                if (!strike.Targets.Contains(entry.TargetId)) strike.Targets.Add(entry.TargetId);
                if (!Targets.Contains(entry.TargetId)) Targets.Add(entry.TargetId);
            }
            strike.End = index;
            if (Targets.Count != 0) return;

            // No roll for an unopposed cast. Prefer actual recipients over conditional
            // secondary effects, then the first lock (e.g. healing a full-HP party).
            for (int i = start + 1; i < index; i++)
            {
                var entry = events[i];
                if (!IsPrimary(entry) || entry.TargetId == null) continue;
                if (entry.Kind is EventKind.HealResolved or EventKind.Revived) Healing = true;
                else if (entry.Kind != EventKind.DamageResolved) continue;
                if (!Targets.Contains(entry.TargetId)) Targets.Add(entry.TargetId);
            }
            if (Targets.Count == 0)
                foreach (var group in ((Cast)cast.Payload).TargetsByEffect)
                {
                    foreach (string id in group) if (!Targets.Contains(id)) Targets.Add(id);
                    if (Targets.Count > 0) break;
                }
            strike.Targets.AddRange(Targets);
        }

        // Cosmetic jitter only. Reserve enough for later bubbles and put the exact
        // remainder on the final hit, including when total is smaller than count.
        internal static int[] Split(int total, int count, Random random)
        {
            var chunks = new int[count];
            double average = (double)total / count;
            int min = Math.Min((int)average, (int)Math.Ceiling(average * .85));
            int max = Math.Max((int)Math.Ceiling(average), (int)Math.Floor(average * 1.15));
            int remaining = total;
            for (int i = 0; i < count - 1; i++)
            {
                int left = count - i - 1;
                int low = (int)Math.Max(min, remaining - (long)left * max);
                int high = Math.Min(max, remaining - left * min);
                chunks[i] = random.Next(low, high + 1);
                remaining -= chunks[i];
            }
            chunks[count - 1] = remaining;
            return chunks;
        }
    }
}
