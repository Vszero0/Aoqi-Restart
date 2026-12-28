using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Aoqi.Data
{
    internal sealed class HeroAuraV1
    {
        internal readonly Dictionary<string,int> Flat = new(), Bp = new();

        internal static bool Matches(string condition, string args, PetTemplateV1 pet, int element, string[] tags)
        {
            if (condition == "all") return true;
            if (condition == "LogicExpression")
                return args.Split(new[] { "||" }, StringSplitOptions.None).Any(term =>
                    term.Split(new[] { "&&" }, StringSplitOptions.None).All(atom =>
                    {
                        var pair = atom.Split('$');
                        return Matches(pair[0], pair[1], pet, element, tags);
                    }));
            string[] tokens = args.Split(',');
            bool Has(int id) => tokens.Contains(id.ToString(CultureInfo.InvariantCulture));
            return condition switch
            {
                "JobEffected" => Has(pet.Job),
                "SignEffected" => tokens.Any(tags.Contains),
                "RaceTypeEffected" => Has(element),
                "RaceIdEffected" or "RaceEffected" => Has(pet.OfficialPetId),
                _ => throw new ArgumentException("Unknown hero condition " + condition)
            };
        }

        // Frozen hero-skills-v1 summaries, indexed by skill and rule, independent of z1/z2.
        internal void Add(HeroSkillV1 hero, int index)
        {
            void Fixed(string key, int n) => Flat[key] = Flat.GetValueOrDefault(key) + n;
            void Rate(string key, int n) => Bp[key] = Bp.GetValueOrDefault(key) + n;
            void Aura(int hp, int damage = 0, int reduce = 0)
            {
                Fixed("hp", hp);
                Rate("damage", damage);
                Rate("reduce", reduce);
            }
            switch (hero.Id)
            {
                case 301148: Aura(1000); break;
                case 301149: Aura(hero.FixedBonus["hp"]); break;
                case 301159: Fixed("pAtk",800); break;
                case 301160: Fixed("mAtk",800); break;
                case 301183: Rate("pAtk",3000); break;
                case 301190: Aura(0,0,2000); break;
                case 301207: Fixed("mAtk",3000); break;
                case 301232: case 301285: Aura(0,2000); break;
                case 301256: Aura(index == 0 ? 5000 : 3000); break;
                case 301322: case 301323: case 301324: case 301325: case 301326: case 301327:
                    if (index == 0) Aura(2000);
                    break;
                case 301331: case 301348: case 301402: case 301507: Aura(3000,2000); break;
                case 301343: case 301575: Aura(4000,0,2000); break;
                case 301347: case 301401: case 301548: Aura(3000,1000); break;
                case 301354: Aura(2500,0,2000); break;
                case 301372: Rate("boss",2000); break;
                case 301403: case 301494: Aura(3500,2000); break;
                case 301434: Aura(1500,1000,1000); break;
                case 301435: if (index == 0) Aura(2500,1000,1000); break;
                case 301444: Aura(3000,500); Rate("block",500); break;
                case 301445: if (index == 1) Aura(3000); break;
                case 301482: Aura(2500,1500); break;
                case 301502: Aura(5000); break;
                case 301503: if (index == 0) Aura(6000); break;
                case 301508: Aura(4000,2500); break;
                case 301514: Aura(3500); break;
                case 301515: Aura(4500); Fixed("pAtk",2500); Fixed("mAtk",2500); Fixed("sAtk",2500); break;
                case 301524: case 301525: Aura(index == 0 ? 2500 : 0,index == 1 ? 1500 : 0); break;
                case 301536: if (index == 0) Aura(3500); else Rate("pAtk",3500); break;
                case 301557: Aura(2000,1500); break;
                case 301574: Aura(3000,0,1000); break;
                // Other rows require divine elements outside the classic 20.
            }
        }
    }
}
