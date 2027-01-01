using System;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public class DataTests
    {
        [Test]
        public void CompleteRosterAndFingerprints()
        {
            var json = RosterFile.Read();
            var catalog = CatalogReader.Parse(json);
            CollectionAssert.AreEquivalent(Enumerable.Range(1001, 13).Concat(new[] { 9001, 9002 }), catalog.Keys);
            Assert.AreEqual("诺亚", catalog[1001].Name);
            Assert.AreEqual(496, catalog[1001].OfficialPetId);
            Assert.AreEqual(Element.超能, catalog[1001].Element);
            Assert.AreEqual(6430, catalog[1001].BasicPower);
            Assert.AreEqual(new RateBonuses(200, 0, 200, 0, 0, 600), catalog[1001].InnateRatesBP);
            foreach (var defense in new[] { Stat.PDef, Stat.MDef, Stat.SDef })
                Assert.AreEqual(0, catalog[1008].BaseStats[(int)defense]);
            Assert.IsTrue(catalog.Values.All(u => u.OfficialPetId.HasValue && u.OfficialPetId.Value > 0));
            Assert.IsNull(CatalogReader.Parse(json.Replace("\"officialPetId\": 496", "\"officialPetId\": null"))[1001].OfficialPetId);
            Assert.IsTrue(catalog[9002].IsBoss);
            Assert.AreEqual(64, catalog.Fingerprint.Length);
            Assert.AreNotEqual(catalog.Fingerprint, CatalogReader.Parse(json + "\n").Fingerprint);
            var rules = RuleSetFactory.CreateFiveKingsV1();
            Assert.AreEqual(64, rules.Fingerprint.Length);
            Assert.AreEqual(rules.Fingerprint, RuleSetFactory.Stamp(rules).Fingerprint);
            Assert.AreEqual("ClassicBaseV2", rules.Version);
            Assert.AreEqual(6000, rules.DamageScaleBP);
            Assert.IsFalse(rules.Snapshot.Contains(" "));
        }

        [Test]
        public void ParsesBossOnlyEffectLimit()
        {
            var json = RosterFile.Read().Replace("\"powerBP\": 10500",
                "\"powerBP\": 10500, \"condition\": \"targetIsBoss\", \"maxTriggers\": 99");
            var effect = CatalogReader.Parse(json)[1001].NormalSkill.Effects[0];
            Assert.AreEqual(Condition.TargetIsBoss, effect.Condition);
            Assert.AreEqual(99, effect.MaxTriggers);
        }

        [TestCase("\"id\": 1002", "\"id\": 1001", "[1].id")]
        [TestCase("\"id\": 1001", "\"id\": 1, \"id\": 2", "[0].id")]
        [TestCase("\"超能\"", "\"神灵\"", "[0].element")]
        [TestCase("\"魔法\"", "\"0\"", "[0].role")]
        [TestCase("\"hp\": 4934", "\"hp\": 4934.0", "[0].baseStats.hp")]
        [TestCase("\"hp\": 4934", "\"hp\": \"4934\"", "[0].baseStats.hp")]
        [TestCase("\"hp\": 4934", "\"hp\": 100001", "[0].baseStats.hp")]
        [TestCase("\"hp\": 4934", "\"hp\": 0", "[0].baseStats.hp")]
        [TestCase("\"speed\": 192", "\"other\": 192", "[0].baseStats.other")]
        [TestCase("\"speed\": 192", "\"speed\": 0", "[0].baseStats.speed")]
        [TestCase("\"pAtk\": 2000", "\"pAtk\": 0", "[0].baseStats.pAtk")]
        [TestCase("\"pDef\": 860", "\"pDef\": -1", "[0].baseStats.pDef")]
        [TestCase("\"mDef\": 2953", "\"mDef\": -1", "[0].baseStats.mDef")]
        [TestCase("\"sDef\": 0", "\"sDef\": -1", "[0].baseStats.sDef")]
        [TestCase("\"basicPower\": 6430", "\"basicPower\": -1", "[0].basicPower")]
        [TestCase("\"basicPower\": 6430", "\"basicPower\": 100001", "[0].basicPower")]
        [TestCase("\"basicPower\": 6430", "\"basicPower\": \"6430\"", "[0].basicPower")]
        [TestCase("\"hit\": 200,", "", "[0].innateRatesBP.hit")]
        [TestCase("\"break\": 600", "\"pierce\": 600", "[0].innateRatesBP.pierce")]
        [TestCase("\"crit\": 200", "\"crit\": 10001", "[0].innateRatesBP.crit")]
        [TestCase("\"antiCrit\": 0", "\"antiCrit\": -1", "[0].innateRatesBP.antiCrit")]
        [TestCase("\"block\": 0", "\"block\": 0.5", "[0].innateRatesBP.block")]
        [TestCase("\"era\":", "\"newField\": 0, \"era\":", "[0].newField")]
        [TestCase("\"isBoss\": false", "\"isBoss\": 0", "[0].isBoss")]
        [TestCase("\"type\": \"damage\"", "\"type\": \"damage\", \"condition\": \"onHit\"", "[0].normalSkill.effects[0].condition")]
        [TestCase("\"target\": \"self\"", "\"target\": \"self\", \"condition\": \"targetIsBoss\"", "[0].normalSkill.effects[1].condition")]
        [TestCase("\"powerBP\": 10500", "\"powerBP\": 10500, \"maxTriggers\": -1", "[0].normalSkill.effects[0].maxTriggers")]
        [TestCase("\"powerBP\": 10500", "\"powerBP\": 10500, \"maxTriggers\": 100", "[0].normalSkill.effects[0].maxTriggers")]
        [TestCase("\"target\": \"enemy\"", "\"target\": \"self\"", "[0].normalSkill.effects[0].target")]
        [TestCase("\"channel\": \"magic\"", "\"channel\": \"Magic\"", "[0].normalSkill.effects[0].channel")]
        [TestCase("\"powerBP\": 10500", "\"powerBP\": 30001", "[0].normalSkill.effects[0].powerBP")]
        [TestCase("\"powerBP\": 10500", "\"powerBP\": 1, \"turns\": 2", "[0].normalSkill.effects[0].turns")]
        [TestCase("\"turns\": 3", "\"turns\": 11", "[0].normalSkill.effects[1].turns")]
        [TestCase("\"amount\": -25", "\"amount\": 0", "[1].superSkill.effects[1].amount")]
        [TestCase("\"hook\": \"battleStart\"", "\"hook\": \"cast\"", "[3].passive[0].hook")]
        public void InvalidRosterReportsExactLocation(string original, string replacement, string path)
        {
            string source = RosterFile.Read();
            int offset = source.IndexOf(original, StringComparison.Ordinal);
            Assert.GreaterOrEqual(offset, 0);
            string invalid = source.Remove(offset, original.Length).Insert(offset, replacement);
            var error = Assert.Throws<FormatException>(() => CatalogReader.Parse(invalid));
            StringAssert.Contains(path, error.Message);
        }

        [TestCase("")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("[null]")]
        [TestCase("[1]")]
        public void RejectsInvalidRoot(string json) => Assert.Throws<FormatException>(() => CatalogReader.Parse(json));

        private static string FileEntry(string path, long bytes = 10) =>
            "{\"path\":\"" + path + "\",\"bytes\":" + bytes + ",\"sha256\":\"" + new string('f', 64) + "\"}";

        private static string Pack(string id, params string[] entries) =>
            "{\"schema\":1,\"pack\":\"" + id + "\",\"files\":[" + string.Join(",", entries) + "]}";

        [Test]
        public void ManifestSizeHashAndPriority()
        {
            var standard = ManifestReader.Parse(Pack("base", FileEntry("units/1001/avatar.png", 33554432)));
            Assert.AreEqual(33554432, standard.Files.Single().Bytes);
            var first = ManifestReader.Parse(Pack("one"));
            var last = ManifestReader.Parse(Pack("two"));
            CollectionAssert.AreEqual(new[] { last, first, standard }, ManifestReader.Candidates(standard, new[] { first, last }));
            Assert.Throws<ArgumentException>(() => ManifestReader.Candidates(standard, new[] { first, first }));
            Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("base", FileEntry("a", 33554433))));
            Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("base", FileEntry("a", -1))));
            Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("base", FileEntry("a").Replace("ff", "gg"))));
            Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("../bad")));
        }

        [TestCase("/abs")]
        [TestCase("C:/test")]
        [TestCase("C:relative")]
        [TestCase("../escape")]
        [TestCase("units/../a")]
        [TestCase("units/./a")]
        [TestCase("units//a")]
        [TestCase("units\\\\a")]
        [TestCase("units/.. /a")]
        [TestCase("file:stream")]
        [TestCase("NUL.png")]
        public void RejectsUnsafePath(string path) => Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("base", FileEntry(path))));

        [TestCase("a/b", "a/b")]
        [TestCase("a/b", "A/B")]
        [TestCase("a/b", "A/c")]
        [TestCase("a/b", "a")]
        [TestCase("a", "a/b")]
        public void RejectsPathConflicts(string first, string second) =>
            Assert.Throws<FormatException>(() => ManifestReader.Parse(Pack("base", FileEntry(first), FileEntry(second))));

        [Test]
        public void FrameClockAndFallback()
        {
            var frames = FrameEventsReader.Parse("{\"fps\":24,\"frameCount\":24,\"superCutinFrame\":2,\"sfxFrame\":2,\"hitFrame\":2,\"extraHitFrames\":[16]}");
            CollectionAssert.AreEqual(new[] { FrameKind.SuperCutin, FrameKind.Sfx, FrameKind.Hit, FrameKind.Hit },
                frames.Between(1, 16).Select(marker => marker.kind));
            Assert.IsEmpty(frames.Between(2, 15));
            var fallback = FrameEventsReader.ParseOrFallback(null);
            Assert.AreEqual((10, 4, (int?)2), (fallback.Fps, fallback.FrameCount, fallback.HitFrame));
            Assert.IsNull(FrameEventsReader.Parse("{\"fps\":60,\"frameCount\":600,\"hitFrame\":null}").HitFrame);
        }

        [TestCase("\"fps\":0,\"frameCount\":1")]
        [TestCase("\"fps\":61,\"frameCount\":1")]
        [TestCase("\"fps\":1,\"frameCount\":601")]
        [TestCase("\"fps\":1,\"frameCount\":0")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"sfxFrame\":3")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"hitFrame\":-1")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"extraHitFrames\":[1]")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"hitFrame\":1,\"extraHitFrames\":[1]")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"hitFrame\":0,\"extraHitFrames\":[2,1]")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"hitFrame\":0,\"extraHitFrames\":[1,1]")]
        [TestCase("\"fps\":1,\"frameCount\":3,\"hitFrame\":0,\"extraHitFrames\":[3]")]
        [TestCase("\"fps\":1.0,\"frameCount\":1")]
        [TestCase("\"fps\":1,\"frameCount\":1,")]
        [TestCase("\"fps\":01,\"frameCount\":1")]
        [TestCase("'fps':1,'frameCount':1")]
        [TestCase("\"fps\":1,/*x*/\"frameCount\":1")]
        public void RejectsInvalidFrames(string fields) => Assert.Throws<FormatException>(() => FrameEventsReader.Parse("{" + fields + "}"));

        [Test]
        public void BattleResultFlashPackHasCompleteTimelinesAndButtonStates()
        {
            const string folder = "ExternalData/packs/base/ui/battle/settlement/flash";
            if (!Directory.Exists(folder)) return; // External packs are distributed separately.

            SpriteAtlasData Read(string name)
            {
                var atlas = AtlasReader.ParseAtlas(File.ReadAllText(Path.Combine(folder, name + ".json")));
                Assert.IsTrue(File.Exists(Path.Combine(folder, atlas.Image)), atlas.Image);
                return atlas;
            }

            var art = Read("panels").Sprites;
            foreach (string panel in new[] { "win", "lose", "exp", "item" })
            {
                string prefix = "result_" + panel + "_";
                Assert.IsTrue(art.ContainsKey(prefix + "base"));
                var normal = art[prefix + "ok"];
                foreach (string state in new[] { "over", "down" })
                    Assert.AreEqual((normal.W, normal.H), (art[prefix + state].W, art[prefix + state].H));
            }
            foreach (string key in new[] { "regular", "level", "empty", "socket", "drop", "blue", "gold" })
                Assert.IsTrue(art.ContainsKey("result_" + key), key);

            foreach (var (name, pages, fps, frames) in new[] { ("win", 4, 25, 80), ("lose", 1, 24, 53), ("exp", 1, 25, 14) })
            {
                var clips = Enumerable.Range(0, pages).Select(i => Read(name + i).Clips["play"]).ToList();
                Assert.AreEqual(frames, clips.Sum(c => c.Frames.Count), name);
                Assert.IsTrue(clips.All(c => c.Timing.Fps == fps && c.SourceWidth == 1920 && c.SourceHeight == 1120), name);
            }
        }

        [Test]
        public void AtlasReaderParsesOptionalMovieLayoutAndPpu()
        {
            const string json = "{\"schemaVersion\":2,\"image\":\"a.png\",\"width\":64,\"height\":64,\"clips\":{"
                + "\"play\":{\"fps\":25,\"frameCount\":1,\"superCutinFrame\":null,\"sfxFrame\":null,\"hitFrame\":null,"
                + "\"extraHitFrames\":[],\"sourceSize\":[64,64],\"refHeight\":64,\"movieLayout\":\"center\",\"ppu\":29.246,"
                + "\"frames\":[{\"rect\":[0,0,64,64],\"pivot\":[0.5,0.5]}]}},\"sprites\":{}}";
            var atlas = AtlasReader.ParseAtlas(json);
            Assert.AreEqual("center", atlas.Clips["play"].MovieLayout);
            Assert.AreEqual(29.246f, atlas.Clips["play"].PixelsPerUnit, 0.001f);
            Assert.Throws<FormatException>(() => AtlasReader.ParseAtlas(json.Replace("29.246", "0")));
            Assert.Throws<FormatException>(() => AtlasReader.ParseAtlas(json.Replace("\"ppu\":29.246", "\"unknown\":1")));

            string basePack = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "ExternalData", "packs", "base");
            if (System.IO.Directory.Exists(basePack))
            {
                string[] visionPaths =
                {
                    "units/9901/actions_atlas.json", "units/9902/actions_atlas.json", "units/9903/actions_atlas.json",
                    "units/9904/actions_atlas.json", "units/9905/actions_atlas.json", "units/9906/actions_atlas.json",
                    "vfx/battlemovies/vision1308_cut.json", "vfx/battlemovies/vision1339_cut.json",
                    "vfx/battlemovies/vision1369_fx.json", "vfx/battlemovies/vision1448_cut.json"
                };
                foreach (string rel in visionPaths)
                {
                    string full = System.IO.Path.Combine(basePack, rel);
                    if (!System.IO.File.Exists(full)) continue;
                    var parsed = AtlasReader.ParseAtlas(System.IO.File.ReadAllText(full));
                    Assert.IsNotEmpty(parsed.Clips, rel);
                }
            }
        }
    }
}
