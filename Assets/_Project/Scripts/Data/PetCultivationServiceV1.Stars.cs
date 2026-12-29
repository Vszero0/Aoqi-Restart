using System;
using System.Linq;
using System.Collections.Generic;

namespace Aoqi.Data
{
    public sealed partial class PetCultivationServiceV1
    {
        StarGodInstance FindStar(string key) => save.OwnedStarGods.Find(x => x.InstanceId == key);
        bool Valid(StarGodInstance s) => s != null && !string.IsNullOrWhiteSpace(s.InstanceId)
            && FindStar(s.InstanceId) == s && !s.CultivationQuarantined && s.Exp >= 0
            && (data.Stars.ContainsKey(s.ConfigId) ? s.Level is >= 1 and <= 6 :
                s.ConfigId is >= 41 and <= 44 && s.Level == 1 && s.Exp == 0);
        bool Free(StarGodInstance s) => string.IsNullOrEmpty(s.EquippedPetInstanceId)
            && !save.OwnedPets.Any(p => p.EquippedStarGodIds.Contains(s.InstanceId));

        public bool Equip(OwnedPetInstance p, StarGodInstance s, int slot)
        {
            if (!Owned(p) || !Valid(s) || !Free(s) || s.AwaitingPickup || !data.Stars.ContainsKey(s.ConfigId)
                || slot < 0 || slot >= data.Pets[p.UnitId].OpenSlots(p.Level)) return false;
            var slots = p.EquippedStarGodIds.ToList();
            while (slots.Count <= slot) slots.Add(null);
            if (slots[slot] != null) return false;
            slots[slot] = s.InstanceId;
            if (!Preview(p,p.UnitId,p.Level,p.TalentValues,slots,out int hp,s)) return false;
            p.EquippedStarGodIds = slots;
            s.EquippedPetInstanceId = p.InstanceId;
            SetHp(p,hp);
            return true;
        }

        public bool Unequip(OwnedPetInstance p, int slot)
        {
            if (!Owned(p) || slot < 0 || slot >= p.EquippedStarGodIds.Count) return false;
            var slots = p.EquippedStarGodIds.ToList();
            var s = FindStar(slots[slot]);
            if (s?.EquippedPetInstanceId != p.InstanceId) return false;
            slots[slot] = null;
            if (!Preview(p,p.UnitId,p.Level,p.TalentValues,slots,out int hp)) return false;
            p.EquippedStarGodIds = slots;
            s.EquippedPetInstanceId = null;
            SetHp(p,hp);
            return true;
        }

        // Import a legacy lit mentor once, before the first v1 draw.
        int Lit => save.LitMentorMask == 0 && save.ActiveHuntMentor is >= 1 and <= 4
            ? 1 | (1 << save.ActiveHuntMentor) : save.LitMentorMask | 1;
        public bool IsLit(int stage) => stage is >= 0 and < 5 && (Lit & (1 << stage)) != 0;

        StarGodInstance Award(int id, bool pending, long cursor)
        {
            string key = $"v1-{cursor:X16}";
            while (FindStar(key) != null) key += "-";
            var s = new StarGodInstance { InstanceId = key, ConfigId = id, AwaitingPickup = pending };
            save.OwnedStarGods.Add(s);
            return s;
        }

        public StarGodInstance Hunt(int stage)
        {
            if (!IsLit(stage) || save.Gold < prices.Hunt[stage] ||
                save.StarFragments > int.MaxValue - stage - 1) return null;
            var rng = new CultivationRandom(save.CultivationRandomCursor,"hunt");
            int roll = rng.Next(10000);
            string quality = (roll -= prices.Odds[stage,0]) < 0 ? "A" :
                (roll -= prices.Odds[stage,1]) < 0 ? "B" :
                (roll -= prices.Odds[stage,2]) < 0 ? "E" : "C";
            var pool = pools[quality];
            int id = pool[rng.Next(pool.Length)];
            int mask = Lit & ~(1 << stage);
            if (rng.Next(10000) < prices.Odds[stage,3]) mask |= 1 << (stage+1);
            var s = Award(id,true,rng.Cursor);
            save.LitMentorMask = mask | 1;
            save.ActiveHuntMentor = Enumerable.Range(0,5).Last(IsLit);
            save.CultivationRandomCursor = rng.Cursor;
            save.Gold -= prices.Hunt[stage];
            save.StarFragments += stage + 1;
            return s;
        }

