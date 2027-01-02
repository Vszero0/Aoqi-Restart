using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    public sealed partial class PetCultivationServiceV1
    {
        internal static void SetHp(OwnedPetInstance p, int hp)
        {
            p.CurrentHp = p.CurrentHp <= 0 ? 0 :
                (int)Math.Clamp((long)p.CurrentHp * hp / Math.Max(1,p.MaxHp), 1L, hp);
            p.MaxHp = hp;
        }

        // Evaluate the proposed state without changing ownership or the live pet.
        bool Preview(OwnedPetInstance p, int id, int level, int[] talents, List<string> slots,
            out int hp, StarGodInstance replacement = null)
        {
            hp = 0;
            var stars = new List<StarGodInstance>();
            var seen = new HashSet<int>();
            foreach (string key in slots.Take(data.Pets[id].OpenSlots(level)))
            {
                if (key == null) { stars.Add(null); continue; }
                var star = replacement?.InstanceId == key ? replacement : FindStar(key);
                if (star == null || star.CultivationQuarantined || star.AwaitingPickup ||
                    !data.Stars.ContainsKey(star.ConfigId) || star.Level is < 1 or > 6 ||
                    !seen.Add(star.ConfigId) || star != replacement && star.EquippedPetInstanceId != p.InstanceId)
                    return false;
                stars.Add(star);
            }
            hp = PetStatCalculatorV1.Compute(data,new OwnedPetInstance {
                UnitId = id, Level = level, TalentValues = talents
            },stars).Final[6];
            return true;
        }

        public bool SpendSharedExp(OwnedPetInstance p, int targetLevel) =>
            targetLevel > 0 && Grow(p,targetLevel,0,true);
        public bool Evolve(OwnedPetInstance p) => Grow(p,0,0,false);
        public bool GrantBattleExp(OwnedPetInstance p, long amount) => amount > 0 && Grow(p,0,amount,false);

        public bool ConvertToExpPool(int id, int count = 1)
        {
            if (count < 1 || save.ItemInventory.GetValueOrDefault(id) < count ||
                !items.Items.TryGetValue(id,out var item) || !item.CanConvertToExpPool) return false;
            long amount = (long)count * item.Value;
            if (amount <= 0 || save.SharedExpPool > long.MaxValue - amount) return false;
            save.SharedExpPool += amount;
            save.AddItem(id.ToString(),-count);
            return true;
        }

        public bool FeedFruit(OwnedPetInstance p, int id)
        {
            if (!Owned(p) || save.ItemInventory.GetValueOrDefault(id) < 1 ||
                !items.Items.TryGetValue(id,out var item) || item.Value <= 0) return false;
            bool ok = item.Kind switch {
                CultivationItemKind.Exp => Grow(p,0,item.Value,false,true),
                CultivationItemKind.Level => Grow(p,Math.Min(100,p.Level + item.Value),0,false,true),
                CultivationItemKind.Target => Grow(p,item.Value,0,false,true),
                _ => false
            };
            if (ok) save.AddItem(id.ToString(),-1);
            return ok;
        }

        public int FeedFruitBatch(OwnedPetInstance p, int id, int count)
        {
            if (count < 1 || !Owned(p) || save.ItemInventory.GetValueOrDefault(id) < count) return 0;
            int used = 0;
            for (int i = 0; i < count; i++)
            {
                if (!FeedFruit(p, id)) break;
                used++;
            }
            return used;
        }

        public (long ExpGain, int TargetLevel, int TargetUnitId, int MaxUsefulCount) PreviewFruitBatch(
            OwnedPetInstance p, int id, int count)
        {
            if (!Owned(p) || !items.Items.TryGetValue(id, out var item) || item.Value <= 0)
                return (0, p?.Level ?? 1, p?.UnitId ?? 0, 1);
            int type = ExpType(p.UnitId), unitId = p.UnitId;
            if (!levels.ExpTables.TryGetValue(type, out var e) || e.Length < levels.MaxLevel)
                return (0, p.Level, p.UnitId, 1);
            var seen = new HashSet<int>();
            var chain = new List<EvolutionRule>();
            int last = 0;
            while (true)
            {
                if (!seen.Add(unitId) || !data.Pets.TryGetValue(unitId, out var form) ||
                    ExpType(unitId) != type || form.MaxLevel < last) break;
                var next = levels.Evolutions.Where(x => x.FromUnitId == unitId && x.Method == "level").ToList();
                if (next.Count != 1 || next[0].RequiredLevel <= last || next[0].RequiredLevel > form.MaxLevel) break;
                chain.Add(next[0]);
                last = next[0].RequiredLevel;
                unitId = next[0].ToUnitId;
            }
            int cap = Math.Min(levels.MaxLevel, data.Pets[unitId].MaxLevel);
            int owned = Math.Max(0, save.ItemInventory.GetValueOrDefault(id));
            long current = Math.Max(p.Exp, e[p.Level - 1]);
            long needToCap = Math.Max(0L, e[cap - 1] - current);
            int maxUseful = item.Kind switch
            {
                CultivationItemKind.Exp => (int)Math.Min(owned, Math.Max(1L, (needToCap + item.Value - 1) / item.Value)),
                CultivationItemKind.Level => Math.Min(owned, Math.Max(1, (Math.Max(0, cap - p.Level) + item.Value - 1) / item.Value)),
                CultivationItemKind.Target => Math.Min(owned, 1),
                _ => 1
            };
            int clamped = Math.Clamp(count, 1, Math.Max(1, maxUseful));
            long expGain = 0;
            int level = p.Level;
            if (item.Kind == CultivationItemKind.Exp)
            {
                expGain = (long)item.Value * clamped;
                long total = current <= long.MaxValue - expGain ? current + expGain : long.MaxValue;
                while (level < cap && total >= e[level]) level++;
            }
            else if (item.Kind == CultivationItemKind.Level)
            {
                level = Math.Min(cap, p.Level + item.Value * clamped);
                expGain = Math.Max(0L, e[level - 1] - current);
            }
            else if (item.Kind == CultivationItemKind.Target)
            {
                level = Math.Max(p.Level, Math.Min(cap, item.Value));
                expGain = Math.Max(0L, e[level - 1] - current);
            }
            int afterId = p.UnitId;
            foreach (var rule in chain)
            {
                if (level < rule.RequiredLevel) break;
                afterId = rule.ToUnitId;
            }
            return (expGain, level, afterId, Math.Max(1, maxUseful));
        }

        int ExpType(int id) => levels.Units.GetValueOrDefault(id)?.ExpType ??
            (data.Pets[id].ExpType > 0 ? data.Pets[id].ExpType : levels.DefaultExpType);

        // Challenge services check activity progress. Only commit a configured, eligible edge.
        internal bool EvolveByChallenge(OwnedPetInstance p, int targetUnitId)
        {
            if (!Owned(p) || !data.Pets.TryGetValue(targetUnitId, out var target) || p.Level > target.MaxLevel ||
                !levels.Evolutions.Any(e => e.Method == "challenge" && e.FromUnitId == p.UnitId &&
                    e.ToUnitId == targetUnitId && p.Level >= e.RequiredLevel))
                return false;
            int keep = target.OpenSlots(p.Level);
            var slots = p.EquippedStarGodIds.Take(keep).ToList();
            var returned = p.EquippedStarGodIds.Skip(keep).Where(x => x != null).Select(FindStar).ToList();
            if (returned.Any(x => x?.EquippedPetInstanceId != p.InstanceId) ||
                !Preview(p, targetUnitId, p.Level, p.TalentValues, slots, out int hp)) return false;

            foreach (var star in returned) star.EquippedPetInstanceId = null;
            p.EquippedStarGodIds = slots;
            p.PotentialSuspended = !target.SuitPotentials.Contains(p.BoundPotentialId);
            p.UnitId = targetUnitId;
            save.RecordCollectedUnit(targetUnitId);
            SetHp(p, hp);
            return true;
        }

        bool Grow(OwnedPetInstance p, int target, long amount, bool pool, bool fruit = false)
        {
            if (!Owned(p)) return false;
            int type = ExpType(p.UnitId), id = p.UnitId;
            if (!levels.ExpTables.TryGetValue(type,out var e) || e.Length < levels.MaxLevel || e[0] != 0)
                return false;
            for (int i = 1; i < e.Length; i++) if (e[i] <= e[i-1]) return false;
            var seen = new HashSet<int>();
            var chain = new List<EvolutionRule>();
            int last = 0;
            while (true)
            {
                if (!seen.Add(id) || !data.Pets.TryGetValue(id,out var form) ||
                    ExpType(id) != type || form.MaxLevel < last) return false;
                var next = levels.Evolutions.Where(x => x.FromUnitId == id && x.Method == "level").ToList();
                if (next.Count == 0) break;
                var rule = next[0];
                if (next.Count != 1 || rule.RequiredLevel <= last ||
                    rule.RequiredLevel > form.MaxLevel) return false;
                chain.Add(rule);
                last = rule.RequiredLevel;
                id = rule.ToUnitId;
            }
            int cap = Math.Min(levels.MaxLevel,data.Pets[id].MaxLevel);
            if (p.Level > cap || fruit && p.Level == cap || target > cap) return false;
            long current = Math.Max(p.Exp,e[p.Level-1]);
            bool evolveOnly = amount == 0 && target == 0;
            if (target != 0)
            {
                amount = e[target-1] - current;
                if (amount <= 0 || pool && save.SharedExpPool < amount) return false;
            }
            if (current > long.MaxValue - amount) return false;
            long total = current + amount;
            int level = p.Level;
            if (!evolveOnly)
                while (level < cap && total >= e[level]) level++;
            long overflow = evolveOnly ? 0 : Math.Max(0,total - e[cap-1]);
            if (save.SharedExpPool > long.MaxValue - overflow) return false;

            id = p.UnitId;
            int keep = p.EquippedStarGodIds.Count;
            var collected = new List<int>();
            foreach (var rule in chain)
            {
                if (level < rule.RequiredLevel) break;
                id = rule.ToUnitId;
                collected.Add(id);
                keep = Math.Min(keep,data.Pets[id].OpenSlots(Math.Max(p.Level,rule.RequiredLevel)));
            }
            if (evolveOnly && id == p.UnitId || level > data.Pets[id].MaxLevel) return false;
            var slots = p.EquippedStarGodIds.Take(keep).ToList();
            var returned = p.EquippedStarGodIds.Skip(keep).Where(x => x != null).Select(FindStar).ToList();
            if (returned.Any(x => x?.EquippedPetInstanceId != p.InstanceId) ||
                !Preview(p,id,level,p.TalentValues,slots,out int hp)) return false;

            save.SharedExpPool += overflow - (pool ? amount : 0);
            foreach (int unit in collected) save.RecordCollectedUnit(unit);
            foreach (var star in returned) star.EquippedPetInstanceId = null;
            p.EquippedStarGodIds = slots;
            if (id != p.UnitId) p.PotentialSuspended = !data.Pets[id].SuitPotentials.Contains(p.BoundPotentialId);
            p.UnitId = id;
            if (level > p.Level) DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.LevelUp);
            p.Level = level;
            if (!evolveOnly) p.Exp = total - overflow;
            SetHp(p,hp);
            return true;
        }
    }
}
