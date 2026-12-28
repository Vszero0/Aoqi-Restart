using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Aoqi.Data.StrictJson;

namespace Aoqi.Data
{
    public enum StarQuality { Blue, Purple, Gold, Essence }
    public enum CultivationItemKind { Exp, Level, Target, Potion }

    public sealed class StarGodDefinition
    {
        public int Id, SupplyExp;
        public string Name, Stat;
        public StarQuality Quality;
        public bool Percent;
        public int[] Values, Power;

        public string Describe(int level)
        {
            if (Quality == StarQuality.Essence) return $"经验 +{SupplyExp}";
            string label = Stat switch
            {
                "Hp" => "生命", "PAtk" => "物攻", "MAtk" => "魔攻", "SAtk" => "超攻",
                "PDef" => "物防", "MDef" => "魔防", "SDef" => "超防", "Speed" => "速度",
                "Hit" => "命中", "Dodge" => "闪避", "Crit" => "暴击", "AntiCrit" => "防暴",
                "Break" => "破击", "Block" => "格挡", "StartingMomentum" => "初始气势",
                _ => Stat
            };
            int value = Values[level - 1];
            bool rate = Stat is "Hit" or "Dodge" or "Crit" or "AntiCrit" or "Break" or "Block";
            return Percent || rate ? $"{label} +{value / 100m:0.##}%" : $"{label} +{value}";
        }
    }

    public sealed class CultivationItem
    {
        public int Id, Value;
        public string Name;
        public CultivationItemKind Kind;
        public bool CanConvertToExpPool => Kind == CultivationItemKind.Exp;

        public string Describe()
        {
            if (Kind == CultivationItemKind.Potion)
            {
                var range = PetCultivationServiceV1.TalentRange(Value);
                return $"将八项天赋重新分配至{Name.Replace("药水", "")}档，总值 {range.Min}～{range.Max}。同档或更高时不消耗。";
            }
            return Kind switch
            {
                CultivationItemKind.Exp => $"每个为精灵增加 {Value} 点经验，也可等量转入经验池。",
                CultivationItemKind.Level => $"精灵提升 {Value} 级，最高 100 级。不可转入经验池。",
                CultivationItemKind.Target => $"低于 {Value} 级的精灵直升至 {Value} 级。不可转入经验池。",
                _ => Name
            };
        }
    }

    public sealed class HuntMentor
    {
        public int Gold, LightBP, PurpleBP, GoldBP, EssenceBP, Fragments;
    }

    public sealed class CultivationConfigs
    {
        public readonly Dictionary<int, StarGodDefinition> Stars = new();
        public readonly Dictionary<int, CultivationItem> Items = new();
        public readonly List<HuntMentor> Mentors = new();
        public int[] UpgradeExp { get; private set; }
        public int[] ReformGold { get; private set; }
        public int ExchangeFragments { get; private set; }

        static int Positive(JToken row, string key) => Number(Field(row, key), 1, 10000000);
        static bool Flag(JToken row, string key)
        {
            var t = Field(row, key);
            return t.Type == JTokenType.Boolean ? (bool)t : throw Error(t, "expected boolean");
        }

        static int[] Curve(JToken t, int length, int max)
        {
            var values = List(t, length, length).Select(x => Number(x, 1, max)).ToArray();
            for (int i = 1; i < length; i++)
                if (values[i] <= values[i-1]) throw Error(t, "expected increasing curve");
            return values;
        }

        static StarQuality? Quality(int id) => id switch
        {
            >= 4 and <= 17 => StarQuality.Blue,
            >= 18 and <= 27 or >= 37 and <= 40 => StarQuality.Purple,
            >= 41 and <= 44 => StarQuality.Essence,
            >= 29 and <= 35 or >= 45 and <= 49 or >= 51 and <= 57 or 59 or 60 => StarQuality.Gold,
            _ => null
        };

        internal static bool Equippable(int id) => Quality(id) is StarQuality.Blue or StarQuality.Purple or StarQuality.Gold;

        public static CultivationConfigs Parse(string starsJson, string itemsJson)
        {
            var cfg = new CultivationConfigs();
            var root = Object(Read(starsJson), "stars", "upgradeExp", "power");
            cfg.UpgradeExp = Curve(Field(root, "upgradeExp"), 5, 1000000);
            var power = Object(Field(root, "power"), "blue", "purple", "gold");
            var curves = new[] { Curve(Field(power,"blue"),6,120), Curve(Field(power,"purple"),6,200),
                Curve(Field(power,"gold"),6,300) };
            foreach (var t in List(Field(root, "stars"), 53, 53))
            {
                Object(t, "id","name","quality","supplyExp","stat","percent","values");
                var star = new StarGodDefinition { Id = Positive(t,"id"), Name = Text(Field(t,"name")),
                    Quality = Choice<StarQuality>(Field(t,"quality")), SupplyExp = Positive(t,"supplyExp") };
                if (Quality(star.Id) != star.Quality || !cfg.Stars.TryAdd(star.Id,star))
                    throw Error(t,"invalid quality or duplicate ID");
                if (star.Quality == StarQuality.Essence)
                {
                    Object(t,"id","name","quality","supplyExp");
                    continue;
                }
                star.Stat = Text(Field(t,"stat"));
                star.Percent = Flag(t,"percent");
                bool basic = PetStatCalculator.StatIndex(star.Stat) >= 0;
                if (!basic && (star.Percent || !(star.Stat is "Hit" or "Dodge" or "Crit" or "AntiCrit" or "Block" or "Break" or "StartingMomentum")))
                    throw Error(t,"invalid classic stat");
                star.Values = Curve(Field(t,"values"),6,10000);
                star.Power = curves[(int)star.Quality];
            }

            root = Object(Read(itemsJson),"items","reformGold","exchangeFragments","mentors");
            cfg.ReformGold = Curve(Field(root,"reformGold"),6,1000000);
            cfg.ExchangeFragments = Positive(root,"exchangeFragments");
            foreach (var t in List(Field(root,"items"),1,1000))
            {
                Object(t,"id","name","kind","value","canConvertToExpPool");
                var item = new CultivationItem { Id = Positive(t,"id"), Name = Text(Field(t,"name")),
                    Kind = Choice<CultivationItemKind>(Field(t,"kind")), Value = Positive(t,"value") };
                if (Flag(t,"canConvertToExpPool") != item.CanConvertToExpPool ||
                    item.Kind == CultivationItemKind.Potion && item.Value is < 2 or > 5 ||
                    !cfg.Items.TryAdd(item.Id,item)) throw Error(t,"invalid item");
            }
            foreach (var t in List(Field(root,"mentors"),5,5))
            {
                Object(t,"gold","lightBP","purpleBP","goldBP","essenceBP","fragments");
                int BP(string key) => Number(Field(t,key),0,10000);
                var mentor = new HuntMentor { Gold = Positive(t,"gold"), LightBP = BP("lightBP"),
                    PurpleBP = BP("purpleBP"), GoldBP = BP("goldBP"), EssenceBP = BP("essenceBP"),
                    Fragments = Positive(t,"fragments") };
                if (mentor.PurpleBP + mentor.GoldBP + mentor.EssenceBP > 10000) throw Error(t,"invalid drop rates");
                cfg.Mentors.Add(mentor);
            }
            return cfg;
        }
    }
}
