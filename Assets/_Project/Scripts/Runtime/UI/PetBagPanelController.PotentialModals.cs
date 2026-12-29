using System;
using System.Linq;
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

        RectTransform CreateProfModalFrame(string name, string bgKey, float w, float h, Action onClose, float closeX, float closeY)
        {
            PrepareModal();
            var shade = PotentialBox(ui.Tip.parent, name, 0, 0, 1920, 1120, new Color32(4, 10, 26, 178));
            shade.raycastTarget = true;
            potentialPicker = shade.gameObject;

            var board = CenteredRect(shade.transform, "Board", 960, 560, w, h);
            board.localScale = new Vector3(ProfModalScale, ProfModalScale, 1f);
            var bg = board.gameObject.AddComponent<Image>();
            bg.sprite = ProfArt(bgKey);
            bg.preserveAspect = true;
            bg.raycastTarget = true;

            OfficialButton(board, "BtnClose", ProfArt("btn_close"), closeX, closeY, 71, 70, onClose);
            return board;
        }

        // === 1. Official SelectPanel (1818x1172): 3-card ornate gold-dragon wood selector ===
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

            var board = CreateProfModalFrame("OfficialSelectPotentialModal", "select_bg", 1818, 1172,
                () => ClosePotentialPicker(), 1734, 96);

            // Top bar: current pet portrait + role/element + normal/super skill cards.
            OfficialSprite(board, "PetPortrait", cache.GetPortrait(pet.UnitId), 327, 205, 136, 136);
            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            if (tpl != null)
            {
                CrispPotentialText(board, $"特长：{tpl.Role}", 586, 146, 200, 38, 25f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);
                CrispPotentialText(board, $"属性：{tpl.Element}", 586, 222, 200, 38, 25f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);
                DrawSkillBadge(board, "普通技", tpl.NormalSkill?.Name ?? "普通攻击", 846, 152);
                DrawSkillBadge(board, "超杀技", tpl.SuperSkill?.Name ?? "超杀必杀", 1212, 152);
            }

            // Prompt header & recommended potential icon.
            int pills = Save.GetItemCount(Economy.Pill);
            string prompt = free
                ? $"进化后潜能挂起，请免费重选一种潜能（保留 Lv.{pet.PotentialLevel}）"
                : $"请选择要更换的潜能（需改潜能药×1 · 持有 {pills} · 保留 Lv.{pet.PotentialLevel}）";
            CrispPotentialText(board, prompt, 240, 330, 1020, 44, 26f, Sun, TextAlignmentOptions.Center, outline: true);
            var recIcon = OfficialSprite(board, "RecIcon", PotentialIcon(form.RecPotential), 1447, 355, 88, 88);
            recIcon.raycastTarget = true;
            BindDetail(recIcon, a => ShowDetailTooltip(a, $"推荐潜能：{Catalog.PotentialName(form.RecPotential)}",
                Catalog.PotentialEffect(form.RecPotential, Math.Max(1, pet.PotentialLevel))));

            // 3-card slots (paginated if pool > 3).
            int page = 0;
            int selectedId = Array.Find(pool, id => id != pet.BoundPotentialId);
            if (selectedId == 0) selectedId = pool[0];

            var cardRoots = new GameObject[3];
            var cardGlows = new Image[3];
            var cardChecks = new TMP_Text[3];
            var cardIcons = new Image[3];
            var cardNames = new TMP_Text[3];
            var cardLv1 = new TMP_Text[3];
            var cardMax = new TMP_Text[3];
            var cardCheckBtns = new Button[3];
            var cardSelectBtns = new Button[3];
            float[] cardCenters = { 460f, 874f, 1288f };

            Button confirmBtn = null;
            Button prevBtn = null, nextBtn = null;
            Action refreshCards = null;

            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i;
                var cardRt = CenteredRect(board, $"Card{i}", cardCenters[i], 705, 408, 628);
                cardRoots[i] = cardRt.gameObject;

                // Subtle golden outer selection glow behind the official parchment card.
                var glow = PotentialBox(cardRt, "SelectGlow", -7, -7, 422, 642, new Color32(255, 214, 72, 235));
                glow.gameObject.SetActive(false);
                cardGlows[i] = glow;

                var cardImg = PotentialBox(cardRt, "Parchment", 0, 0, 408, 628, Color.white);
                cardImg.sprite = ProfArt("select_card");
                cardImg.preserveAspect = true;
                cardImg.raycastTarget = true;

                var cardBtn = cardImg.gameObject.AddComponent<Button>();
                cardBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                cardBtn.transition = Selectable.Transition.None;
                cardSelectBtns[i] = cardBtn;

                cardIcons[i] = OfficialSprite(cardRt, "Icon", null, 72, 58, 108, 108);
                cardNames[i] = CrispPotentialText(cardRt, "", 126, 36, 246, 50, 26f, ParchmentInk);
                cardLv1[i] = CrispPotentialText(cardRt, "", 42, 168, 324, 150, 22f, ParchmentInk, TextAlignmentOptions.TopLeft, wrap: true);
                cardMax[i] = CrispPotentialText(cardRt, "", 42, 376, 324, 150, 22f, ParchmentInk, TextAlignmentOptions.TopLeft, wrap: true);
                cardCheckBtns[i] = OfficialButton(cardRt, "BtnCheck", ProfArt("btn_check"), 110, 574, 135, 70, null);

                // Checkmark indicator inside the official bottom-right dark-brown rounded box on the card.
                var box = PotentialBox(cardRt, "SelectBox", 254, 548, 106, 50, new Color32(102, 61, 24, 210));
                cardChecks[i] = CrispPotentialText(box.transform, "", 0, 0, 106, 50, 24f, Sun, outline: true);

                cardBtn.onClick.AddListener(() =>
                {
                    int idx = page * 3 + slotIdx;
                    if (idx < pool.Length) { selectedId = pool[idx]; refreshCards(); }
                });
            }

            // Pagination arrows (shown only when > 3 candidates).
            prevBtn = OfficialButton(board, "BtnPrev", ProfArt("btn_arrow_right"), 200, 705, 51, 71, () =>
            {
                if (page > 0) { page--; refreshCards(); }
            });
            prevBtn.transform.localScale = new Vector3(-1f, 1f, 1f);
            nextBtn = OfficialButton(board, "BtnNext", ProfArt("btn_arrow_right"), 1548, 705, 51, 71, () =>
            {
                if ((page + 1) * 3 < pool.Length) { page++; refreshCards(); }
            });

            // Bottom buttons: Left = Blue「取消」, Right = Red「确定」 (consistent with user habit!).
            OfficialButton(board, "BtnCancel", ProfArt("btn_cancel_blue"), 756, 1076, 156, 77, () => ClosePotentialPicker());
            confirmBtn = OfficialButton(board, "BtnConfirm", ProfArt("btn_confirm_red"), 996, 1076, 156, 77, () =>
            {
                int target = selectedId;
                ClosePotentialPicker();
                ExecutePotentialChange(pet, target, free);
            });

            refreshCards = () =>
            {
                bool multiPage = pool.Length > 3;
                prevBtn.gameObject.SetActive(multiPage);
                nextBtn.gameObject.SetActive(multiPage);
                prevBtn.interactable = page > 0;
                nextBtn.interactable = (page + 1) * 3 < pool.Length;

                int visible = Math.Min(3, pool.Length - page * 3);
                for (int i = 0; i < 3; i++)
                {
                    int idx = page * 3 + i;
                    bool active = idx < pool.Length;
                    cardRoots[i].SetActive(active);
                    if (!active) continue;

                    // Center 1 or 2 cards cleanly when fewer than 3 exist on this page.
                    var rt = (RectTransform)cardRoots[i].transform;
                    float cx = visible == 1 ? 874f : visible == 2 ? (i == 0 ? 660f : 1088f) : cardCenters[i];
                    rt.anchoredPosition = new Vector2(cx, -705f);

                    int id = pool[idx];
                    bool isCurrent = id == pet.BoundPotentialId;
                    bool isSelected = id == selectedId;
                    cardIcons[i].sprite = PotentialIcon(id);
                    cardIcons[i].enabled = cardIcons[i].sprite != null;
                    cardNames[i].text = Catalog.PotentialName(id) + (isCurrent ? " (当前)" : "");
                    cardLv1[i].text = Catalog.PotentialEffect(id, 1);
                    cardMax[i].text = Catalog.PotentialEffect(id, 10);
                    cardGlows[i].gameObject.SetActive(isSelected);
                    cardChecks[i].text = isSelected ? "已选" : isCurrent ? "当前" : "选择";
                    cardChecks[i].color = isSelected ? Sun : new Color32(236, 208, 162, 255);

                    int capturedId = id;
                    cardCheckBtns[i].onClick.RemoveAllListeners();
                    cardCheckBtns[i].onClick.AddListener(() => OpenEveryEffectModal(capturedId, pet.PotentialLevel));
                }

                confirmBtn.interactable = selectedId != pet.BoundPotentialId && (free || pills > 0);
            };
            refreshCards();
        }

        void DrawSkillBadge(Transform parent, string tag, string skillName, float x, float y)
        {
            var box = PotentialBox(parent, "Skill_" + tag, x, y, 340, 82, new Color32(18, 42, 114, 230));
            var tagPill = PotentialBox(box.transform, "Tag", 10, 14, 92, 54, new Color32(218, 138, 22, 240));
            CrispPotentialText(tagPill.transform, tag, 0, 0, 92, 54, 22f, Color.white, outline: true);
            CrispPotentialText(box.transform, skillName, 110, 0, 220, 82, 25f, Color.white, TextAlignmentOptions.Center, outline: true);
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
                () => ClosePotentialPicker(), 1734, 116);

            int id = pet.BoundPotentialId;
            var price = potentialPrices.Upgrade[0];
            var icon = PotentialIcon(id);

            var leftIcon = OfficialSprite(board, "BeforeIcon", icon, 444, 487, 152, 152);
            leftIcon.color = new Color(1f, 1f, 1f, 0.65f);
            CrispPotentialText(board, $"{Catalog.PotentialName(id)}\n需要成功激发潜能后才会有效果",
                215, 706, 458, 120, 24f, ParchmentInk, TextAlignmentOptions.Center, wrap: true);

            CrispPotentialText(board, "1", 1434, 268, 72, 64, 42f, Sun, TextAlignmentOptions.Center, outline: true);
            OfficialSprite(board, "AfterIcon", icon, 1304, 487, 152, 152);
            CrispPotentialText(board, $"{Catalog.PotentialName(id)} Lv.1\n{Catalog.PotentialEffect(id, 1)}",
                1076, 706, 456, 126, 23f, ParchmentInk, TextAlignmentOptions.Center, wrap: true);
            OfficialButton(board, "BtnCheck", ProfArt("btn_check"), 1468, 846, 122, 63,
                () => OpenEveryEffectModal(id, 0));

            // Center odds arrow + official 「开始激发」 button + fruit/gold costs.
            var arrow = OfficialSprite(board, "OddsArrow", ProfArt("odds_arrow"), 890, 412, 236, 156);
            CrispPotentialText(arrow.transform, $"成功率 {price.DisplaySuccessBp / 100f:0.##}%",
                0, 0, 214, 156, 26f, Color.white, TextAlignmentOptions.Center, outline: true);

            int haveFruit = Save.GetItemCount(Economy.Fruit);
            bool enoughFruit = haveFruit >= price.Fruit;
            bool enoughGold = Save.Gold >= price.Gold;

            var btn = OfficialButton(board, "BtnActivate", ProfArt("btn_activate"), 890, 602, 251, 64, () =>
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

            CrispPotentialText(board, TabularDigits(price.Fruit.ToString()), 792, 774, 88, 42, 25f,
                enoughFruit ? Color.white : new Color32(255, 110, 100, 255), TextAlignmentOptions.MidlineLeft, outline: true);
            CrispPotentialText(board, TabularDigits(price.Gold.ToString("N0")), 940, 774, 120, 42, 25f,
                enoughGold ? Sun : new Color32(255, 110, 100, 255), TextAlignmentOptions.MidlineLeft, outline: true);

            // Bottom official wallet bar (baked 「我的金币：」+ coin icon & 「我的潜能果：」+ fruit icon).
            CrispPotentialText(board, TabularDigits(Save.Gold.ToString("N0")), 520, 926, 226, 44, 27f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true);
            CrispPotentialText(board, TabularDigits(haveFruit.ToString("N0")), 1126, 926, 174, 44, 27f, Sun,
                TextAlignmentOptions.MidlineRight, outline: true);
        }

        void BuildUpgradeModal(OwnedPetInstance pet, string bannerMessage = null)
        {
            var board = CreateProfModalFrame("OfficialUpgradePotentialModal", "upgrade_bg", 1836, 1127,
                () => ClosePotentialPicker(), 1752, 127);

            int id = pet.BoundPotentialId;
            var icon = PotentialIcon(id);

            var curLvText = CrispPotentialText(board, "", 570, 274, 110, 58, 40f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);
            var nextLvText = CrispPotentialText(board, "", 1468, 274, 124, 58, 40f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);
            OfficialSprite(board, "BeforeIcon", icon, 447, 505, 152, 152);
            OfficialSprite(board, "AfterIcon", icon, 1337, 505, 152, 152);

            var curDesc = CrispPotentialText(board, "", 220, 720, 456, 128, 23f, ParchmentInk, TextAlignmentOptions.Center, wrap: true);
            var nextDesc = CrispPotentialText(board, "", 1110, 720, 456, 114, 23f, ParchmentInk, TextAlignmentOptions.Center, wrap: true);

            OfficialButton(board, "BtnCheck", ProfArt("btn_check"), 1480, 868, 126, 65,
                () => OpenEveryEffectModal(id, pet.PotentialLevel));

            var tipText = CrispPotentialText(board, "", 706, 344, 396, 78, 22f, Sun, TextAlignmentOptions.Center, wrap: true, outline: true);
            var oddsArrow = OfficialSprite(board, "OddsArrow", ProfArt("odds_arrow"), 904, 508, 240, 158);
            var oddsText = CrispPotentialText(oddsArrow.transform, "", 0, 0, 218, 158, 26f, Color.white, TextAlignmentOptions.Center, outline: true);

            // Lv.1-5 single upgrade container.
            var singleGroup = PotentialRect(board, "SingleUpgrade", 714, 622, 380, 200);
            Button startBtn = null;
            Image singleFruitIcon = OfficialSprite(singleGroup, "FruitIcon", CultIcon("item_" + Economy.Fruit), 98, 138, 42, 42);
            var singleFruitTxt = CrispPotentialText(singleGroup, "", 124, 118, 92, 40, 24f, Color.white, TextAlignmentOptions.MidlineLeft, outline: true);
            OfficialSprite(singleGroup, "CoinIcon", GoldCoinSprite(), 224, 138, 38, 38);
            var singleGoldTxt = CrispPotentialText(singleGroup, "", 248, 118, 130, 40, 24f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);

            // Lv.6-9 dual upgrade container (official 普通升级 + 保险升级!).
            var dualGroup = PotentialRect(board, "DualUpgrade", 714, 616, 380, 224);
            Button commonBtn = null, steadyBtn = null;
            OfficialSprite(dualGroup, "CommonFruitIcon", CultIcon("item_" + Economy.Fruit), 42, 166, 34, 34);
            var commonFruitTxt = CrispPotentialText(dualGroup, "", 62, 148, 118, 36, 21f, Color.white, TextAlignmentOptions.MidlineLeft, outline: true);
            OfficialSprite(dualGroup, "CommonCoinIcon", GoldCoinSprite(), 42, 204, 32, 32);
            var commonGoldTxt = CrispPotentialText(dualGroup, "", 62, 186, 126, 36, 21f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);

            OfficialSprite(dualGroup, "SteadyFruitIcon", CultIcon("item_" + Economy.StableFruit) ?? CultIcon("item_" + Economy.Fruit), 226, 166, 34, 34);
            var steadyFruitTxt = CrispPotentialText(dualGroup, "", 246, 148, 126, 36, 21f, Color.white, TextAlignmentOptions.MidlineLeft, outline: true);
            OfficialSprite(dualGroup, "SteadyCoinIcon", GoldCoinSprite(), 226, 204, 32, 32);
            var steadyGoldTxt = CrispPotentialText(dualGroup, "", 246, 186, 126, 36, 21f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);

            var maxBanner = CrispPotentialText(board, "潜能已达最高等级 Lv.10！", 714, 676, 380, 72, 28f, Sun, TextAlignmentOptions.Center, outline: true);
            var feedbackTxt = CrispPotentialText(board, bannerMessage ?? "", 680, 848, 448, 44, 23f,
                new Color32(138, 255, 168, 255), TextAlignmentOptions.Center, outline: true);

            // Bottom official wallet bar.
            var ownGoldTxt = CrispPotentialText(board, "", 532, 950, 226, 44, 27f, Sun, TextAlignmentOptions.MidlineRight, outline: true);
            var ownFruitTxt = CrispPotentialText(board, "", 1138, 950, 310, 44, 26f, Sun, TextAlignmentOptions.MidlineLeft, outline: true);

            Action refresh = null;
            void DoUpgrade(bool stable)
            {
                var res = ExecutePotentialUpgrade(stable);
                if (res.Outcome == PotentialOutcome.Rejected)
                {
                    feedbackTxt.color = new Color32(255, 120, 110, 255);
                    feedbackTxt.text = "材料或金币不足，无法升级。";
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

            startBtn = OfficialButton(singleGroup, "BtnStart", ProfArt("btn_upgrade_start"), 190, 56, 251, 64, () => DoUpgrade(false));
            commonBtn = OfficialButton(dualGroup, "BtnCommon", ProfArt("btn_upgrade_common"), 102, 74, 141, 126, () => DoUpgrade(false));
            steadyBtn = OfficialButton(dualGroup, "BtnSteady", ProfArt("btn_upgrade_steady"), 278, 74, 141, 126, () => DoUpgrade(true));

            refresh = () =>
            {
                int lv = pet.PotentialLevel;
                curLvText.text = TabularDigits(lv.ToString());
                curDesc.text = $"{Catalog.PotentialName(id)} Lv.{lv}\n{Catalog.PotentialEffect(id, Math.Max(1, lv))}";

                int haveNormal = Save.GetItemCount(Economy.Fruit);
                int haveStable = Save.GetItemCount(Economy.StableFruit);
                ownGoldTxt.text = TabularDigits(Save.Gold.ToString("N0"));

                if (lv >= 10)
                {
                    nextLvText.text = "MAX";
                    nextDesc.text = "已达到最高潜能等级，战斗力加成已满！";
                    tipText.text = "";
                    oddsArrow.gameObject.SetActive(false);
                    singleGroup.gameObject.SetActive(false);
                    dualGroup.gameObject.SetActive(false);
                    maxBanner.gameObject.SetActive(true);
                    ownFruitTxt.text = TabularDigits(haveNormal.ToString("N0"));
                    return;
                }

                var price = potentialPrices.Upgrade[lv];
                bool hasDual = price.StableFruit.HasValue;
                nextLvText.text = TabularDigits((lv + 1).ToString());
                nextDesc.text = $"{Catalog.PotentialName(id)} Lv.{lv + 1}\n{Catalog.PotentialEffect(id, lv + 1)}";
                oddsArrow.gameObject.SetActive(true);
                oddsText.text = $"成功率 {price.DisplaySuccessBp / 100f:0.##}%";
                maxBanner.gameObject.SetActive(false);
                singleGroup.gameObject.SetActive(!hasDual);
                dualGroup.gameObject.SetActive(hasDual);

                bool goldOk = Save.Gold >= price.Gold;
                Color goldCol = goldOk ? (Color)Sun : new Color32(255, 110, 100, 255);

                if (!hasDual)
                {
                    tipText.text = $"失败不降级 · {Economy.CriticalPercent}% 概率暴击连升两级";
                    bool fruitOk = haveNormal >= price.Fruit;
                    singleFruitIcon.enabled = singleFruitIcon.sprite != null;
                    singleFruitTxt.text = $"×{TabularDigits(price.Fruit.ToString())}";
                    singleFruitTxt.color = fruitOk ? Color.white : new Color32(255, 110, 100, 255);
                    singleGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    singleGoldTxt.color = goldCol;
                    startBtn.interactable = fruitOk && goldOk;
                    ownFruitTxt.text = TabularDigits(haveNormal.ToString("N0"));
                }
                else
                {
                    tipText.text = $"普通升级失败有 {Economy.DropPercent}% 概率降一级\n保险升级失败不降级";
                    bool commonOk = haveNormal >= price.Fruit;
                    int stableNeed = price.StableFruit.Value;
                    bool steadyOk = haveStable >= stableNeed;
                    commonFruitTxt.text = $"潜能果×{price.Fruit}";
                    commonFruitTxt.color = commonOk ? Color.white : new Color32(255, 110, 100, 255);
                    commonGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    commonGoldTxt.color = goldCol;
                    steadyFruitTxt.text = $"稳定果×{stableNeed}";
                    steadyFruitTxt.color = steadyOk ? Color.white : new Color32(255, 110, 100, 255);
                    steadyGoldTxt.text = TabularDigits(price.Gold.ToString("N0"));
                    steadyGoldTxt.color = goldCol;
                    commonBtn.interactable = commonOk && goldOk;
                    steadyBtn.interactable = steadyOk && goldOk;
                    ownFruitTxt.text = $"{TabularDigits(haveNormal.ToString("N0"))}  (稳定×{haveStable})";
                }
            };
            refresh();
        }

        // === 3. Official EveryEffect (1247x880): Lv.1..10 complete effect table ===
        void OpenEveryEffectModal(int potentialId, int currentLevel)
        {
            CloseEveryEffectModal();
            var shade = PotentialBox(ui.Tip.parent, "OfficialEveryEffectModal", 0, 0, 1920, 1120, new Color32(0, 0, 0, 150));
            shade.raycastTarget = true;
            everyEffectModal = shade.gameObject;

            var board = CenteredRect(shade.transform, "Board", 960, 560, 1247, 880);
            var bg = board.gameObject.AddComponent<Image>();
            bg.sprite = ProfArt("every_effect_bg");
            bg.preserveAspect = true;
            bg.raycastTarget = true;

            OfficialButton(board, "BtnClose", ProfArt("btn_close"), 1163, 74, 71, 70, () => CloseEveryEffectModal());

            string potName = Catalog.PotentialName(potentialId);
            int petLv = selected?.Level ?? 100;
            int petMaxLv = selected != null ? Catalog.Pets[selected.UnitId].MaxLevel : 100;
            float rowH = 54f;
            float startY = 248f;
            for (int lv = 1; lv <= 10; lv++)
            {
                float y = startY + (lv - 1) * rowH;
                bool isCur = lv == currentLevel;
                var rowColor = isCur ? new Color32(180, 112, 24, 150)
                    : (lv % 2 == 0 ? new Color32(92, 46, 16, 120) : new Color32(68, 32, 10, 120));
                PotentialBox(board, $"Row{lv}", 134, y, 978, rowH - 4f, rowColor);

                int power = (int)(40L * lv * petLv / Math.Max(1, petMaxLv));
                Color txtCol = isCur ? (Color)Sun : new Color32(255, 240, 208, 255);
                CrispPotentialText(board, potName, 140, y, 142, rowH - 4f, 21f, txtCol);
                CrispPotentialText(board, $"Lv.{lv}", 286, y, 96, rowH - 4f, 21f, txtCol);
                CrispPotentialText(board, $"+{power}", 388, y, 174, rowH - 4f, 21f, Sun);
                CrispPotentialText(board, Catalog.PotentialEffect(potentialId, lv), 570, y, 532, rowH - 4f, 19f,
                    txtCol, TextAlignmentOptions.MidlineLeft, wrap: true);
            }
        }
    }
}