        public StarGodInstance ExchangeFragments(int id)
        {
            if (save.StarFragments < CultivationEconomyV1.Exchange || !pools["A"].Contains(id)) return null;
            var s = Award(id,false,save.CultivationRandomCursor);
            save.StarFragments -= CultivationEconomyV1.Exchange;
            return s;
        }

        public bool Pickup(StarGodInstance s)
        {
            if (!Valid(s) || !s.AwaitingPickup || !Free(s)) return false;
            s.AwaitingPickup = false;
            return true;
        }

        public bool Sell(StarGodInstance s)
        {
            if (!Valid(s) || !Free(s) || s.Locked) return false;
            int price = prices.Sale(data.Stars.TryGetValue(s.ConfigId,out var def) ? def.Quality : "E");
            if (save.Gold > long.MaxValue - price) return false;
            save.OwnedStarGods.Remove(s);
            save.Gold += price;
            return true;
        }

        public (int Count, int Level, long Exp, long Gain) PreviewDevour(
            StarGodInstance target, IEnumerable<StarGodInstance> materials)
        {
            int count = 0, level = target.Level;
            long exp = target.Exp, gain = 0;
            foreach (var food in materials.Distinct())
            {
                if (level >= 6) break;
                if (!TryDevour(target, food, level, exp, out var next)) continue;
                level = next.Level;
                exp = next.Exp;
                gain += next.Gain;
                count++;
            }
            return (count, level, exp, gain);
        }

        public bool Devour(StarGodInstance target, StarGodInstance food)
        {
            if (target == null || !TryDevour(target, food, target.Level, target.Exp, out var next)) return false;
            if (next.Owner != null) SetHp(next.Owner, next.Hp);
            target.Level = next.Level;
            target.Exp = next.Exp;
            save.OwnedStarGods.Remove(food);
            return true;
        }

        bool TryDevour(StarGodInstance target, StarGodInstance food, int level, long exp,
            out (int Level, long Exp, long Gain, OwnedPetInstance Owner, int Hp) result)
        {
            result = default;
            if (target == food || !Valid(target) || !Valid(food) || target.AwaitingPickup || food.AwaitingPickup ||
                food.Locked || !Free(food) || level >= 6 ||
                !data.Stars.TryGetValue(target.ConfigId,out var def)) return false;
            long gain;
            if (data.Stars.TryGetValue(food.ConfigId,out var source))
            {
                gain = source.SupplyExp;
                for (int i = 1; i < food.Level; i++) gain += source.Levels[i].Exp;
                if (food.Exp > long.MaxValue - gain) return false;
                gain += food.Exp;
            }
            else gain = prices.Essence[food.ConfigId-41];
            if (exp > long.MaxValue - gain) return false;
            exp += gain;
            while (level < 6 && exp >= def.Levels[level].Exp) exp -= def.Levels[level++].Exp;
            OwnedPetInstance owner = null;
            int hp = 0;
            if (!Free(target))
            {
                owner = save.FindPet(target.EquippedPetInstanceId);
                var next = new StarGodInstance { InstanceId = target.InstanceId, ConfigId = target.ConfigId, Level = level };
                if (!Owned(owner) || !owner.EquippedStarGodIds.Contains(target.InstanceId) ||
                    !Preview(owner,owner.UnitId,owner.Level,owner.TalentValues,owner.EquippedStarGodIds,out hp,next))
                    return false;
            }
            result = (level, level == 6 ? 0 : exp, gain, owner, hp);
            return true;
        }
    }
}
