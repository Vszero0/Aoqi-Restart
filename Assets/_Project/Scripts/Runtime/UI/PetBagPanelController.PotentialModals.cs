using System;
using Aoqi.Core;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Economy = Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        const float ProfModalScale = 0.88f;
        static readonly Color32 ShortfallRed = new(255, 114, 102, 255);
        static readonly Color32 SoftGold = new(255, 236, 178, 255);

        RectTransform CreateProfModalFrame(string name, string bgKey, float w, float h, Action onClose, float closeX, float closeY)
        {
            PrepareModal();
            var shade = PotentialBox(ui.Tip.parent, name, -120, -60, 2160, 1240, new Color32(4, 10, 26, 178));
            shade.raycastTarget = true;
            potentialPicker = shade.gameObject;

            var board = CenteredRect(shade.transform, "Board", 1080, 620, w, h);
            board.localScale = new Vector3(ProfModalScale, ProfModalScale, 1f);
            var bg = board.gameObject.AddComponent<Image>();
            bg.sprite = ProfArt(bgKey);
            bg.preserveAspect = true;
            bg.raycastTarget = true;

            OfficialButton(board, "BtnClose", ProfArt("btn_close"), closeX, closeY, 71, 70, onClose);
            return board;
        }

        // Renders official Flash golden cartoon digits (Sprite 130: lv_digit_0..9) cleanly aligned after "LV.".
        sealed class ArtLevelDigits
        {
            public readonly Image[] Slots;
            public readonly TextMeshProUGUI Fallback;
            readonly float startX, cy, digitH;

            public ArtLevelDigits(Transform parent, string key, float startX, float cy, float digitH, TMP_FontAsset font)
            {
                this.startX = startX;
                this.cy = cy;
                this.digitH = digitH;
                Slots = new Image[2];
                for (int i = 0; i < 2; i++)
                {
                    var img = CenteredRect(parent, $"{key}_{i}", startX, cy, digitH * 0.6f, digitH).gameObject.AddComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    img.enabled = false;
                    Slots[i] = img;
                }
                Fallback = PotentialRect(parent, $"{key}_Max", startX - 6f, cy - 28f, 118f, 56f).gameObject.AddComponent<TextMeshProUGUI>();
                Fallback.font = font;
                Fallback.fontSize = 36f;
                Fallback.alignment = TextAlignmentOptions.MidlineLeft;
                Fallback.color = Sun;
                Fallback.raycastTarget = false;
                RuntimeChineseFont.ApplyCrispStyle(Fallback, useBoldFace: true, withOutline: true,
                    outlineColor: new Color32(84, 24, 4, 255), outlineWidth: .18f, withShadow: false, sharpness: .40f);
                Fallback.enabled = false;
            }

            public void SetNumber(Func<string, Sprite> loader, int value)
            {
                Fallback.enabled = false;
                string s = Math.Clamp(value, 0, 99).ToString();
                float cursor = startX;
                for (int i = 0; i < Slots.Length; i++)
                {
                    if (i >= s.Length) { Slots[i].enabled = false; continue; }
                    var sp = loader($"lv_digit_{s[i]}");
                    if (sp == null) { Slots[i].enabled = false; continue; }
                    float w = digitH * sp.rect.width / Mathf.Max(1f, sp.rect.height);
                    Slots[i].sprite = sp;
                    Slots[i].enabled = true;
                    Slots[i].rectTransform.sizeDelta = new Vector2(w, digitH);
                    Slots[i].rectTransform.anchoredPosition = new Vector2(cursor + w * 0.5f, -cy);
                    cursor += w + 3f;
                }
            }

            public void SetLabel(string text)
            {
                foreach (var slot in Slots) slot.enabled = false;
                Fallback.text = text;
                Fallback.enabled = true;
            }
        }

        // === 1. Official SelectPanel (1818x1172): 1:1 gold-dragon brown-wood 3-card selector ===
        void OpenSelectPanel()
        {
            var pet = selected;
            if (pet == null) return;
            var form = Catalog.Pets[pet.UnitId];
            var pool = form.SuitPotentials;
            bool free = pet.PotentialSuspended;
            if (!free && pool.Length < 2)
            {
                Toast("该精灵仅有一种天生适配潜能，无需更换。");
                return;
            }

            // Official btnClose center measured from Sprite 443: (1734, 96).
            var board = CreateProfModalFrame("OfficialSelectPotentialModal", "select_bg", 1818, 1172,
                () => ClosePotentialPicker(), 1734, 96);

            // Top bar: square pet avatar centered inside measured gold frame (358.5, 198.5), Role/Element on exact text midlines.
            var avatar = cache.GetAvatar(pet.UnitId) ?? cache.GetPortrait(pet.UnitId);
            OfficialSprite(board, "PetAvatar", avatar, 358.5f, 198.5f, 128, 128);
            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            if (tpl != null)
            {
                var roleSp = Icon(ui.Roles, (int)tpl.Role) ?? cache.GetRoleIcon(tpl.Role);
                var elemSp = Icon(ui.Elements, (int)tpl.Element) ?? cache.GetElementIcon(tpl.Element);
                OfficialSprite(board, "RoleIcon", roleSp, 636, 171.5f, 62, 62);
                OfficialSprite(board, "ElemIcon", elemSp, 636, 235.5f, 62, 62);

                string normalCard = form.AttackChannel == "magic" ? "skill_card_magic" : "skill_card_phys";
                var normalSkill = ClassicSkillBook.Describe(tpl,false);
                var superSkill = ClassicSkillBook.Describe(tpl,true);
                DrawOfficialSkillCard(board, normalCard, normalSkill?.Name ?? "普通攻击", 944, 198, false, normalSkill?.LoreDescription);
                DrawOfficialSkillCard(board, "skill_card_super", superSkill?.Name ?? "超杀必杀", 1304, 198, true, superSkill?.LoreDescription);
            }

            // Prompt bar (cy = 354 matching 推荐潜能): main heading cleanly centered over middle card + compact status tag on left.
            int pills = Save.GetItemCount(Economy.Pill);
            string mainTitle = free ? "进化重选：请选择新潜能" : "请选择要更换的潜能";
            CrispPotentialText(board, mainTitle, 624, 330, 500, 48, 28f, SoftGold, TextAlignmentOptions.Center, outline: true);

            string statusNote = free
                ? $"免费重选 · 保留 Lv.{pet.PotentialLevel}"
                : $"改潜能药×1（持有 {pills}）· 保留 Lv.{pet.PotentialLevel}";
            Color statusCol = (free || pills > 0) ? (Color)Sun : ShortfallRed;
            CrispPotentialText(board, statusNote, 256, 333, 368, 42, 21f, statusCol, TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 17f);

            var recIcon = OfficialSprite(board, "RecIcon", PotentialIcon(form.RecPotential), 1447, 354, 128, 108);
            recIcon.raycastTarget = true;
            BindDetail(recIcon, a => ShowDetailTooltip(a, $"推荐潜能：{Catalog.PotentialName(form.RecPotential)}",
                Catalog.PotentialEffect(form.RecPotential, Math.Max(1, pet.PotentialLevel))));

            // 3 official parchment cards (paginated if pool > 3).
            int page = 0;
            int selectedId = Array.Find(pool, id => id != pet.BoundPotentialId);
            if (selectedId == 0) selectedId = pool[0];

            var cardRoots = new GameObject[3];
            var cardEmpty = new Image[3];
            var cardSelected = new Image[3];
            var cardCurrent = new Image[3];
            var cardIcons = new Image[3];
            var cardNames = new TMP_Text[3];
            var cardLv1 = new TMP_Text[3];
            var cardMax = new TMP_Text[3];
            var cardCheckBtns = new Button[3];
            float[] cardCenters = { 460f, 874f, 1288f };

            var sprCard = ProfArt("select_card");
            var sprEmpty = ProfArt("card_effect_empty");
            var sprSelected = ProfArt("card_effect_selected");
            var sprCurrent = ProfArt("card_effect_current");
            var sprCheck = ProfArt("btn_check");

            Button confirmBtn = null;
            Button prevBtn = null, nextBtn = null;
            Action refreshCards = null;

            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i;
                var cardRt = CenteredRect(board, $"Card{i}", cardCenters[i], 705, 408, 628);
                cardRoots[i] = cardRt.gameObject;

                var cardImg = PotentialBox(cardRt, "Parchment", 0, 0, 408, 628, Color.white);
                cardImg.sprite = sprCard;
                cardImg.preserveAspect = true;
                cardImg.raycastTarget = true;

                var cardBtn = cardImg.gameObject.AddComponent<Button>();
                cardBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                cardBtn.transition = Selectable.Transition.None;

                // Measured inside select_card (408x628): cream title bar y=39..105 (cy=72), Lv.1 body y=154..306, Lv.满级 body y=370..522.
                cardIcons[i] = OfficialSprite(cardRt, "Icon", null, 78, 74, 150, 128);
                cardNames[i] = CrispPotentialText(cardRt, "", 148, 48, 218, 48, 28f, ParchmentTitle, minAutoSize: 21f);
                cardLv1[i] = CrispPotentialText(cardRt, "", 44, 156, 320, 146, 25f, ParchmentInk,
                    TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);
                cardMax[i] = CrispPotentialText(cardRt, "", 44, 372, 320, 146, 25f, ParchmentInk,
                    TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);
                cardCheckBtns[i] = OfficialButton(cardRt, "BtnCheck", sprCheck, 114.5f, 575, 135, 70, null);

                // Official 3-state card selection indicators at exact XML registration offsets inside select_card.
                cardEmpty[i] = OfficialSprite(cardRt, "StateEmpty", sprEmpty, 307.5f, 569.5f, 89, 59);
                cardSelected[i] = OfficialSprite(cardRt, "StateSelected", sprSelected, 204.5f, 314.5f, 401, 623);
                cardCurrent[i] = OfficialSprite(cardRt, "StateCurrent", sprCurrent, 307.5f, 545f, 153, 114);

                cardBtn.onClick.AddListener(() =>
                {
                    int idx = page * 3 + slotIdx;
                    if (idx < pool.Length && pool[idx] != pet.BoundPotentialId)
                    {
                        selectedId = pool[idx];
                        refreshCards();
                    }
                });
            }

            // Native full-scale official silver pagination arrows (hidden cleanly when pool fits on 1 page).
            prevBtn = OfficialButton(board, "BtnPrev", ProfArt("btn_arrow_right"), 186, 705, 102, 178, () =>
            {
                if (page > 0) { page--; refreshCards(); }
            });
            prevBtn.transform.localScale = new Vector3(-1f, 1f, 1f);
            nextBtn = OfficialButton(board, "BtnNext", ProfArt("btn_arrow_right"), 1562, 705, 102, 178, () =>
            {
                if ((page + 1) * 3 < pool.Length) { page++; refreshCards(); }
            });

            // Bottom official buttons symmetrically centered around main wood frame center x = 874:
            // Left = Blue「取消」, Right = Red「确定」.
            OfficialButton(board, "BtnCancel", ProfArt("btn_cancel_blue"), 750, 1072, 166, 82, () => ClosePotentialPicker());
            confirmBtn = OfficialButton(board, "BtnConfirm", ProfArt("btn_confirm_red"), 998, 1072, 166, 82, () =>
            {
                int target = selectedId;
                ClosePotentialPicker();
                ExecutePotentialChange(pet, target, free);
            });

            refreshCards = () =>
            {
                bool paged = pool.Length > 3;
                prevBtn.gameObject.SetActive(paged);
                nextBtn.gameObject.SetActive(paged);
                prevBtn.interactable = page > 0;
                nextBtn.interactable = (page + 1) * 3 < pool.Length;

                int visible = Math.Min(3, pool.Length - page * 3);
                for (int i = 0; i < 3; i++)
                {
                    int idx = page * 3 + i;
                    bool active = idx < pool.Length;
                    cardRoots[i].SetActive(active);
                    if (!active) continue;

                    var rt = (RectTransform)cardRoots[i].transform;
                    float cx = visible == 1 ? 874f : visible == 2 ? (i == 0 ? 660f : 1088f) : cardCenters[i];
                    rt.anchoredPosition = new Vector2(cx, -705f);

                    int id = pool[idx];
                    bool isCurrent = id == pet.BoundPotentialId;
                    bool isSelected = !isCurrent && id == selectedId;
                    cardIcons[i].sprite = PotentialIcon(id);
                    cardIcons[i].enabled = cardIcons[i].sprite != null;
                    cardNames[i].text = Catalog.PotentialName(id);
                    cardLv1[i].text = Catalog.PotentialEffect(id, 1);
                    cardMax[i].text = Catalog.PotentialEffect(id, 10);

                    cardCurrent[i].gameObject.SetActive(isCurrent);
                    cardSelected[i].gameObject.SetActive(isSelected);
                    cardEmpty[i].gameObject.SetActive(!isCurrent && !isSelected);

                    int capturedId = id;
                    cardCheckBtns[i].onClick.RemoveAllListeners();
                    cardCheckBtns[i].onClick.AddListener(() => OpenEveryEffectModal(capturedId, pet.PotentialLevel));
                }

                confirmBtn.interactable = selectedId != pet.BoundPotentialId && (free || pills > 0);
            };
            refreshCards();
        }

        void DrawOfficialSkillCard(Transform parent, string cardSpriteKey, string skillName, float cx, float cy, bool isSuper, string desc)
        {
            var card = OfficialSprite(parent, "Skill_" + cardSpriteKey, ProfArt(cardSpriteKey), cx, cy, 303, isSuper ? 115 : 116);
            card.raycastTarget = !string.IsNullOrEmpty(desc);
            // Measured exact glossy blue bar centers: normal (x=106..278, y=13..102), super (x=108..282, y=27..101).
            float tx = isSuper ? 108f : 106f;
            float ty = isSuper ? 26f : 18f;
            float tw = isSuper ? 174f : 172f;
            float th = isSuper ? 76f : 80f;
            CrispPotentialText(card.transform, skillName, tx, ty, tw, th, 25f, Color.white,
                TextAlignmentOptions.Center, outline: true, minAutoSize: 19f);
            if (!string.IsNullOrEmpty(desc))
                BindDetail(card, a => ShowDetailTooltip(a, skillName, desc));
        }

        void BuildOddsArrowText(Transform arrowTransform, out TMP_Text pctText)
        {
            // Center strictly inside the rectangular shaft of odds_arrow (264x176 -> shaft x=14..186, cx=100).
            CrispPotentialText(arrowTransform, "成功率", 16, 38, 170, 34, 21f, Color.white,
                TextAlignmentOptions.Center, outline: true);
            pctText = CrispPotentialText(arrowTransform, "", 14, 72, 174, 58, 36f, Sun,
                TextAlignmentOptions.Center, outline: true, minAutoSize: 26f);
        }

        // === 2. Official ActivatePanel (1787x1102) & UpgradePanel (1836x1127) ===
        void OpenActivateOrUpgradeModal(bool isActivate)
        {
            var pet = selected;
            if (pet == null) return;
            if (isActivate) BuildActivateModal(pet);
            else BuildUpgradeModal(pet);
        }

        void BuildActivateModal(OwnedPetInstance pet)
        {
            var board = CreateProfModalFrame("OfficialActivatePotentialModal", "activate_bg", 1787, 1102,
                () => ClosePotentialPicker(), 1727, 106);

            int id = pet.BoundPotentialId;
            var price = potentialPrices.Upgrade[0];
            var icon = PotentialIcon(id);

            // Left card (Lv.0 inactive)
            var leftIcon = OfficialSprite(board, "BeforeIcon", icon, 444, 487, 224, 190);
            leftIcon.color = new Color(0.68f, 0.72f, 0.78f, 0.85f);
            CrispPotentialText(board, Catalog.PotentialName(id), 244, 704, 400, 34, 26f, ParchmentTitle);
            CrispPotentialText(board, "需要成功激发潜能后才会生效", 244, 742, 400, 84, 23f, ParchmentInk,
                TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);

            // Right card (Lv.1 preview) with official Flash art digit '1' right after "LV.".
            var afterDigits = new ArtLevelDigits(board, "ActivateLv", 1482f, 297f, 48f, ui.DevGiftPowerText.font);
            afterDigits.SetNumber(ProfArt, 1);
            OfficialSprite(board, "AfterIcon", icon, 1304, 487, 224, 190);
            CrispPotentialText(board, $"{Catalog.PotentialName(id)}  Lv.1", 1104, 704, 400, 34, 26f, ParchmentTitle);
            CrispPotentialText(board, Catalog.PotentialEffect(id, 1), 1104, 742, 400, 84, 23f, ParchmentInk,
                TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);
            OfficialButton(board, "BtnCheck", ProfArt("btn_check"), 1496, 858, 120, 62,
                () => OpenEveryEffectModal(id, 0));

            // Center odds arrow (2-line shaft-centered) + official 「开始激发」 + level-aligned cost row.
            var arrow = OfficialSprite(board, "OddsArrow", ProfArt("odds_arrow"), 888, 412, 248, 165);
            BuildOddsArrowText(arrow.transform, out var oddsPct);
            oddsPct.text = TabularDigits($"{price.DisplaySuccessBp / 100f:0.##}%");

            int haveFruit = Save.GetItemCount(Economy.Fruit);
            bool enoughFruit = haveFruit >= price.Fruit;
            bool enoughGold = Save.Gold >= price.Gold;

            var btn = OfficialButton(board, "BtnActivate", ProfArt("btn_activate"), 888, 599, 251, 64, () =>
            {
                var res = ExecutePotentialUpgrade(false);
                if (res.Outcome == PotentialOutcome.Rejected)
                {
                    Toast("潜能果或金币不足，无法激发潜能。");
                    return;
                }
                ClosePotentialPicker();
                BuildUpgradeModal(pet, $"激发成功！{Catalog.PotentialName(id)} Lv.0 → Lv.{res.After}");
            });
            btn.interactable = enoughFruit && enoughGold;

            CrispPotentialText(board, TabularDigits(price.Fruit.ToString()), 796, 783, 72, 38, 25f,
                enoughFruit ? Color.white : ShortfallRed, TextAlignmentOptions.MidlineLeft, outline: true);
            CrispPotentialText(board, TabularDigits(price.Gold.ToString("N0")), 940, 783, 126, 38, 25f,
                enoughGold ? (Color)Sun : ShortfallRed, TextAlignmentOptions.MidlineLeft, outline: true);

            // Bottom official wallet bar (pixel-verified gaps: coin starts x=717, fruit starts x=1260).
            CrispPotentialText(board, TabularDigits(Save.Gold.ToString("N0")), 558, 932, 148, 42, 26f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true, minAutoSize: 20f);
            CrispPotentialText(board, TabularDigits(haveFruit.ToString("N0")), 1168, 932, 82, 42, 26f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true, minAutoSize: 19f);
        }

        void BuildUpgradeModal(OwnedPetInstance pet, string bannerMessage = null)
        {
            var board = CreateProfModalFrame("OfficialUpgradePotentialModal", "upgrade_bg", 1836, 1127,
                () => ClosePotentialPicker(), 1752, 127);

            int id = pet.BoundPotentialId;
            var icon = PotentialIcon(id);

            // Official golden cartoon digits aligned right after baked "当前等级 LV." & "升级后等级 LV.".
            var curDigits = new ArtLevelDigits(board, "CurLv", 590f, 314f, 50f, ui.DevGiftPowerText.font);
            var nextDigits = new ArtLevelDigits(board, "NextLv", 1490f, 314f, 50f, ui.DevGiftPowerText.font);
            OfficialSprite(board, "BeforeIcon", icon, 447, 505, 224, 190);
            OfficialSprite(board, "AfterIcon", icon, 1337, 505, 224, 190);

            // Two-tier clean card typography (Title + Body) with generous clearance below golden ring & above BtnCheck.
            var curTitle = CrispPotentialText(board, "", 247, 720, 400, 34, 26f, ParchmentTitle);
            var curDesc = CrispPotentialText(board, "", 247, 756, 400, 86, 23f, ParchmentInk,
                TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);

            var nextTitle = CrispPotentialText(board, "", 1137, 720, 400, 34, 26f, ParchmentTitle);
            var nextDesc = CrispPotentialText(board, "", 1137, 756, 400, 86, 23f, ParchmentInk,
                TextAlignmentOptions.Center, wrap: true, minAutoSize: 19f, lineSpacing: 5f);

            OfficialButton(board, "BtnCheck", ProfArt("btn_check"), 1528, 880, 124, 64,
                () => OpenEveryEffectModal(id, pet.PotentialLevel));

            // Clean vertical rhythm in center column:
            //   y=276..314: Rounded upgrade feedback pill (only visible after an action)
            //   y=334..376: Concise non-redundant rule note
            //   cy=488    : OddsArrow (2-line shaft-centered)
            //   cy=738    : Official upgrade box (single or dual)
            var feedbackBg = PotentialBox(board, "FeedbackPill", 698, 276, 412, 38, Color.white);
            var brownPillSp = ProfArt("pill_brown");
            if (brownPillSp != null) feedbackBg.sprite = brownPillSp;
            else feedbackBg.color = new Color32(42, 16, 4, 210);
            var feedbackTxt = CrispPotentialText(feedbackBg.transform, "", 16, 0, 380, 38, 21f,
                new Color32(138, 255, 168, 255), TextAlignmentOptions.Center, outline: true, minAutoSize: 17f);
            bool hasInitialBanner = !string.IsNullOrEmpty(bannerMessage);
            feedbackBg.gameObject.SetActive(hasInitialBanner);
            feedbackTxt.text = bannerMessage ?? "";

            var tipText = CrispPotentialText(board, "", 694, 336, 420, 40, 20f, SoftGold,
                TextAlignmentOptions.Center, outline: true, minAutoSize: 16f);
            var oddsArrow = OfficialSprite(board, "OddsArrow", ProfArt("odds_arrow"), 904, 488, 248, 165);
            BuildOddsArrowText(oddsArrow.transform, out var oddsPct);

            var sprFruit = ProfArt("icon_fruit");
            var sprStable = ProfArt("icon_fruit_stable") ?? sprFruit;
            var sprCoin = ProfArt("icon_coin");

            // Lv.1-5 official mcUpgrade_f1 container (348x258 centered at 904, 738), clean icon-first cost row inside y=149..243.
            var singleGroup = CenteredRect(board, "SingleUpgrade", 904, 738, 348, 258);
            var singleBg = singleGroup.gameObject.AddComponent<Image>();
            singleBg.sprite = ProfArt("upgrade_box_f1");
            singleBg.preserveAspect = true;
            singleBg.raycastTarget = false;
            OfficialSprite(singleGroup, "SingleFruitIc", sprFruit, 106, 192, 36, 42);
            var singleFruitTxt = CrispPotentialText(singleGroup, "", 128, 173, 56, 38, 24f, Color.white,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 18f);
            OfficialSprite(singleGroup, "SingleCoinIc", sprCoin, 206, 193, 34, 34);
            var singleGoldTxt = CrispPotentialText(singleGroup, "", 227, 173, 108, 38, 23f, Sun,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 17f);

            // Lv.6-9 official mcUpgrade_f2 container (445x257 centered at 904, 738), clean icon-first cost rows inside each 214x49 pill.
            var dualGroup = CenteredRect(board, "DualUpgrade", 904, 738, 445, 257);
            var dualBg = dualGroup.gameObject.AddComponent<Image>();
            dualBg.sprite = ProfArt("upgrade_box_f2");
            dualBg.preserveAspect = true;
            dualBg.raycastTarget = false;

            // Left pill (普通升级: x=4..218, cy=221.5): [Fruit] count  [Coin] gold
            OfficialSprite(dualGroup, "CommonFruitIc", sprFruit, 30, 221, 28, 34);
            var commonFruitTxt = CrispPotentialText(dualGroup, "", 46, 203, 38, 36, 20f, Color.white,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 15f);
            OfficialSprite(dualGroup, "CommonCoinIc", sprCoin, 97, 222, 26, 26);
            var commonGoldTxt = CrispPotentialText(dualGroup, "", 113, 203, 98, 36, 19f, Sun,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 14f);

            // Right pill (保险升级: x=227..441, cy=221.5): [StableFruit] count  [Coin] gold
            var steadyFruitIc = OfficialSprite(dualGroup, "SteadyFruitIc", sprStable, 253, 221, 32, 36);
            steadyFruitIc.raycastTarget = true;
            BindDetail(steadyFruitIc, a => ShowDetailTooltip(a, "稳定潜能果",
                "保险升级专用材料，升级失败绝不降级。"));
            var steadyFruitTxt = CrispPotentialText(dualGroup, "", 270, 203, 38, 36, 20f, Color.white,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 15f);
            OfficialSprite(dualGroup, "SteadyCoinIc", sprCoin, 320, 222, 26, 26);
            var steadyGoldTxt = CrispPotentialText(dualGroup, "", 336, 203, 98, 36, 19f, Sun,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 14f);

            var maxBanner = CrispPotentialText(board, "潜能已达最高等级 Lv.10！", 704, 650, 400, 72, 28f, Sun,
                TextAlignmentOptions.Center, outline: true);

            // Bottom official wallet bar (pixel-verified gaps: coin x=729, fruit x=1272, right tail x=1346..1524 for StableFruit).
            var ownGoldTxt = CrispPotentialText(board, "", 570, 954, 148, 42, 26f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true, minAutoSize: 20f);
            var ownFruitTxt = CrispPotentialText(board, "", 1180, 954, 82, 42, 26f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true, minAutoSize: 19f);

            var stableWalletRoot = PotentialRect(board, "StableWallet", 1340, 950, 186, 50);
            PotentialBox(stableWalletRoot, "Divider", 0, 10, 2, 30, new Color32(180, 130, 72, 130));
            var ownStableIc = OfficialSprite(stableWalletRoot, "Icon", sprStable, 32, 25, 38, 42);
            ownStableIc.raycastTarget = true;
            BindDetail(ownStableIc, a => ShowDetailTooltip(a, "稳定潜能果",
                $"Lv.6 起保险升级专用材料，升级失败绝不降级。\n当前持有：×{Save.GetItemCount(Economy.StableFruit)}"));
            var ownStableTxt = CrispPotentialText(stableWalletRoot, "", 56, 4, 126, 42, 25f, Sun,
                TextAlignmentOptions.MidlineLeft, outline: true, minAutoSize: 18f);

            Action refresh = null;
            void DoUpgrade(bool stable)
            {
                var res = ExecutePotentialUpgrade(stable);
                feedbackBg.gameObject.SetActive(true);
                if (res.Outcome == PotentialOutcome.Rejected)
                {
                    feedbackTxt.color = ShortfallRed;
                    feedbackTxt.text = "材料或金币不足，无法升级";
                    return;
                }
                feedbackTxt.color = res.Outcome is PotentialOutcome.Success or PotentialOutcome.Critical
                    ? new Color32(138, 255, 168, 255) : new Color32(255, 204, 118, 255);
                string outcome = res.Outcome switch
                {
                    PotentialOutcome.Critical => "暴击连升两级！",
                    PotentialOutcome.Unchanged => "升级失败，等级不变",
                    PotentialOutcome.Downgrade => "升级失败，降低一级",
                    _ => "升级成功！"
                };
                feedbackTxt.text = $"{outcome}  Lv.{res.Before} → Lv.{res.After}";
                refresh();
            }

            // Measured button centers inside upgrade_box_f1 (348x258) & upgrade_box_f2 (445x257).
            var startBtn = OfficialButton(singleGroup, "BtnStart", ProfArt("btn_upgrade_start"), 175.5f, 57.5f, 251, 64, () => DoUpgrade(false));
            var commonBtn = OfficialButton(dualGroup, "BtnCommon", ProfArt("btn_upgrade_common"), 131f, 113f, 118, 105, () => DoUpgrade(false));
            var steadyBtn = OfficialButton(dualGroup, "BtnSteady", ProfArt("btn_upgrade_steady"), 314f, 113f, 118, 105, () => DoUpgrade(true));

            refresh = () =>
            {
                int lv = pet.PotentialLevel;
                curDigits.SetNumber(ProfArt, lv);
                curTitle.text = $"{Catalog.PotentialName(id)}  Lv.{lv}";
                curDesc.text = Catalog.PotentialEffect(id, Math.Max(1, lv));

                int haveNormal = Save.GetItemCount(Economy.Fruit);
                int haveStable = Save.GetItemCount(Economy.StableFruit);
                ownGoldTxt.text = TabularDigits(Save.Gold.ToString("N0"));
                ownFruitTxt.text = TabularDigits(haveNormal.ToString("N0"));

                if (lv >= 10)
                {
                    nextDigits.SetLabel("MAX");
                    nextTitle.text = $"{Catalog.PotentialName(id)}  已满级";
                    nextDesc.text = "潜能已达最高等级，战力加成已满！";
                    tipText.text = "";
                    oddsArrow.gameObject.SetActive(false);
                    singleGroup.gameObject.SetActive(false);
                    dualGroup.gameObject.SetActive(false);
                    maxBanner.gameObject.SetActive(true);
                    stableWalletRoot.gameObject.SetActive(false);
                    return;
                }

                var price = potentialPrices.Upgrade[lv];
                bool hasDual = price.StableFruit.HasValue;
                nextDigits.SetNumber(ProfArt, lv + 1);
                nextTitle.text = $"{Catalog.PotentialName(id)}  Lv.{lv + 1}";
                nextDesc.text = Catalog.PotentialEffect(id, lv + 1);
                oddsArrow.gameObject.SetActive(true);
                oddsPct.text = TabularDigits($"{price.DisplaySuccessBp / 100f:0.##}%");
                maxBanner.gameObject.SetActive(false);
                singleGroup.gameObject.SetActive(!hasDual);
                dualGroup.gameObject.SetActive(hasDual);
                stableWalletRoot.gameObject.SetActive(hasDual);

                bool goldOk = Save.Gold >= price.Gold;
                Color goldCol = goldOk ? (Color)Sun : ShortfallRed;

                if (!hasDual)
                {
                    tipText.text = $"失败不降级 · {Economy.CriticalPercent}% 概率暴击连升两级";
                    bool fruitOk = haveNormal >= price.Fruit;
                    singleFruitTxt.text = TabularDigits(price.Fruit.ToString());
                    singleFruitTxt.color = fruitOk ? Color.white : ShortfallRed;
                    singleGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    singleGoldTxt.color = goldCol;
                    startBtn.interactable = fruitOk && goldOk;
                }
                else
                {
                    tipText.text = $"普通失败 {Economy.DropPercent}% 降级 · 保险绝不降级";
                    bool commonOk = haveNormal >= price.Fruit;
                    int stableNeed = price.StableFruit.Value;
                    bool steadyOk = haveStable >= stableNeed;
                    commonFruitTxt.text = TabularDigits(price.Fruit.ToString());
                    commonFruitTxt.color = commonOk ? Color.white : ShortfallRed;
                    commonGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    commonGoldTxt.color = goldCol;
                    steadyFruitTxt.text = TabularDigits(stableNeed.ToString());
                    steadyFruitTxt.color = steadyOk ? Color.white : ShortfallRed;
                    steadyGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    steadyGoldTxt.color = goldCol;
                    commonBtn.interactable = commonOk && goldOk;
                    steadyBtn.interactable = steadyOk && goldOk;
                    ownStableTxt.text = TabularDigits(haveStable.ToString("N0"));
                }
            };
            refresh();
        }

        // === 3. Official EveryEffect (1247x880): Lv.1..10 table strictly aligned inside inner dark frame (x=128..1002) ===
        void OpenEveryEffectModal(int potentialId, int currentLevel)
        {
            CloseEveryEffectModal();
            var shade = PotentialBox(ui.Tip.parent, "OfficialEveryEffectModal", -120, -60, 2160, 1240, new Color32(0, 0, 0, 150));
            shade.raycastTarget = true;
            everyEffectModal = shade.gameObject;

            var board = CenteredRect(shade.transform, "Board", 1080, 620, 1247, 880);
            var bg = board.gameObject.AddComponent<Image>();
            bg.sprite = ProfArt("every_effect_bg");
            bg.preserveAspect = true;
            bg.raycastTarget = true;

            OfficialButton(board, "BtnClose", ProfArt("btn_close"), 1163, 74, 71, 70, () => CloseEveryEffectModal());

            string potName = Catalog.PotentialName(potentialId);
            int petLv = selected?.Level ?? 100;
            int petMaxLv = selected != null ? Catalog.Pets[selected.UnitId].MaxLevel : 100;
            float rowH = 54f;
            float startY = 240f;

            // Measured header text optical centers: 潜能=190, 等级=318, 战斗力=503.5, 效果=792; inner table x=132..998.
            for (int lv = 1; lv <= 10; lv++)
            {
                float y = startY + (lv - 1) * rowH;
                bool isCur = lv == currentLevel;
                var rowColor = isCur ? new Color32(182, 114, 24, 165)
                    : (lv % 2 == 0 ? new Color32(94, 48, 18, 130) : new Color32(68, 32, 12, 130));
                PotentialBox(board, $"Row{lv}", 132, y, 866, rowH - 4f, rowColor);
                if (isCur)
                    PotentialBox(board, $"CurAccent{lv}", 132, y, 6, rowH - 4f, Sun);

                int power = (int)(40L * lv * petLv / Math.Max(1, petMaxLv));
                Color txtCol = isCur ? (Color)Sun : new Color32(255, 240, 208, 255);
                CrispPotentialText(board, potName, 134, y, 112, rowH - 4f, 20f, txtCol, minAutoSize: 16f);
                CrispPotentialText(board, TabularDigits($"Lv.{lv}"), 252, y, 132, rowH - 4f, 20f, txtCol);
                CrispPotentialText(board, TabularDigits($"+{power}"), 404, y, 198, rowH - 4f, 20f, Sun);
                CrispPotentialText(board, Catalog.PotentialEffect(potentialId, lv), 610, y, 380, rowH - 4f, 19f,
                    txtCol, TextAlignmentOptions.MidlineLeft, wrap: true, minAutoSize: 15f, lineSpacing: 2f);
            }
        }
    }
}
