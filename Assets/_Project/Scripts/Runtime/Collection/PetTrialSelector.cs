using System;
using System.Collections.Generic;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.Collection
{
    // Lives on top of the book. All four lineups
    // come from the same data service that prepares the actual fight.
    internal sealed class PetTrialSelector
    {
        readonly CollectionAssetStore store;
        readonly PlayerSaveProfile save;
        readonly UnitCatalog catalog;
        readonly BattleRuleSetV1 rules;
        readonly List<OwnedPetInstance> owned;
        readonly int unitId;
        readonly uint seed;
        readonly int[] opponents = new int[4];
        readonly RectTransform root, body;
        readonly Action<PetTrialRequest> launch;
        int selected, ownedIndex;
        bool useOwned;

        public PetTrialSelector(Transform parent, CollectionAssetStore store, PetTrialRequest initial,
            PlayerSaveProfile save, UnitCatalog catalog, BattleRuleSetV1 rules, Action close, Action<PetTrialRequest> launch)
        {
            this.store = store;
            this.save = save;
            this.catalog = catalog;
            this.rules = rules;
            this.launch = launch;
            unitId = initial.UnitId;
            seed = initial.Seed;
            selected = initial.Scenario;
            opponents[selected] = initial.Opponent;
            owned = save.OwnedPets.FindAll(p => p.UnitId == unitId && p.StorageZone != PetStorageZone.Released);
            int match = owned.FindIndex(p => p.InstanceId == initial.InstanceId);
            useOwned = match >= 0;
            ownedIndex = Math.Max(0, match);

            root = Node(parent, "PetTrialSelector", 0, 0, StageWidth, StageHeight);
            var dimmer = store.PlaceBox(root, "Dismiss", 0, 0, StageWidth, StageHeight, new Color(0, 0, 0, .58f));
            store.BindClick(dimmer, close, false);
            var panel = store.PlaceSlicedSpriteAt(root, "trial_panel", 334, 124, 1252, 872, true).transform;
            store.Label(panel, "精灵试用", 200, 7, 852, 72, 42, Color.white, TextAnchor.MiddleCenter,
                true, Hex(0x9c4906));
            var cross = store.PlaceSpriteAt(panel, "btn_close", 1172, 16, 58, 58);
            cross.name = "TrialClose";
            Hover(store.BindClick(cross, close));
            body = Node(panel, "Choices", 0, 0, 1252, 872);
            Refresh();
        }

        internal static void Hover(Button button, float scale = 1.05f) =>
            button.gameObject.AddComponent<UiHoverJuicyButton>()
                .Configure(button, scale, .97f, 0, null, true, true, false);

        public void Close()
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        PetTrialRequest Request(int scenario) => new()
        {
            UnitId = unitId, Scenario = scenario, Opponent = opponents[scenario],
            InstanceId = useOwned ? owned[ownedIndex].InstanceId : null, Seed = seed
        };

        void Refresh()
        {
            ClearChildren(body);
            for (int i = 0; i < 4; i++)
            {
                var preview = PetTrialService.Preview(Request(i), save, catalog, rules);
                Scenario(i, preview);
                if (selected != i) continue;
                Profile(preview);
                Team(preview);
            }

            var play = store.PlaceSpriteAt(body, "trial_go", 949, 719, 217, 86, false);
            play.name = "TrialStart";
            store.Label(play.transform, "开始试用", 0, -2, 217, 86, 33, Color.white,
                TextAnchor.MiddleCenter, true, Hex(0xab1809));
            Hover(store.BindClick(play, () => launch(Request(selected))));
        }

        void Profile(PetTrialPreview preview)
        {
            var portrait = Node(body, "Portrait", 80, 105, 158, 145).gameObject.AddComponent<Image>();
            portrait.sprite = store.GetPetPortrait(unitId);
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            TextLine(body, catalog[unitId].Name, 272, 113, 345, 48, 35, 0x573116);
            TextLine(body, $"Lv.{preview.Level}     战力 {preview.Power}", 272, 164, 370, 48, 30, 0xb3440a);
            TextLine(body, "双方同级，满血入场", 272, 213, 365, 38, 23, 0x7f5928, false);

            Mode("TrialStandard", "标准试用", 674, false);
            Mode("TrialOwned", "我的培养", 936, true);
            if (!useOwned)
            {
                TextLine(body, owned.Count == 0 ? "未拥有此形态，可使用标准培养" : "各项天赋 15，无星神、潜能未激发",
                    639, 202, 560, 46, 24, 0x82501d, false, true);
                return;
            }

            var pet = owned[ownedIndex];
            string label = string.IsNullOrWhiteSpace(pet.Nickname) ? catalog[unitId].Name : pet.Nickname;
            string zone = pet.StorageZone == PetStorageZone.Bag ? "背包" : "仓库";
            TextLine(body, $"{zone}  ·  {label}    {ownedIndex + 1}/{owned.Count}",
                722, 202, 396, 46, 25, 0x593c20, true, true);
            if (owned.Count > 1)
                Arrows(body, "TrialInstance", 682, 1124, 201, step =>
                {
                    ownedIndex = (ownedIndex + step + owned.Count) % owned.Count;
                    Refresh();
                });
        }

        void Mode(string key, string label, float x, bool mine)
        {
            bool active = mine == useOwned;
            var tab = store.PlaceSpriteAt(body, active ? "trial_gold" : "trial_blue", x, 111, 226, 80, false);
            tab.name = key;
            var text = store.Label(tab.transform, label, 0, -2, 226, 80, 29, Color.white,
                TextAnchor.MiddleCenter, true, Hex(active ? 0x9a4806 : 0x07509b));
            if (mine && owned.Count == 0)
            {
                tab.color = new Color(.68f, .68f, .68f, .66f);
                text.color = new Color(1f, 1f, 1f, .85f);
            }
            else if (!active)
                Hover(store.BindClick(tab, () => { useOwned = mine; Refresh(); }));
        }

        void Scenario(int index, PetTrialPreview preview)
        {
            bool active = selected == index;
            var card = store.PlaceSlicedSpriteAt(body, "trial_slot", 58 + index % 2 * 578, 268 + index / 2 * 214, 558, 198);
            card.name = "TrialScenario" + index;
            Hover(store.BindClick(card, () => { selected = index; Refresh(); }), 1.015f);
            var parent = card.transform;
            store.PlaceExternalSpriteAt(parent, "Battlefield", PetTrialArt.Background(index), 24, 24, 206, 120);
            store.PlaceSpriteAt(parent, active ? "btn_online" : "btn_online_off", 29, 29, 42, 42);
            var size = $"{preview.Allies.Length}v{preview.Enemies.Length}";
            TextLine(parent, $"{PetTrialService.ScenarioName(index)}   {size}", 16, 144, 222, 38,
                26, active ? 0xb23b09 : 0x1c4670, true, true);

            string hint = index switch
            {
                0 => "体验选敌和超杀效果",
                1 => "比较输出和生存能力",
                2 => "观察阵容搭配和群攻",
                _ => "测试首领专属效果"
            };
            TextLine(parent, hint, 236, 22, 304, 42, 25, 0x163b60, true, true);

            int[] enemies = preview.Enemies;
            bool single = enemies.Length == 1;
            int count = enemies.Length;
            int width = count > 3 ? 58 : 78;
            float start = 388 - count * width * .5f;
            for (int i = 0; i < count; i++)
            {
                int id = enemies[i];
                float x = start + i * width;
                var sprite = store.GetPetAvatar(id);
                if (sprite == null) continue;
                var icon = Node(parent, "Opponent" + id, x + 2, 65 + (78 - width) / 2f, width - 4, width - 4)
                    .gameObject.AddComponent<Image>();
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }

            if (single)
            {
                Arrows(parent, index == 1 ? "TrialOpponent" : "TrialBoss", 304, 445, 78, step =>
                {
                    int options = index == 1 ? 3 : 2;
                    opponents[index] = (opponents[index] + options + step) % options;
                    selected = index;
                    Refresh();
                });
            }
            string subtitle = count > 3 ? "梦之队混编"
                : string.Join("、", Array.ConvertAll(enemies, id => catalog[id].Name));
            TextLine(parent, subtitle, 236, 143, 304, 39, 23, 0x245075, false, true);
        }

        void Team(PetTrialPreview preview)
        {
            string names = string.Join("、", Array.ConvertAll(preview.Allies, id => catalog[id].Name));
            TextLine(body, "我方  " + names, 78, 713, 838, 48, 27, 0x58391b);
            TextLine(body, "试用不消耗生命，不获得奖励和经验。", 78, 761, 838, 48, 24, 0x785227, false);
        }

        void Arrows(Transform parent, string key, float left, float right, float y, Action<int> move)
        {
            var prev = store.PlaceSpriteAt(parent, "btn_prev", left, y, 31, 49);
            var next = store.PlaceSpriteAt(parent, "btn_next", right, y, 31, 49);
            prev.name = key + "Prev";
            next.name = key + "Next";
            Hover(store.BindClick(prev, () => move(-1)));
            Hover(store.BindClick(next, () => move(1)));
        }

        void TextLine(Transform parent, string value, float x, float y, float w, float h, int size, int rgb,
            bool bold = true, bool center = false)
        {
            var label = store.Label(parent, value, x, y, w, h, size, Hex(rgb),
                center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, bold);
            label.supportRichText = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 17;
            label.resizeTextMaxSize = size;
            label.verticalOverflow = VerticalWrapMode.Truncate;
        }
    }
}
