using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Aoqi.Data
{
    public sealed class PetTemplateV1
    {
        public int OfficialPetId, ExpType, MaxLevel, BasicPower, RecPotential;
        public int? HeroSkillId;
        public string AttackChannel, Name, Element;
        public int Job;
        public decimal GrowthValue;
        public int[] BaseStats8, StarGodSlotLevels, SuitPotentials;
        public Dictionary<string, int> InnateHiddenBp;

        public int OpenSlots(int level) => StarGodSlotLevels.Count(x => x <= Math.Min(level, MaxLevel));
    }

    public sealed class StarGodV1
    {
        public sealed class Rank
        {
            public int Level, Value, BattlePower, Exp;
        }

        public int Id;
        public string Property, ValueKind, Quality;
        public int SupplyExp;
        public Rank[] Levels;
    }

    public sealed class HeroSkillV1
    {
        public sealed class Rule
        {
            public string Condition, CP;
            public decimal Z1, Z2;
        }

        public int Id;
        public string Name, Summary;
        public Rule[] Rules;
        public Dictionary<string, int> FixedBonus;
    }

    public sealed class CultivationV1Catalog
    {
        public string DataFingerprint => Fingerprint;
        public IReadOnlyDictionary<string, int[]> FormationCells { get; }
        public const string Version = "cultivation-v1";
        public const string Fingerprint = "48ca050fb699fad97800a948aaf8a5c2c34d64d5e8ef40f6120a62960356ca2b";
        const string ManifestHash = "71fa26a7768b89e352a9cfedd92051f98a265f7888111ad8768a4b0b34dd2710";

        // Saves, formations, battle entries and views all use UnitId. The frozen snapshot and
        // hero conditions use official IDs. Never fall back between these indices on a miss.
        public IReadOnlyDictionary<int, PetTemplateV1> Pets { get; }
        public IReadOnlyDictionary<int, PetTemplateV1> PetsByOfficialId { get; }
        public IReadOnlyDictionary<int, StarGodV1> Stars { get; }
        public IReadOnlyDictionary<int, HeroSkillV1> Heroes { get; }
        public IReadOnlyDictionary<string, Dictionary<string, int>> FormationBp { get; }
        public IReadOnlyList<int> HuntGold { get; }
        public JObject Potentials { get; }
        public JObject ElementMatrix { get; }

        readonly Dictionary<int, JToken> potentialItems;
        // Non-identity keys of this snapshot's roster. Keep the standalone loader independent
        // of world assets. BattleIdentityTests checks each mapping against the combined roster.
        static int UnitId(int officialId) => officialId switch
        {
            496 => 1001, 512 => 1002, 714 => 1003, 1013 => 1004, 739 => 1005,
            198 => 1006, 192 => 1007, 193 => 1008, 76 => 1009, 316 => 1010,
            381 => 1011, 309 => 1012, 366 => 1013, 551 => 9001, 471 => 9002,
            1007 => 2007, 1008 => 2008, 1003 => 2003, 1012 => 2012,
            _ => officialId
        };

        public string PotentialName(int id) => (string)potentialItems[id]["name"];
        public string PotentialEffect(int id, int level) =>
            (string)potentialItems[id]["levels"].Single(row => (int)row["level"] == level)["description"];

        static string Hash(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        public static CultivationV1Catalog Load(string directory) =>
            Load(name => File.ReadAllBytes(Path.Combine(directory, name)));

        public static CultivationV1Catalog Load(Func<string, byte[]> read)
        {
            const string name = "manifest-v1.json";
            var bytes = read(name) ?? throw new InvalidDataException(name);
            var manifest = JsonConvert.DeserializeObject<JObject>(Encoding.UTF8.GetString(bytes))
                ?? throw new InvalidDataException(name);
            if ((string)manifest["ruleVersion"] != Version || manifest["files"] is not JObject files || files.Count != 6)
                throw new InvalidDataException("Invalid ruleVersion or files in " + name);

            var input = new StringBuilder(Version + "\n");
            var data = new Dictionary<string, JToken>();
            foreach (string key in new[] { "element-matrix", "formations", "hero-skills", "pets", "potentials", "stargods" })
            {
                string file = key + "-v1.json";
                byte[] raw = read(file) ?? throw new InvalidDataException("Missing " + file);
                string hash = Hash(raw);
                if (hash != (string)files[file]?["sha256"])
                    throw new InvalidDataException("SHA-256 mismatch: " + file);
                input.Append(file).Append(' ').Append(hash).Append('\n');
                data.Add(key, JsonConvert.DeserializeObject<JToken>(Encoding.UTF8.GetString(raw),
                    new JsonSerializerSettings { FloatParseHandling = FloatParseHandling.Decimal }));
            }
            if (Fingerprint != (string)manifest["dataFingerprint"] ||
                Fingerprint != Hash(Encoding.UTF8.GetBytes(input.ToString())))
                throw new InvalidDataException("dataFingerprint mismatch");
            if (Hash(bytes) != ManifestHash) throw new InvalidDataException("SHA-256 mismatch: " + name);
            return new CultivationV1Catalog(data);
        }

        CultivationV1Catalog(Dictionary<string, JToken> data)
        {
            PetsByOfficialId = data["pets"].ToObject<PetTemplateV1[]>().ToDictionary(x => x.OfficialPetId);
            Pets = PetsByOfficialId.Values.ToDictionary(x => UnitId(x.OfficialPetId));
            HuntGold = data["stargods"]["huntGold"].ToObject<int[]>();
            Stars = data["stargods"]["items"].ToObject<StarGodV1[]>().ToDictionary(x => x.Id);
            Heroes = data["hero-skills"].ToObject<HeroSkillV1[]>().ToDictionary(x => x.Id);
            FormationCells = data["formations"].ToDictionary(x => (string)x["key"], x => x["cells"].ToObject<int[]>());
            FormationBp = data["formations"].ToDictionary(x => (string)x["key"],
                x => x["bonusBp"].ToObject<Dictionary<string, int>>());
            Potentials = (JObject)data["potentials"];
            potentialItems = Potentials["items"].ToDictionary(item => (int)item["id"]);
            ElementMatrix = (JObject)data["element-matrix"];
            foreach (var p in Pets.Values)
                if (p.BasicPower <= 0 || p.MaxLevel is < 1 or > 100 || p.BaseStats8.Length != 8 ||
                    p.InnateHiddenBp.Count != 6 || !p.SuitPotentials.Contains(p.RecPotential))
                    throw new InvalidDataException($"Invalid pet {p.OfficialPetId}");
        }
    }
}
