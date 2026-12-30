using System;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.Collection
{
    public sealed partial class PetCollectionPanelController
    {
        internal sealed class Bookmark
        {
            public int Element, Role, Acquire, Page, Unit;
            public bool Collected;
            public string Keyword;
        }

        internal event Action<PetTrialRequest> TrialRequested;
        PetTrialSelector selector;
        BattleRuleSetV1 trialRules;

        internal Bookmark CaptureBookmark() => new()
        {
            Element = elementIdx, Role = roleIdx, Acquire = acquireIdx,
            Page = currentPage, Unit = selectedUnitId, Collected = onlyCollected, Keyword = searchKeyword
        };

        internal void RestoreBookmark(Bookmark bookmark, PetTrialRequest reopenSelector = null)
        {
            elementIdx = bookmark.Element;
            roleIdx = bookmark.Role;
            acquireIdx = bookmark.Acquire;
            currentPage = bookmark.Page;
            selectedUnitId = bookmark.Unit;
            onlyCollected = bookmark.Collected;
            searchKeyword = bookmark.Keyword;
            searchInput.SetTextWithoutNotify(searchKeyword);
            Open();
            if (reopenSelector != null) OpenTrial(reopenSelector);
        }

        internal void HandleEscape()
        {
            if (selector != null) CloseTrial();
            else if (openFilterMenu >= 0) { openFilterMenu = -1; Rebuild(); }
            else Close();
        }

        void CloseTrial()
        {
            selector?.Close();
            selector = null;
        }

        void OpenTrial(PetTrialRequest request)
        {
            if (selector != null) return;
            var flow = GameFlowManager.Instance;
            trialRules ??= RuleSetFactory.CreateCultivationV1(flow.CultivationV1);
            selector = new PetTrialSelector(panelRoot, store, request, activeSave,
                flow.FullUnitCatalog, trialRules, CloseTrial, trial => TrialRequested?.Invoke(trial));
        }

        void BuildTrialEntry(PetCollectionEntry entry)
        {
            var units = GameFlowManager.Instance?.FullUnitCatalog;
            if (units == null || !units.TryGetValue(entry.UnitId, out var unit)) return;
            SkillCard(ClassicSkillBook.Describe(unit, false), false, 1044);
            SkillCard(ClassicSkillBook.Describe(unit, true), true, 1316);
            // The standalone CollectionPreview scene has no battle navigation host.
            if (TrialRequested == null) return;
            var open = store.PlaceSpriteAt(coreGroup, "trial_go", 1454, 521, 119, 56);
            open.name = "TrialOpen";
            store.Label(open.transform, "试用", 0, -2, 119, 56, 34, Color.white,
                TextAnchor.MiddleCenter, true, Hex(0xc90303));
            PetTrialSelector.Hover(store.BindClick(open, () => OpenTrial(new PetTrialRequest
            {
                UnitId = entry.UnitId, Scenario = entry.IsBossKiller ? 3 : 0
            })));
        }

        void SkillCard(Skill skill, bool super, float x)
        {
            const float y = 602, scale = .86f;
            string key = super ? "skill_card_super" :
                PetBagPanelController.UsesMagicCard(skill) ? "skill_card_normal_magic" : "skill_card_normal_phys";
            var hit = store.PlaceSpriteAt(coreGroup, key, x, y, 303 * scale, (super ? 115 : 116) * scale, true, true);
            hit.name = super ? "SkillSuper" : "SkillNormal";
            // Same label rectangle as petbag-v1-layout, relative to the glossy name plate.
            var name = store.Label(hit.transform, skill.Name, (super ? 115 : 116) * scale, (super ? 22 : 24) * scale,
                153 * scale, 77 * scale, 24, Hex(0xffdf36), TextAnchor.MiddleCenter, true, Hex(0x382069));
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 17;
            name.resizeTextMaxSize = 24;
            name.verticalOverflow = VerticalWrapMode.Truncate;
            int lines = Mathf.CeilToInt(skill.LoreDescription.Length / 21f);
            int height = 80 + 30 * Mathf.Clamp(lines, 1, 3);
            var tip = store.Tip(coreGroup, "", 1040, y - height - 15, 552, height);
            // Build up the opacity of the translucent Flash tooltip over book text.
            store.Tip(tip.transform, "", 0, 0, 552, height);
            store.Tip(tip.transform, "", 0, 0, 552, height);
            store.Label(tip.transform, skill.Name, 22, 8, 508, 43, 27, Hex(0xffdf78), TextAnchor.MiddleLeft, true);
            var description = store.Label(tip.transform, skill.LoreDescription, 22, 51, 508, height - 60, 24,
                Color.white, TextAnchor.UpperLeft);
            description.resizeTextForBestFit = true;
            description.resizeTextMinSize = 17;
            description.resizeTextMaxSize = 24;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            tip.gameObject.SetActive(false);
            var trigger = hit.gameObject.AddComponent<SkillHoverTrigger>();
            trigger.Enter = () =>
            {
                tip.transform.SetAsLastSibling();
                tip.gameObject.SetActive(true);
            };
            trigger.Exit = () => tip.gameObject.SetActive(false);
        }
    }
}
