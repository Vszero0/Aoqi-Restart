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
    public static class RuleSetFactory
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
                [Role.肉盾] = new RoleBonus(block: 1500),
                [Role.利爪] = new RoleBonus(crit: 1200),
                [Role.平衡] = new RoleBonus(block: 500, crit: 500),
                [Role.治疗] = new RoleBonus(healing: 11000),
                [Role.魔法] = new RoleBonus(hit: 500, crit: 500),
                [Role.射击] = new RoleBonus(hit: 1000, crit: 500)
            };
            int size = Enum.GetValues(typeof(Element)).Length;
            var matrix = Enumerable.Range(0, size).Select(row => Enumerable.Repeat(10000, size).ToArray()).ToArray();
            void Set(Element attacker, Element[] strong, params Element[] weak)
            {
                foreach (var defender in weak) matrix[(int)attacker][(int)defender] = 5000;
                foreach (var defender in strong) matrix[(int)attacker][(int)defender] = 15000;
            }
            Set(水, new[] { 火, 土 }, 草, 电);
            Set(火, new[] { 草, 机械 }, 水, 土, 龙);
            Set(草, new[] { 水, 土 }, 火, 风);
            Set(光, new[] { 暗 });
            Set(暗, new[] { 光 }, 武);
            Set(武, new[] { 暗, 机械, 土 }, 风);
            Set(机械, new[] { 风, 草 }, 火, 武, 电);
            Set(风, new[] { 草, 武 }, 机械, 电);
            Set(电, new[] { 水, 机械, 风 }, 土, 草);
            Set(土, new[] { 火, 电 }, 水, 草, 武);
            Set(龙, new[] { 火, 水, 草, 电, 龙 }, 光);
            return Stamp(new RuleSet("FiveKingsV1", formations, roles, matrix));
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
