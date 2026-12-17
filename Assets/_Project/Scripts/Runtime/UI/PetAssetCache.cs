using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Shared runtime sprite cache & catalog helper for WorldScene panels (Bag, Warehouse, Tactics, Reward Modal).
    /// Loads official pet avatars/portraits lazily from ExternalData/packs/base/units/{unitId}/ and disposes on destroy.
    /// </summary>
    public sealed class PetAssetCache : MonoBehaviour
    {
        readonly Dictionary<int, Sprite> avatarCache = new();
        readonly Dictionary<int, Sprite> portraitCache = new();
        readonly List<UnityEngine.Object> runtimeOwned = new();

        static RuleSet cachedRules;
        public static RuleSet ClassicRules => cachedRules ??= RuleSetFactory.CreateFiveKingsV1();

        public sealed class PetDictionaryBio
        {
            public int UnitId, OfficialPetId;
            public string Name, Height, Weight, Favour, BirthPlace, Desc;
        }

        static PetDictionaryBio[] bios;

        public static PetDictionaryBio GetPetBio(int unitId, int officialPetId = 0)
        {
            if (bios == null)
            {
                const string file = "pet-dictionary-bio.json";
                // The standalone Mono test runner has no Unity native path bindings.
                string path = Path.Combine("Assets", "_Project", "Configs", file);
                if (!File.Exists(path)) path = UnityBioPath(file);
                bios = File.Exists(path)
                    ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))["entries"].ToObject<PetDictionaryBio[]>()
                    : Array.Empty<PetDictionaryBio>();
            }
            var match = Array.Find(bios, p => p.UnitId == unitId);
            return match ?? (officialPetId > 0 ? Array.Find(bios, p => p.OfficialPetId == officialPetId) : null);
        }

        // Isolate Unity native calls from the headless dictionary lookup.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static string UnityBioPath(string file)
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", file);
            return File.Exists(path) ? path : Path.Combine(Application.streamingAssetsPath, file);
        }

        void OnDestroy()
        {
            for (int i = runtimeOwned.Count - 1; i >= 0; i--)
                if (runtimeOwned[i] != null) Destroy(runtimeOwned[i]);
            runtimeOwned.Clear();
            avatarCache.Clear();
            portraitCache.Clear();
        }

        public Sprite GetAvatar(int unitId)
        {
            if (unitId <= 0) return null;
            if (avatarCache.TryGetValue(unitId, out var cached)) return cached;
            var sp = LoadExternalSprite($"units/{unitId}/avatar.png") ?? LoadExternalSprite($"units/{unitId}/portrait.png");
            avatarCache[unitId] = sp;
            return sp;
        }

        public Sprite GetPortrait(int unitId)
        {
            if (unitId <= 0) return null;
            if (portraitCache.TryGetValue(unitId, out var cached)) return cached;
            var sp = LoadExternalSprite($"units/{unitId}/portrait.png") ?? GetAvatar(unitId);
            portraitCache[unitId] = sp;
            return sp;
        }

        Sprite LoadExternalSprite(string relativePath)
        {
            string fullPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                runtimeOwned.Add(tex);
                runtimeOwned.Add(sp);
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PetAssetCache] Failed to load '{fullPath}': {e.Message}");
                return null;
            }
        }

        public static UnitTemplate GetTemplate(int unitId)
        {
            var cat = GameFlowManager.Instance?.FullUnitCatalog;
            if (cat != null && cat.TryGetValue(unitId, out var u)) return u;
            return null;
        }

        public static string GetPetName(OwnedPetInstance pet)
        {
            if (pet == null) return "";
            if (!string.IsNullOrWhiteSpace(pet.Nickname)) return pet.Nickname;
            var tpl = GetTemplate(pet.UnitId);
            return tpl != null ? tpl.Name : ClassicStarterIds.GetDisplayName(pet.UnitId);
        }

        public static int ComputeCombatPower(OwnedPetInstance pet)
        {
            if (pet == null) return 0;
            var tpl = GetTemplate(pet.UnitId);
            if (tpl == null) return 1000 + pet.Level * 20;
            int hp = tpl.BaseStats[(int)Stat.Hp];
            int atk = Math.Max(tpl.BaseStats[(int)Stat.PAtk], tpl.BaseStats[(int)Stat.MAtk]);
            int def = (tpl.BaseStats[(int)Stat.PDef] + tpl.BaseStats[(int)Stat.MDef] + tpl.BaseStats[(int)Stat.SDef]) / 3;
            int satk = tpl.BaseStats[(int)Stat.SAtk];
            int spd = tpl.BaseStats[(int)Stat.Speed];
            double raw = hp * 0.45 + atk * 0.75 + satk * 0.45 + def * 0.55 + spd * 2.0;
            double levelFactor = 0.45 + 0.55 * (Math.Max(1, pet.Level) / 100.0);
            double talentFactor = Math.Max(8000, pet.TalentBP) / 10000.0;
            return Math.Max(500, (int)Math.Round(raw * levelFactor * talentFactor));
        }

        /// <summary>
        /// Computes theoretical Extreme Combat Power (极限战斗力) for a pet template under the
        /// exact same combat power formula at max level (default 100) and max talent (王者无敌 = 11500 BP).
        /// </summary>
        public static int ComputeExtremeCombatPower(int unitId, int maxLevel = 100, int maxTalentBP = 11500)
        {
            var tpl = GetTemplate(unitId);
            if (tpl == null) return 1000 + Math.Max(1, maxLevel) * 20;
            int hp = tpl.BaseStats[(int)Stat.Hp];
            int atk = Math.Max(tpl.BaseStats[(int)Stat.PAtk], tpl.BaseStats[(int)Stat.MAtk]);
            int def = (tpl.BaseStats[(int)Stat.PDef] + tpl.BaseStats[(int)Stat.MDef] + tpl.BaseStats[(int)Stat.SDef]) / 3;
            int satk = tpl.BaseStats[(int)Stat.SAtk];
            int spd = tpl.BaseStats[(int)Stat.Speed];
            double raw = hp * 0.45 + atk * 0.75 + satk * 0.45 + def * 0.55 + spd * 2.0;
            double levelFactor = 0.45 + 0.55 * (Math.Max(1, maxLevel) / 100.0);
            double talentFactor = Math.Max(8000, maxTalentBP) / 10000.0;
            return Math.Max(500, (int)Math.Round(raw * levelFactor * talentFactor));
        }

        public static int ComputeSpeed(OwnedPetInstance pet)
        {
            if (pet == null) return 0;
            var tpl = GetTemplate(pet.UnitId);
            return tpl != null ? tpl.BaseStats[(int)Stat.Speed] : 180;
        }

        public static string GetFormationName(string formationId) => formationId switch
        {
            "P" => "物攻阵",
            "M" => "魔攻阵",
            "G" => "格挡阵",
            "C" => "暴击阵",
            "E" => "闪避阵",
            "H" => "命中阵",
            "D" => "物防阵",
            "S" => "超攻阵",
            "W" => "智慧阵",
            "Q" => "奇迹阵",
            _ => formationId
        };

        public static string GetFormationBonusDesc(string formationId) => formationId switch
        {
            "P" => "全阵物攻 +20%",
            "M" => "全阵魔攻 +20%",
            "G" => "全阵格挡 +10%",
            "C" => "全阵暴击 +20%",
            "E" => "全阵闪避 +15%",
            "H" => "全阵命中 +20%",
            "D" => "全阵物防 +20%",
            "S" => "全阵超攻 +10%",
            "W" => "暴击闪避 +10%",
            "Q" => "全属性 +5%",
            _ => ""
        };

        public static Color GetElementColor(Element element) => element switch
        {
            Element.火 => new Color(0.95f, 0.36f, 0.24f, 1f),
            Element.水 => new Color(0.24f, 0.65f, 0.98f, 1f),
            Element.草 => new Color(0.28f, 0.78f, 0.36f, 1f),
            Element.光 => new Color(0.98f, 0.84f, 0.30f, 1f),
            Element.暗 => new Color(0.58f, 0.34f, 0.84f, 1f),
            Element.武 => new Color(0.86f, 0.44f, 0.22f, 1f),
            Element.机械 => new Color(0.54f, 0.68f, 0.78f, 1f),
            Element.风 => new Color(0.32f, 0.86f, 0.72f, 1f),
            Element.电 => new Color(0.98f, 0.76f, 0.16f, 1f),
            Element.土 => new Color(0.76f, 0.56f, 0.32f, 1f),
            Element.龙 => new Color(0.88f, 0.52f, 0.18f, 1f),
            _ => Color.white
        };
    }
}
