using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Reusable out-of-battle official Flash formation pet hover tooltip
    /// built from formation/formation_tip (NewFormationTipRes + DetialModuleRes + StarGodModuleRes + SkillMcSkillIconRes).
    /// Displays full stats, talent tier, equipped StarGods (or "无") for both allies and enemies,
    /// and Option-A direct skill icons + descriptions on a single hover.
    /// </summary>
    internal sealed class FormationPetTooltip
    {
        const float Width = 428f;
        const float PadX = 14f;
        const float InnerW = Width - PadX * 2f;
        const int MaxStarSlots = 8;

        readonly RectTransform parent;
        readonly PetAssetCache cache;
        readonly RectTransform cardRt;
        readonly TextMeshProUGUI titleLbl;
        readonly RectTransform detailBoxRt;
        readonly TextMeshProUGUI detailLbl;
        readonly RectTransform starBarRt;
        readonly TextMeshProUGUI starEmptyLbl;
        readonly Image[] starIcons = new Image[MaxStarSlots];
        readonly TextMeshProUGUI[] starLevels = new TextMeshProUGUI[MaxStarSlots];
        readonly RectTransform skillTrayRt;
        readonly Image normalIconImg;
        readonly TextMeshProUGUI normalLbl;
        readonly Image superIconImg;
        readonly TextMeshProUGUI superLbl;
        readonly Sprite iconPhys, iconMagic, iconSuper;
        readonly Dictionary<int, Sprite> starSpriteCache = new();

        internal FormationPetTooltip(RectTransform parent, PetAssetCache cache)
        {
            this.parent = parent;
            this.cache = cache;

            var tipBg = cache?.LoadExternalSprite("ui/formation_tip/tip_bg.png", border: new Vector4(24, 24, 24, 24));
            var detailBox = cache?.LoadExternalSprite("ui/formation_tip/detail_box.png", border: new Vector4(20, 20, 20, 20));
            var starBar = cache?.LoadExternalSprite("ui/formation_tip/stargod_bar.png");
            var skillTray = cache?.LoadExternalSprite("ui/formation_tip/skill_tray.png", border: new Vector4(24, 24, 24, 24));
            iconPhys = cache?.LoadExternalSprite("ui/formation_tip/icon_phys.png");
            iconMagic = cache?.LoadExternalSprite("ui/formation_tip/icon_magic.png");
            iconSuper = cache?.LoadExternalSprite("ui/formation_tip/icon_super.png");

            cardRt = CreateBox(parent, "FormationPetTooltip", Width, 480f);
            cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0f, 1f);
            var cardImg = cardRt.gameObject.AddComponent<Image>();
            cardImg.raycastTarget = false;
            if (tipBg != null)
            {
                cardImg.sprite = tipBg;
                cardImg.type = Image.Type.Sliced;
                cardImg.color = Color.white;
            }
            else
            {
                cardImg.color = new Color32(24, 18, 66, 242);
            }

            // 1. Centered white title
            titleLbl = CreateTopLabel(cardRt, "Title", PadX, 10f, InnerW, 34f, 24f, Color.white, TextAlignmentOptions.Center, false);

            // 2. Official DetialModuleRes thin sky-blue framed stats block
            detailBoxRt = CreateTopBox(cardRt, "DetailBox", PadX, 48f, InnerW, 180f);
            var detailImg = detailBoxRt.gameObject.AddComponent<Image>();
            detailImg.raycastTarget = false;
            if (detailBox != null)
            {
                detailImg.sprite = detailBox;
                detailImg.type = Image.Type.Sliced;
                detailImg.color = Color.white;
            }
            else
            {
                detailImg.color = new Color32(34, 48, 96, 120);
            }
            detailLbl = CreateTopLabel(detailBoxRt, "DetailText", 14f, 10f, InnerW - 28f, 160f, 19f,
                new Color32(255, 226, 98, 255), TextAlignmentOptions.TopLeft, true);
            detailLbl.lineSpacing = 5f;

            // 3. Official StarGodModuleRes horizontal blue strip (always shown for both allies & enemies)
            starBarRt = CreateTopBox(cardRt, "StarGodBar", PadX, 236f, InnerW, 48f);
            var starBarImg = starBarRt.gameObject.AddComponent<Image>();
            starBarImg.raycastTarget = false;
            if (starBar != null)
            {
                starBarImg.sprite = starBar;
                starBarImg.color = Color.white;
            }
            else
            {
                starBarImg.color = new Color32(26, 48, 114, 210);
            }
            CreateTopLabel(starBarRt, "StarLabel", 12f, 10f, 70f, 28f, 20f, Color.white, TextAlignmentOptions.MidlineLeft, false, "星神：");
            starEmptyLbl = CreateTopLabel(starBarRt, "StarEmpty", 82f, 10f, InnerW - 94f, 28f, 19f,
                new Color32(198, 220, 255, 255), TextAlignmentOptions.MidlineLeft, false, "无");

            for (int i = 0; i < MaxStarSlots; i++)
            {
                var slotRt = CreateTopBox(starBarRt, "StarSlot" + i, 82f + i * 38f, 6f, 36f, 36f);
                var icon = slotRt.gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                starIcons[i] = icon;

                var lv = CreateTopLabel(slotRt, "Lv", -2f, 18f, 40f, 18f, 13f,
                    new Color32(255, 236, 96, 255), TextAlignmentOptions.BottomRight, false);
                starLevels[i] = lv;
                slotRt.gameObject.SetActive(false);
            }

            // 4. Official SkillMcSkillIconRes silver-blue glass tray (Option A: icons + direct skill text)
            skillTrayRt = CreateTopBox(cardRt, "SkillTray", PadX, 292f, InnerW, 176f);
            var darkBack = CreateTopBox(skillTrayRt, "SkillBack", 4f, 4f, InnerW - 8f, 168f);
            darkBack.anchorMin = Vector2.zero;
            darkBack.anchorMax = Vector2.one;
            darkBack.offsetMin = new Vector2(4f, 4f);
            darkBack.offsetMax = new Vector2(-4f, -4f);
            var darkBackImg = darkBack.gameObject.AddComponent<Image>();
            darkBackImg.color = new Color(0.05f, 0.09f, 0.24f, 0.72f);
            darkBackImg.raycastTarget = false;

            var trayImg = skillTrayRt.gameObject.AddComponent<Image>();
            trayImg.raycastTarget = false;
            if (skillTray != null)
            {
                trayImg.sprite = skillTray;
                trayImg.type = Image.Type.Sliced;
                trayImg.color = new Color(0.72f, 0.82f, 0.96f, 0.90f);
            }
            else
            {
                trayImg.color = new Color32(42, 76, 136, 220);
            }

            var normIconRt = CreateTopBox(skillTrayRt, "NormalIcon", 12f, 12f, 56f, 56f);
            normalIconImg = normIconRt.gameObject.AddComponent<Image>();
            normalIconImg.preserveAspect = true;
            normalIconImg.raycastTarget = false;
            normalLbl = CreateTopLabel(skillTrayRt, "NormalText", 76f, 12f, InnerW - 88f, 64f, 18f,
                new Color32(244, 248, 255, 255), TextAlignmentOptions.TopLeft, true);

            var supIconRt = CreateTopBox(skillTrayRt, "SuperIcon", 12f, 84f, 56f, 56f);
            superIconImg = supIconRt.gameObject.AddComponent<Image>();
            superIconImg.preserveAspect = true;
            superIconImg.raycastTarget = false;
            superLbl = CreateTopLabel(skillTrayRt, "SuperText", 76f, 84f, InnerW - 88f, 64f, 18f,
                new Color32(244, 248, 255, 255), TextAlignmentOptions.TopLeft, true);

            cardRt.gameObject.SetActive(false);
        }

        internal void ShowEnemy(RectTransform anchor, CultivationV1Catalog v1, UnitTemplate unit, int level)
        {
            if (unit == null) return;
            PetSnapshotV1 snap = null;
            if (v1 != null && v1.Pets.TryGetValue(unit.Id, out var petDef))
            {
                snap = PetStatCalculatorV1.Compute(v1, new OwnedPetInstance
                {
                    UnitId = unit.Id,
                    Level = level,
                    TalentValues = Enumerable.Repeat(15, 8).ToArray(),
                    BoundPotentialId = petDef.RecPotential
                });
            }
            int maxHp = snap != null ? snap.Final[6] : unit.BaseStats[(int)Stat.Hp];
            ShowCore(anchor, unit, level, maxHp, maxHp, snap, null);
        }

        internal void ShowOwned(RectTransform anchor, CultivationV1Catalog v1, PlayerSaveProfile save,
            UnitTemplate unit, OwnedPetInstance pet)
        {
            if (unit == null || pet == null) return;
            PetSnapshotV1 snap = v1 != null && v1.Pets.ContainsKey(pet.UnitId)
                ? PetStatCalculatorV1.ComputeFromSave(v1, save, pet.InstanceId)
                : null;
            int maxHp = snap != null ? snap.Final[6] : Mathf.Max(1, pet.CurrentHp);
            int curHp = Mathf.Clamp(pet.CurrentHp > 0 ? pet.CurrentHp : maxHp, 0, maxHp);

            List<StarGodInstance> equipped = null;
            if (save != null && pet.EquippedStarGodIds != null && pet.EquippedStarGodIds.Count > 0)
            {
                var map = save.OwnedStarGods.ToDictionary(s => s.InstanceId);
                equipped = new List<StarGodInstance>();
                foreach (var sid in pet.EquippedStarGodIds)
                {
                    if (!string.IsNullOrEmpty(sid) && map.TryGetValue(sid, out var star) && !star.CultivationQuarantined)
                        equipped.Add(star);
                }
            }
            ShowCore(anchor, unit, pet.Level, curHp, maxHp, snap, equipped);
        }

        void ShowCore(RectTransform anchor, UnitTemplate unit, int level, int curHp, int maxHp,
            PetSnapshotV1 snap, IReadOnlyList<StarGodInstance> stars)
        {
            titleLbl.text = $"{unit.Name}  Lv.{level}";

            int speed = snap != null ? snap.Final[7] : unit.BaseStats[(int)Stat.Speed];
            int power = snap != null ? snap.CurrentPower : unit.BasicPower;
            int extreme = snap != null ? snap.ExtremePower : unit.BasicPower;
            string tier = snap != null ? PetStatCalculator.TierName(snap.Tier) : "百里挑一";

            string detailText =
                $"职业：{unit.Role}\n" +
                $"属性：{unit.Element}\n" +
                $"生命：{curHp}/{maxHp}\n" +
                $"速度：{speed}\n" +
                $"战斗力：{power}\n" +
                $"极限战斗力：{extreme}\n" +
                $"天赋：{tier}";
            detailLbl.text = detailText;
            float detailTextH = Mathf.Ceil(detailLbl.GetPreferredValues(detailText, InnerW - 28f, Mathf.Infinity).y + 4f);
            float detailBoxH = detailTextH + 20f;
            detailLbl.rectTransform.sizeDelta = new Vector2(InnerW - 28f, detailTextH);
            detailBoxRt.sizeDelta = new Vector2(InnerW, detailBoxH);

            float y = 48f + detailBoxH + 8f;

            // StarGod row (always shown for both allies & enemies)
            starBarRt.anchoredPosition = new Vector2(PadX, -y);
            int shownStars = 0;
            if (stars != null)
            {
                for (int i = 0; i < stars.Count && shownStars < MaxStarSlots; i++)
                {
                    var st = stars[i];
                    var sp = ResolveStarIcon(st.ConfigId);
                    starIcons[shownStars].sprite = sp;
                    starIcons[shownStars].color = sp != null ? Color.white : new Color32(255, 224, 96, 220);
                    starLevels[shownStars].text = $"Lv.{st.Level}";
                    starIcons[shownStars].gameObject.SetActive(true);
                    shownStars++;
                }
            }
            for (int i = shownStars; i < MaxStarSlots; i++)
                starIcons[i].gameObject.SetActive(false);
            starEmptyLbl.gameObject.SetActive(shownStars == 0);
            y += starBarRt.sizeDelta.y + 8f;

            // Skills glass tray (Option A: official skill icons + real V1 descriptions)
            var normal = ClassicSkillBook.Describe(unit, false);
            var super = ClassicSkillBook.Describe(unit, true);
            bool magic = unit.Role is Role.魔法 or Role.治疗 || PetBagPanelController.UsesMagicCard(normal);
            normalIconImg.sprite = magic ? (iconMagic ?? iconPhys) : (iconPhys ?? iconMagic);
            normalIconImg.enabled = normalIconImg.sprite != null;
            superIconImg.sprite = iconSuper;
            superIconImg.enabled = superIconImg.sprite != null;

            string normText = ClassicSkillBook.Resolve(unit, false).Technique == Technique.UndyingStar
                ? $"<color=#FFE27A>普攻 · {normal.Name}</color>\n<color=#FFE27A>被动</color> {normal.LoreDescription}"
                : $"<color=#FFE27A>普攻 · {normal.Name}</color>\n{normal.LoreDescription}";
            string supText = $"<color=#FFE27A>超杀 · {super.Name}</color>\n{super.LoreDescription}";

            normalLbl.text = normText;
            superLbl.text = supText;

            float skillTextW = InnerW - 88f;
            float normH = Mathf.Max(56f, Mathf.Ceil(normalLbl.GetPreferredValues(normText, skillTextW, Mathf.Infinity).y + 4f));
            float supH = Mathf.Max(56f, Mathf.Ceil(superLbl.GetPreferredValues(supText, skillTextW, Mathf.Infinity).y + 4f));

            const float padTop = 12f, rowGap = 10f, padBottom = 12f;
            normalIconImg.rectTransform.anchoredPosition = new Vector2(12f, -padTop);
            normalLbl.rectTransform.anchoredPosition = new Vector2(76f, -padTop);
            normalLbl.rectTransform.sizeDelta = new Vector2(skillTextW, normH);

            float supY = padTop + normH + rowGap;
            superIconImg.rectTransform.anchoredPosition = new Vector2(12f, -supY);
            superLbl.rectTransform.anchoredPosition = new Vector2(76f, -supY);
            superLbl.rectTransform.sizeDelta = new Vector2(skillTextW, supH);

            float trayH = supY + supH + padBottom;
            skillTrayRt.anchoredPosition = new Vector2(PadX, -y);
            skillTrayRt.sizeDelta = new Vector2(InnerW, trayH);

            float totalH = y + trayH + 14f;
            cardRt.sizeDelta = new Vector2(Width, totalH);

            Position(anchor);
            cardRt.SetAsLastSibling();
            cardRt.gameObject.SetActive(true);
        }

        void Position(RectTransform anchor)
        {
            var center = parent.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
            var bounds = parent.rect;
            var size = cardRt.rect.size;
            float offset = anchor.rect.width * 0.5f + 10f;
            float x = center.x + offset;
            if (x + size.x > bounds.xMax - 14f) x = center.x - offset - size.x;
            cardRt.localPosition = new Vector3(
                Mathf.Clamp(x, bounds.xMin + 14f, bounds.xMax - size.x - 14f),
                Mathf.Clamp(center.y + size.y * 0.5f, bounds.yMin + size.y + 14f, bounds.yMax - 14f),
                0f);
        }

        Sprite ResolveStarIcon(int configId)
        {
            if (starSpriteCache.TryGetValue(configId, out var cached)) return cached;
            Sprite sp = cache?.GetStarClip(configId)?.Sample(0, null)
                ?? cache?.LoadExternalSprite($"ui/icons/stargods/sg_{configId}.png");
            return starSpriteCache[configId] = sp;
        }

        internal void Hide() => cardRt.gameObject.SetActive(false);

        static RectTransform CreateBox(Transform parent, string name, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static RectTransform CreateTopBox(Transform parent, string name, float x, float yFromTop, float w, float h)
        {
            var rt = CreateBox(parent, name, w, h);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
            return rt;
        }

        static TextMeshProUGUI CreateTopLabel(Transform parent, string name, float x, float yFromTop, float w, float h,
            float size, Color color, TextAlignmentOptions align, bool wrap, string initial = "")
        {
            var rt = CreateTopBox(parent, name, x, yFromTop, w, h);
            var lbl = rt.gameObject.AddComponent<TextMeshProUGUI>();
            lbl.fontSize = size;
            lbl.color = color;
            lbl.alignment = align;
            lbl.enableWordWrapping = wrap;
            lbl.raycastTarget = false;
            lbl.text = initial;
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.02f, 0.05f, 0.14f, 0.94f), outlineWidth: 0.14f, withShadow: false);
            return lbl;
        }
    }
}
