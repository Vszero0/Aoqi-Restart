using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Newtonsoft.Json.Linq;
using static Aoqi.Data.StrictJson;

namespace Aoqi.Data
{
    public static class CatalogReader
    {
        public static UnitCatalog Parse(string json) => new UnitCatalog(ReadUnits(json, 1), RuleSetFactory.Hash(json));

        public static UnitCatalog Merge(UnitCatalog baseCatalog, string overlayJson)
        {
            if (baseCatalog == null) throw new ArgumentNullException(nameof(baseCatalog));
            var units = baseCatalog.Values.ToDictionary(unit => unit.Id);
            foreach (var unit in ReadUnits(overlayJson, 0)) units[unit.Id] = unit;
            return new UnitCatalog(units.Values.OrderBy(unit => unit.Id),
                RuleSetFactory.Hash(baseCatalog.Fingerprint + ":" + overlayJson));
        }

        private static List<UnitTemplate> ReadUnits(string json, int minimum)
        {
            var entries = List(Read(json), minimum, int.MaxValue);
            var ids = new HashSet<int>();
            var units = new List<UnitTemplate>();
            foreach (var entry in entries)
            {
                var unit = Object(entry, "id", "officialPetId", "name", "era", "element", "role", "isBoss", "loreSummary",
                    "baseStats", "normalSkill", "superSkill", "passive");
                int id = Number(Field(unit, "id"), 1);
                if (!ids.Add(id)) throw Error(unit["id"], "duplicate id");
                var official = Field(unit, "officialPetId");
                int? officialId = official.Type == JTokenType.Null ? (int?)null : Number(official);
                var boss = Field(unit, "isBoss");
                if (boss.Type != JTokenType.Boolean) throw Error(boss, "expected boolean");
                string[] keys = { "hp", "pAtk", "mAtk", "pDef", "mDef", "sAtk", "sDef", "speed" };
                var stats = Object(Field(unit, "baseStats"), keys);
                var values = keys.Select(key => Number(Field(stats, key), 1, 100000)).ToArray();
                var passives = List(Field(unit, "passive"), 0, 1);
                Skill passive = null;
                if (passives.Count != 0)
                {
                    var hook = Object(passives[0], "hook", "effects");
                    if (Text(Field(hook, "hook")) != "battleStart") throw Error(hook["hook"], "expected battleStart");
                    passive = new Skill("battleStart", Effects(hook));
                }
                units.Add(new UnitTemplate(id, Text(Field(unit, "name")), Choice<Element>(Field(unit, "element")),
                    Choice<Role>(Field(unit, "role")), values, ParseSkill(Field(unit, "normalSkill")),
                    ParseSkill(Field(unit, "superSkill")), passive, officialId, Text(Field(unit, "era")),
                    Text(Field(unit, "loreSummary"), false), (bool)boss));
            }
            return units;
        }

        private static Skill ParseSkill(JToken token)
        {
            var skill = Object(token, "name", "effects", "loreDescription");
            return new Skill(Text(Field(skill, "name")), Effects(skill),
                skill["loreDescription"] == null ? null : Text(skill["loreDescription"], false));
        }

        private static IEnumerable<Effect> Effects(JObject skill)
        {
            bool hasDamage = false;
            foreach (var item in List(Field(skill, "effects"), 1, 8))
            {
                if (!(item is JObject obj)) throw Error(item, "expected effect");
                var type = Choice<Primitive>(Field(obj, "type"));
                var target = Choice<Target>(Field(obj, "target"));
                var condition = obj["condition"] == null ? Condition.Always : Choice<Condition>(obj["condition"]);
                if (condition == Condition.OnHit && !hasDamage) throw Error(obj["condition"], "onHit requires preceding damage");
                void Fields(params string[] fields) => Object(obj, new[] { "type", "target", "condition" }.Concat(fields).ToArray());
                int value = 0, turns = 0;
                Stat stat = Stat.Hp;
                Channel channel = Channel.Physical;
                switch (type)
                {
                    case Primitive.Damage:
                        Fields("channel", "powerBP");
                        channel = Choice<Channel>(Field(obj, "channel"));
                        value = Number(Field(obj, "powerBP"));
                        hasDamage = true;
                        break;
                    case Primitive.Heal:
                        Fields("stat", "powerBP");
                        stat = Choice<Stat>(Field(obj, "stat"));
                        value = Number(Field(obj, "powerBP"));
                        break;
                    case Primitive.ModifyQi:
                        Fields("amount");
                        value = Number(Field(obj, "amount"));
                        break;
                    case Primitive.Shield:
                    case Primitive.Revive:
                        Fields("powerBP");
                        value = Number(Field(obj, "powerBP"));
                        break;
                    case Primitive.AddBuff:
                        Fields("stat", "amountBP", "turns");
                        stat = Choice<Stat>(Field(obj, "stat"));
                        value = Number(Field(obj, "amountBP"));
                        turns = Number(Field(obj, "turns"));
                        break;
                    case Primitive.Taunt:
                        Fields("turns");
                        turns = Number(Field(obj, "turns"));
                        break;
                    default: throw Error(obj["type"], "unsupported effect");
                }
                Effect compiled;
                try { compiled = new Effect(type, target, value, channel, stat, turns, condition); }
                catch (ArgumentOutOfRangeException error)
                {
                    throw Error(obj[error.ParamName] ?? obj, "invalid " + error.ParamName + " for " + type);
                }
                yield return compiled;
            }
        }
    }
}
