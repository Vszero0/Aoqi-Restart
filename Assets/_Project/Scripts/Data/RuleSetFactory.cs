using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Aoqi.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static Aoqi.Core.Element;

namespace Aoqi.Data
{
    public static partial class RuleSetFactory
    {
        public static RuleSet CreateFiveKingsV1()
        {
            var formations = new Dictionary<string, Formation>
            {
                // Official Flash FormationImageConfig (0..8 front-to-back col-major -> Grid.Cell 1..9)
                ["P"] = new Formation(Stat.PAtk, 2000, 1, 2, 5, 6, 9),
                ["M"] = new Formation(Stat.MAtk, 2000, 1, 2, 5, 8, 9),
                ["G"] = new Formation(Stat.Block, 1000, 4, 2, 5, 8, 6),
                ["C"] = new Formation(Stat.Crit, 2000, 4, 7, 2, 8, 3),
                ["E"] = new Formation(Stat.Dodge, 1500, 4, 2, 8, 3, 9),
                ["H"] = new Formation(Stat.Hit, 2000, 1, 7, 5, 3, 9),
                ["D"] = new Formation(Stat.PDef, 2000, 1, 7, 2, 8, 6),
                ["S"] = new Formation(Stat.SAtk, 1000, 1, 4, 7, 5, 6),
                ["W"] = new Formation(Stat.Crit, 1000, 7, 2, 5, 3, 9),
                ["Q"] = new Formation(Stat.PAtk, 500, 7, 2, 8, 3, 6)
            };
            var roles = new Dictionary<Role, RoleBonus>
            {
                [Role.肉盾] = new RoleBonus(block: 1200),
                [Role.利爪] = new RoleBonus(crit: 1000),
                [Role.平衡] = new RoleBonus(block: 400, crit: 400),
                [Role.治疗] = new RoleBonus(healing: 11000),
                [Role.魔法] = new RoleBonus(hit: 500),
                [Role.射击] = new RoleBonus(hit: 800),
                [Role.英雄] = new RoleBonus(block: 400, crit: 400),
                [Role.召唤师] = new RoleBonus(block: 400, crit: 400)
            };
            int size = Enum.GetValues(typeof(Element)).Length;
            var matrix = Enumerable.Range(0, size).Select(row => Enumerable.Repeat(10000, size).ToArray()).ToArray();
            // Flash RestraintTips_res lists directed matchups. Only dragon resists attacks.
            void Strong(Element attacker, params Element[] defenders)
            {
                foreach (var defender in defenders) matrix[(int)attacker][(int)defender] = 15000;
            }
            Strong(草, 水);
            Strong(水, 火, 电);
            Strong(火, 暗, 草);
            Strong(风, 土);
            Strong(电, 超能, 飞行);
            Strong(土, 水);
            Strong(暗, 机械, 草, 水);
            Strong(龙, 冰);
            Strong(冰, 龙);
            Strong(光, 暗, 冰, 草);
            Strong(飞行, 武, 风);
            Strong(机械, 美食);
            Strong(武, 普);
            Strong(美食, 幻化);
            Strong(超能, 恶魔, 武, 暗);
            Strong(幻化, 暗, 光);
            Strong(恶魔, 萌, 机械, 武);
            Strong(萌, 美食);
            Strong(战神, 飞行, 风);
            foreach (var attacker in new[] { 草, 水, 火, 美食, 超能, 恶魔 })
                matrix[(int)attacker][(int)龙] = 5000;
            for (int god = (int)神草; god <= (int)神光; god++)
                for (int basic = 0; basic < (int)神草; basic++)
                    matrix[god][basic] = 13000;
            Strong(神草, 神水);
            Strong(神水, 神火);
            Strong(神火, 神草);
            Strong(神暗, 神光);
            Strong(神光, 神暗);
            matrix[(int)神草][(int)神火] = 5000;
            matrix[(int)神水][(int)神草] = 5000;
            matrix[(int)神火][(int)神水] = 5000;
            return Stamp(new RuleSet("ClassicBaseV2", formations, roles, matrix, damageScaleBP: 6000));
        }

        public static RuleSet Stamp(RuleSet rules)
        {
            var root = JObject.FromObject(rules, new JsonSerializer());
            root.Remove(nameof(RuleSet.Snapshot));
            root.Remove(nameof(RuleSet.Fingerprint));
            string snapshot = Sort(root).ToString(Formatting.None);
            return rules.WithSnapshot(snapshot, Hash(snapshot));
        }

        private static JToken Sort(JToken token)
        {
            if (token is JObject obj) return new JObject(obj.Properties().OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => new JProperty(property.Name, Sort(property.Value))));
            if (token is JArray array) return new JArray(array.Select(Sort));
            return token;
        }

        internal static string Hash(string text)
        {
            using var sha = SHA256.Create();
            var bytes = new UTF8Encoding(false, true).GetBytes(text);
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static long? VerifyReplay(BattleResult recorded, UnitCatalog catalog, RuleSet rules)
        {
            var header = recorded.Header;
            if (catalog.Fingerprint == null || rules.Fingerprint == null || header.CatalogFingerprint != catalog.Fingerprint ||
                header.RuleVersion != rules.Version || header.RuleFingerprint != rules.Fingerprint ||
                header.RuleSnapshot != rules.Snapshot || Stamp(rules).Fingerprint != rules.Fingerprint)
                throw new InvalidOperationException("Replay fingerprint mismatch");
            var replay = BattleEngine.Run(new BattleInput(header.TeamA, header.TeamB, rules, catalog, header.Seed));
            return recorded.FirstDifference(replay.Events);
        }
    }
}
