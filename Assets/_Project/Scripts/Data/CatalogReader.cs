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
                    "baseStats", "normalSkill", "superSkill", "passive", "faction", "heroSkill");
                int id = Number(Field(unit, "id"), 1);
                if (!ids.Add(id)) throw Error(unit["id"], "duplicate id");
                var official = Field(unit, "officialPetId");
                int? officialId = official.Type == JTokenType.Null ? (int?)null : Number(official);
                var boss = Field(unit, "isBoss");
                if (boss.Type != JTokenType.Boolean) throw Error(boss, "expected boolean");
                string[] keys = { "hp", "pAtk", "mAtk", "pDef", "mDef", "sAtk", "sDef", "speed" };
                var stats = Object(Field(unit, "baseStats"), keys);
                var values = keys.Select(key => Number(Field(stats, key), 1, 100000)).ToArray();
                var passives = List(Field(unit, "passive"), 0, 4).Select(ParsePassive).ToArray();
                units.Add(new UnitTemplate(id, Text(Field(unit, "name")), Choice<Element>(Field(unit, "element")),
                    Choice<Role>(Field(unit, "role")), values, ParseSkill(Field(unit, "normalSkill")),
                    ParseSkill(Field(unit, "superSkill")), null, officialId, Text(Field(unit, "era")),
                    Text(Field(unit, "loreSummary"), false), (bool)boss, passives,
                    unit["faction"] == null ? null : Text(unit["faction"]),
                    unit["heroSkill"] == null ? null : ParseHero(unit["heroSkill"])));
            }
            return units;
        }

        private static PassiveDef ParsePassive(JToken token)
        {
            var obj = Object(token, "hook", "effects", "name", "loreDescription", "maxTriggers");
            var hook = Choice<PassiveHook>(Field(obj, "hook"));
            string name = Text(obj["name"] ?? obj["hook"]);
            string lore = obj["loreDescription"] == null ? null : Text(obj["loreDescription"], false);
            int limit = obj["maxTriggers"] == null ? 0 : Number(obj["maxTriggers"], 0);
            var skill = new Skill(name, Effects(obj, hook), lore);
            if (hook == PassiveHook.OnLethal && skill.Effects.Count(e => e.Type == Primitive.SurviveLethal) != 1)
                throw Error(obj["effects"], "onLethal requires one surviveLethal");
            return new PassiveDef(hook, skill, limit);
        }

        private static HeroSkillDef ParseHero(JToken token)
        {
            var hero = Object(token, "name", "loreDescription", "requiredFaction", "minCount", "effects");
            return new HeroSkillDef(Text(Field(hero, "requiredFaction")), Number(Field(hero, "minCount"), 1, 5),
                new Skill(Text(Field(hero, "name")), Effects(hero), Text(Field(hero, "loreDescription"), false)));
        }

        private static Skill ParseSkill(JToken token)
        {
            var skill = Object(token, "name", "effects", "loreDescription");
            return new Skill(Text(Field(skill, "name")), Effects(skill),
                skill["loreDescription"] == null ? null : Text(skill["loreDescription"], false));
        }

        private static IEnumerable<Effect> Effects(JObject skill, PassiveHook? hook = null)
        {
            bool hasDamage = false;
            foreach (var item in List(Field(skill, "effects"), 1, 8))
            {
                if (!(item is JObject obj)) throw Error(item, "expected effect");
                var type = Choice<Primitive>(Field(obj, "type"));
                if ((type == Primitive.Counter && hook != PassiveHook.OnBlock) ||
                    (type == Primitive.SurviveLethal && hook != PassiveHook.OnLethal))
                    throw Error(obj["type"], "invalid hook for " + type);
                var target = Choice<Target>(Field(obj, "target"));
                var condition = obj["condition"] == null ? Condition.Always : Choice<Condition>(obj["condition"]);
                if (condition == Condition.OnHit && !hasDamage) throw Error(obj["condition"], "onHit requires preceding damage");
                void Fields(params string[] fields) => Object(obj, new[] { "type", "target", "condition" }.Concat(fields).ToArray());
                int value = 0, turns = 0;
                Stat stat = Stat.Hp;
                Channel channel = Channel.Physical;
                switch (type)
                {
                    case Primitive.Counter:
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
                    case Primitive.InflictStatus:
                        Fields("stat", "value", "turns");
                        stat = Choice<Stat>(Field(obj, "stat"));
                        value = Number(Field(obj, "value"));
                        turns = Number(Field(obj, "turns"));
                        break;
                    case Primitive.Dispel:
                        Fields("value");
                        value = Number(Field(obj, "value"));
                        break;
                    case Primitive.SurviveLethal:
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
