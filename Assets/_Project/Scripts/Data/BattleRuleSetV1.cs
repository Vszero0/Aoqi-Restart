using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Aoqi.Data
{
    public static partial class RuleSetFactory
    {
        public static BattleRuleSetV1 CreateCultivationV1(CultivationV1Catalog data) => new(data);
        internal static string CanonicalV1(object input) =>
            Sort(JToken.FromObject(input, new JsonSerializer())).ToString(Formatting.None);
    }

    public sealed class BattleRuleSetV1
    {
        internal readonly CultivationV1Catalog Data;
        readonly PotentialTableV1 potentials;
        public ResultV1 RunWithPotentials(TeamV1 a, TeamV1 b, uint seed, BattleOptionsV1 options = default) =>
            Run(a,b,seed,new PotentialBattleV1(potentials), options);
        readonly string[] elements;
        public RuleSet Rules { get; }
        public string Fingerprint => Rules.Fingerprint;

        internal BattleRuleSetV1(CultivationV1Catalog data)
        {
            Data = data;
            potentials = new PotentialTableV1(data);
            elements = data.ElementMatrix["elements"].ToObject<string[]>();
            var table = data.ElementMatrix["attackByDefenseBp"].ToObject<int[][]>();
            var order = Enum.GetNames(typeof(Element)).Select(ElementIndex).ToArray();
            var matrix = order.Select(i => order.Select(j => table[i][j]));
            var roles = Enum.GetValues(typeof(Role)).Cast<Role>().ToDictionary(x => x, x => new RoleBonus(healing: 10000));
            var formations = data.FormationCells.ToDictionary(x => x.Key, x => new Formation(
                data.FormationBp[x.Key].ToDictionary(k => Enum.Parse<Stat>(k.Key,true), k => k.Value), x.Value));
            var rules = RuleSetFactory.Stamp(new RuleSet("CultivationV1", formations, roles, matrix,
                blockBP: 0, damageScaleBP: 6000, pierceFloorBP: 1000));
            string snapshot = RuleSetFactory.CanonicalV1(new
            {
                data.DataFingerprint, data.FormationBp, Base = JObject.Parse(rules.Snapshot),
                PotentialVersion = PotentialBattleV1.Revision,
                Contract = "4c.3:identity/effect-targets/classic-kits/round-hooks/live-panel/star-power"
            });
            Rules = rules.WithSnapshot(snapshot, RuleSetFactory.Hash(snapshot));
        }

        internal int ElementIndex(string name)
        {
            int i = Array.IndexOf(elements, name);
            return i >= 0 ? i : throw new ArgumentException("Unknown element " + name);
        }

        public int ElementBp(string attack, string defense)
        {
            ElementIndex(attack);
            ElementIndex(defense);
            return Rules.ElementMatrix[(int)Enum.Parse<Element>(attack)][(int)Enum.Parse<Element>(defense)];
        }

        public ResultV1 Run(TeamV1 a, TeamV1 b, uint seed, IPotentialV1 hooks = null, BattleOptionsV1 options = default)
        {
            // Detach mutable skill, status and panel arrays from callers and prior runs.
            TeamV1 Copy(TeamV1 team)
            {
                var copy = team.Copy();
                Validate(copy.Formation, copy.Members.Select(x => (x.Cell, x.InstanceId)));
                foreach (var u in copy.Members)
                {
                    ElementIndex(u.Element.ToString());
                    if (u.PotentialLevel is < 0 or > 10 || u.PotentialLevel > 0 && u.PotentialId is < 1 or > 36)
                        throw new ArgumentException("Invalid active potential");
                    if (u.Panel.Length != 8 || u.Panel[6] <= 0 || u.Panel.Any(x => x < 0) ||
                        !Enum.IsDefined(typeof(EncounterV1), u.Encounter) || u.Hp < 0 || u.Hp > u.Panel[6] || u.Qi is < 0 or > 100 || u.Shield < 0)
                        throw new ArgumentException("Invalid entry");
                    foreach (var skill in new[] { u.Normal, u.Super })
                        if (string.IsNullOrEmpty(skill.Id) || skill.ExtraDamage < 0 || skill.Shield < 0 ||
                            skill.PowerBp < 0 || skill.Weights.Any(x => x <= 0) || skill.Weights.Sum() != 10000)
                            throw new ArgumentException("Invalid power or segment weights");
                }
                return copy;
            }
            var left = Copy(a);
            var right = Copy(b);
            string hash = RuleSetFactory.Hash(RuleSetFactory.CanonicalV1(options.IsDefault
                ? (object)new { Fingerprint, left, right, seed, hook = hooks?.Version }
                : new { Fingerprint, left, right, seed, hook = hooks?.Version, options }));
            return new BattleEngineV1(Rules, left, right, seed, hooks, options).Run(hash);
        }

        internal void Validate(string key, IEnumerable<(int cell, string id)> entries)
        {
            var rows = entries.ToArray();
            if (!Rules.Formations.TryGetValue(key, out var f) || rows.Length is < 1 or > 5 ||
                rows.Any(x => !f.Cells.Contains(x.cell) || string.IsNullOrWhiteSpace(x.id)) ||
                rows.Select(x => x.cell).Distinct().Count() != rows.Length ||
                rows.Select(x => x.id).Distinct().Count() != rows.Length)
                throw new ArgumentException("Invalid formation, cell or instance");
        }
    }

    public sealed class DeploymentV1
    {
        public PetSnapshotV1 Pet;
        public int Cell;
        public int? Hp;
        public string[] Tags = Array.Empty<string>();
        public SkillV1 Normal = new() { Id = "normal" }, Super = new() { Id = "super" };
        public BuffV1[] Initial = Array.Empty<BuffV1>();
        public EncounterV1 Encounter;
        public int? OverrideQi;
        public int HpScaleBp = 10000;
        public int AttackScaleBp = 10000;
        public int FixedMaxHp;
        public int FixedInitialHp;
        public int Shield;
        public int ExtraCritBp, ExtraDodgeBp, ExtraDamageBp;
    }

    public sealed class HeroRequirementV1
    {
        public HeroSkillV1.Rule Filter;
        public int Minimum = 1;
    }

    public static partial class BattleSaveBridge
    {
        public static TeamV1 BuildTeamV1(BattleRuleSetV1 rules, string formation, IEnumerable<DeploymentV1> lineup,
            string leader = null, params HeroRequirementV1[] prerequisites) =>
            BuildTeamV1(rules, formation, lineup, FormationSaveData.DefaultFormationLevel, leader, prerequisites);

        public static TeamV1 BuildTeamV1(BattleRuleSetV1 rules, string formation, IEnumerable<DeploymentV1> lineup,
            int formationLevel, string leader = null, params HeroRequirementV1[] prerequisites)
        {
            var data = rules.Data;
            var rows = lineup.OrderBy(x => x.Cell).ToArray();
            rules.Validate(formation, rows.Select(x => (x.Cell, x.Pet.InstanceId)));
            bool Alive(DeploymentV1 x) => x.Hp != 0;
            PetTemplateV1 Template(DeploymentV1 x) => data.Pets[x.Pet.PetId];
            var captain = rows.FirstOrDefault(x => Alive(x) && Template(x).Job is 7 or 8 &&
                Template(x).HeroSkillId.HasValue && (leader == null || leader == x.Pet.InstanceId));
            if (leader != null && captain == null) throw new ArgumentException("Ineligible leader");
            bool Matches(DeploymentV1 x, HeroSkillV1.Rule r) => HeroAuraV1.Matches(r.Condition, r.CP,
                Template(x), rules.ElementIndex(Template(x).Element) + 1, x.Tags);
            var hero = captain != null && prerequisites.All(p => rows.Count(x => Alive(x) && Matches(x, p.Filter)) >= p.Minimum)
                ? data.Heroes[Template(captain).HeroSkillId.Value] : null;

            EntryV1 Enter(DeploymentV1 row)
            {
                var pet = row.Pet;
                var template = Template(row);
                rules.ElementIndex(template.Element);
                if (row.Encounter == EncounterV1.Standard && (row.OverrideQi.HasValue || row.HpScaleBp != 10000 || row.AttackScaleBp != 10000) ||
                    row.HpScaleBp <= 0 || row.AttackScaleBp <= 0 || row.Hp < 0 || row.Hp > pet.Final[6] || row.OverrideQi is < 0 or > 100)
                    throw new ArgumentException("Invalid HP or undeclared encounter override");
                var aura = new HeroAuraV1();
                var matched = new List<HeroSkillV1.Rule>();
                if (hero != null && Alive(row))
                    for (int i = 0; i < hero.Rules.Length; i++)
                        if (Matches(row, hero.Rules[i]))
                        {
                            matched.Add(hero.Rules[i]);
                            aura.Add(hero, i);
                        }
                int Bonus(string k) => aura.Bp.GetValueOrDefault(k) +
                    (Enum.TryParse<Stat>(k,true,out var stat) ? rules.Rules.Formations[formation].Modifier(stat) : 0);
                int Rate(string k) => pet.HiddenBp[k] + Bonus(k);
                var keys = new[] { "pAtk","pDef","mAtk","mDef","sAtk","sDef","hp","speed" };
                bool guardian = template.OfficialPetId is 597 or 600 or 617 or 620;
                int starHp = template.OfficialPetId == 600 ? StarPowerV1.EntryHp(pet.StarPower, pet.Level) : 0;
                int[] panel = keys.Select((k,i) => PetStatCalculatorV1.EntryStat(pet.Final[i] + (i == 6 ? starHp : 0),
                    aura.Flat.GetValueOrDefault(k), Bonus(k), 0)).ToArray();
                panel[6] = row.Encounter == EncounterV1.Boss && row.FixedMaxHp > 0
                    ? row.FixedMaxHp
                    : checked((int)DamageCalculator.Scale(panel[6], row.HpScaleBp));
                if (row.AttackScaleBp != 10000)
                {
                    panel[0] = checked((int)DamageCalculator.Scale(panel[0], row.AttackScaleBp));
                    panel[2] = checked((int)DamageCalculator.Scale(panel[2], row.AttackScaleBp));
                    panel[4] = checked((int)DamageCalculator.Scale(panel[4], row.AttackScaleBp));
                }
                int hp = row.Encounter == EncounterV1.Boss && row.FixedMaxHp > 0 && row.FixedInitialHp > 0
                    ? Math.Min(row.FixedInitialHp, panel[6])
                    : (int)((long)(row.Hp ?? pet.Final[6]) * panel[6] / pet.Final[6]);
                return new EntryV1
                {
                    Cell = row.Cell, InstanceId = pet.InstanceId, PetId = pet.PetId, Job = template.Job,
                    Level = pet.Level, StarPower = pet.StarPower, PersonalMaxHp = pet.Final[6],
                    // The 2013 Firestorm combo excludes Blue Dragon even though it has the broader tag.
                    GuardianStar = guardian,
                    StarSpirit = guardian || template.OfficialPetId == 589 || row.Tags.Contains("星神") || row.Tags.Contains("星神精灵"),
                    Element = Enum.Parse<Element>(template.Element), Encounter = row.Encounter,
                    PotentialId = pet.PotentialId, PotentialLevel = pet.PotentialLevel,
                    Power = Alive(row) ? pet.CurrentPower : 0,
                    HeroIncrement = PetStatCalculatorV1.HeroIncrement(pet, matched, roundOnce: true),
                    Panel = panel, Hp = Alive(row) ? Math.Max(1,hp) : 0, Qi = row.OverrideQi ?? pet.InitialVigour,
                    Shield = row.Shield, Normal = row.Normal.Copy(), Super = row.Super.Copy(),
                    Initial = row.Initial.Select(b => b.Copy()).ToArray(),
                    Rates = new RateBonuses(Rate("hit"), Rate("dodge") + row.ExtraDodgeBp, Rate("crit") + row.ExtraCritBp,
                        Rate("antiCrit"), Rate("block"), Rate("break")),
                    DamageBp = Bonus("damage") + row.ExtraDamageBp, ReductionBp = Bonus("reduce"), BossDamageBp = Bonus("boss")
                };
            }
            return new TeamV1 { Formation = formation, Leader = captain?.Pet.InstanceId, HeroId = hero?.Id ?? 0,
                FormationLevel = Math.Max(0, formationLevel), Members = rows.Select(Enter).ToArray() };
        }
    }
}
