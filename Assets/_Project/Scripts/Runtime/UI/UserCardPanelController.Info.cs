using System;
using System.Globalization;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    public sealed partial class UserCardPanelController
    {
        MainHudController hud;
        PetCollectionCatalog collectionCatalog;
        OfficialQuestCatalog questCatalog;
        FiveKingChainConfig challengeChain;
        TMP_Text titleLabel, timeLabel, titlesCount;
        long displayedMinute;
        bool editingName, showCurrentPower;
        string expandedTitle;
        int displayedTitleCount;

        int ComputeAdventureDays()
        {
            if (!string.IsNullOrEmpty(Save.CreatedUtc) &&
                DateTime.TryParse(Save.CreatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
            {
                return Mathf.Max(1, (DateTime.UtcNow.Date - dt.Date).Days + 1);
            }
            return 1;
        }

        static void ProfileHit(Transform parent, string name, float x, float y, float w, float h, Action action)
        {
            var hit = Node(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Click(hit, action);
        }

        void OpenTitles() => SwitchTab(4);
        void OpenFormation() { Close(); hud.OpenTactics(); }
        void OpenCollection() { Close(); hud.OpenPetDictionary(); }

        void DrawInfoTab()
        {
            // MyDetailInfo_1 (#315). The entire card, including both section strips and the
            // name/slot fields, is one Flash layer. Coordinates are 2x stage coordinates.
            ui.Art(drawerLayer, skin.Token("profile_card"), 1164, 141, 596, 911, false, "MyDetailInfo");
            var maskNode = Node(drawerLayer, "HeadMask", 1218, 178, 114, 114);
            maskNode.gameObject.AddComponent<RectMask2D>();
            headAvatarActor = Node(maskNode, "HeadActor", 57, usingHdSkinView ? 215 : 174, 0, 0);
            headAvatarActor.localScale = Vector3.one * (usingHdSkinView ? 0.54f : 2.25f);
            for (int i = 62; i >= 0; i--)
                headAvatarLayers[i] = CreateLayer(headAvatarActor, $"H_{i:D2}");
            Animate();

            var stats = flow.RefreshAdventure();
            var T = skin.Theme;
            void Field(int row, string key, string value)
            {
                float y = 184 + row * 33.2f;
                ui.Text(drawerLayer, key + "：", 1426, y, 109, 29, 21, T.InkPrimary, TextAlignmentOptions.Left);
                ui.Text(drawerLayer, value, 1536, y, 198, 29, 21, T.InkPrimary, TextAlignmentOptions.Left);
            }
            Field(0, "称号", Save.Adventure.TitleName ?? "无");
            Field(1, "冒险龄", $"第 {ComputeAdventureDays()} 天");
            Field(2, "初始伙伴", ClassicStarterIds.GetDisplayName(Save.StarterUnitId));
            Field(3, "所在地图", maps?.CurrentMap?.Name ?? Save.CurrentMapId);
            Field(4, "拥有精灵", $"{Save.OwnedPets.Count(p => p.StorageZone != PetStorageZone.Released)} 只");
            ProfileHit(drawerLayer, "ChooseTitle", 1390, 181, 346, 35, OpenTitles);
            DrawRename();
            DrawPower(Node(drawerLayer, "CombatPower", 0, 0, 1920, 1120), stats.Power);
            DrawTeam(Node(drawerLayer, "Team", 0, 0, 1920, 1120), stats.Power, stats.Team);
            DrawShowcase();
            DrawShortcuts();
        }

        void DrawRename()
        {
            var T = skin.Theme;
            var name = ui.Text(drawerLayer, Save.PlayerName, 1278, 362, 208, 36, 21, T.InkPrimary);
            var label = ui.Text(drawerLayer, "存档", 1491, 360, 84, 40, 21, Color.white);
            var number = ui.Text(drawerLayer, $"#{Save.SlotIndex}  {(Save.Gender == 1 ? "少女" : "少年")}",
                1577, 362, 154, 36, 21, T.InkPrimary);

            var edit = Node(drawerLayer, "Rename", 1187, 360, 304, 40).gameObject.AddComponent<Image>();
            edit.color = Color.clear;
            var hover = edit.gameObject.AddComponent<SkillHoverTrigger>();
            hover.Enter = () => { if (name) { name.text = "点击改名"; name.color = T.AccentPrimary; } };
            hover.Exit = () => { if (name) { name.text = Save.PlayerName; name.color = T.InkPrimary; } };
            Click(edit, () =>
            {
                editingName = true;
                edit.gameObject.SetActive(false);
                name.gameObject.SetActive(false);
                label.text = "确认";
                number.text = "取消";
                number.color = T.AccentPrimary;

                var box = Node(drawerLayer, "NameInput", 1278, 362, 208, 36);
                box.gameObject.SetActive(false);
                box.gameObject.AddComponent<Image>().color = Color.clear;
                var field = box.gameObject.AddComponent<TMP_InputField>();
                field.textViewport = box;
                field.textComponent = ui.Text(box, "", 0, 0, 208, 36, 21, T.InkPrimary);
                field.richText = false;
                field.characterLimit = 12;
                field.text = Save.PlayerName;
                void Confirm()
                {
                    string next = field.text.Trim();
                    if (next.Length == 0 || next.Contains('<')) { popup.Notify("请输入有效昵称。"); return; }
                    Save.PlayerName = next;
                    player.ApplyCharacter(next, Save.Gender);
                    Commit();
                }
                ProfileHit(drawerLayer, "Confirm", 1491, 360, 84, 40, Confirm);
                ProfileHit(drawerLayer, "Cancel", 1577, 360, 154, 40, DrawPage);
                field.onSubmit.AddListener(_ => Confirm());
                box.gameObject.SetActive(true);
                field.ActivateInputField();
            });
        }

        void DrawPower(RectTransform parent, int currentPower)
        {
            int power = showCurrentPower ? currentPower : Save.Adventure.PeakPower;
            var digits = power.ToString(CultureInfo.InvariantCulture).Select(c => zdlDigits[c - '0']).ToArray();
            if (digits.All(d => d))
            {
                float width = digits.Sum(d => d.rect.width) + 2 * (digits.Length - 1);
                float scale = Mathf.Min(1, 279 / width);
                float x = 1325 - width * scale / 2;
                foreach (var digit in digits)
                {
                    var size = digit.rect.size * scale;
                    ui.Art(parent, digit, x, 460 - size.y / 2, size.x, size.y, false, "PowerDigit");
                    x += size.x + 2 * scale;
                }
            }
            else ui.Text(parent, power.ToString(), 1180, 429, 290, 62, 46, skin.Theme.PowerNumber);
            ui.Art(parent, skin.Token("view_team"), 1485, 450, 31, 36);
            ProfileHit(parent, "Formation", 1470, 430, 60, 66, OpenFormation);
            if (showCurrentPower)
                ui.Text(parent, "/阵容战斗力", 1540, 445, 151, 40, 24, skin.Theme.InkSecondary, TextAlignmentOptions.Left, true);
            else ui.Art(parent, skin.Token("zdl_mark"), 1540, 452, 151, 26);
            ui.Art(parent, skin.Token("view_swap"), 1705, 447, 33, 33);
            ProfileHit(parent, "ChangeZDLType", 1533, 427, 214, 70, () =>
            {
                showCurrentPower = !showCurrentPower;
                ClearChildren(parent);
                DrawPower(parent, currentPower);
            });
        }

        void DrawTeam(RectTransform parent, int power, TeamV1 team)
        {
            var T = skin.Theme;
            bool hidden = Save.Adventure.HideTeam;
            ui.Text(parent, "出战精灵", 1188, 519, 109, 48, 25, T.InkPrimary, TextAlignmentOptions.Left, true);
            // btnShow displays the action available to the player, spHide covers the whole row.
            ui.Art(parent, skin.Token(hidden ? "eye_closed" : "eye_open"), 1303, 528, 28, 28);
            void Toggle()
            {
                Save.Adventure.HideTeam = !hidden;
                flow.SaveActive();
                ClearChildren(parent);
                DrawTeam(parent, power, team);
            }
            ProfileHit(parent, "ShowTeam", 1180, 519, 172, 48, Toggle);
            if (hidden)
            {
                Click(ui.Art(parent, skin.Token("view_hidden"), 1167, 573, 586, 197, false, "Hide"), Toggle);
                return;
            }

            string formation = PetAssetCache.GetFormationName(Save.Tactics.ActiveFormationId);
            ui.Text(parent, $"{formation}    阵容战力  {power:N0}", 1355, 519, 380, 48, 20,
                T.InkSecondary, TextAlignmentOptions.Right);
            ProfileHit(parent, "Tactics", 1355, 519, 380, 48, OpenFormation);
            var deployed = Save.GetDeployedPets();
            for (int i = 0; i < PlayerSaveProfile.FormationSlotCount; i++)
            {
                var pet = deployed.FirstOrDefault(p => p.SlotIndex == i).Pet;
                float x = 1175 + i * 114;
                if (pet == null)
                {
                    ui.Art(parent, skin.Token("medal_add"), x + 39, 648, 36, 36);
                    ProfileHit(parent, "Arrange", x, 579, 114, 181, OpenFormation);
                    continue;
                }
                ui.Art(parent, cache.GetAvatar(pet.UnitId), x + 10, 583, 94, 94, true, "Avatar");
                bool leader = team?.Leader == pet.InstanceId;
                ui.Text(parent, PetAssetCache.GetPetName(pet), x + 2, 678, 110, 27, 19, Color.white);
                ui.Text(parent, (leader ? "队长 " : "") + $"Lv.{pet.Level}", x, 705, 114, 25, 17,
                    leader ? T.AccentHighlight : Color.white);
                var member = team?.Members.FirstOrDefault(m => m.InstanceId == pet.InstanceId);
                int score = member?.Power ?? PetAssetCache.ComputeCombatPower(pet);
                ui.Text(parent, $"战力 {score}", x, 730, 114, 27, 17, Color.white);
                ProfileHit(parent, "Pet_" + i, x, 579, 114, 181, () => { Close(); hud.OpenPetDetails(pet); });
            }
        }

        int MountCount => Catalog.V1Mounts.Count(m => Data.UnlockedMountSkinIds.Contains(m.SkinId));
        int QiqiCount => Catalog.QiqiForms.Count(q => Data.UnlockedQiqiIds.Contains(q.Id));

        void DrawMountIcon(Transform parent, Rect area, bool activeOnly)
        {
            int id = Data.ActiveMountSkinId;
            if (id <= 0 && !activeOnly)
                id = Catalog.V1Mounts.FirstOrDefault(m => Data.UnlockedMountSkinIds.Contains(m.SkinId))?.SkinId ?? 0;
            if (id > 0) DrawWorldPreview(parent, new[] { id }, Motion.Ride, area, Color.white);
            else ui.Art(parent, skin.Token("medal_add"), area.center.x - 18, area.center.y - 18, 36, 36);
        }

        void DrawShowcase()
        {
            var T = skin.Theme;
            ui.Text(drawerLayer, "收集展示", 1188, 777, 160, 48, 25, T.InkPrimary, TextAlignmentOptions.Left, true);
            ui.Text(drawerLayer, "冒险历程  〉", 1496, 777, 245, 48, 20, T.InkSecondary, TextAlignmentOptions.Right);
            ProfileHit(drawerLayer, "Journey", 1165, 777, 585, 48, () => SwitchTab(5));
            Transform Entry(int index, string text, int count, int total, Action open)
            {
                var slot = Node(drawerLayer, text, 1166 + index * 146, 831, 146, 151);
                ui.Text(slot, text, 0, 92, 146, 26, 19, Color.white);
                ui.Text(slot, $"{count} / {total}", 0, 118, 146, 27, 19, Color.white);
                ProfileHit(slot, "Open", 0, 0, 146, 151, open);
                return slot;
            }
            var book = CollectionService.GetCollectionProgress(collectionCatalog, Save);
            var dictionary = Entry(0, "精灵图鉴", book.Collected, book.Total, OpenCollection);
            ui.Art(dictionary, skin.Token("foot_book"), 34, 9, 78, 79);
            var wardrobe = Entry(1, "套装", Catalog.Suits.Count(OwnsSuit), Catalog.Suits.Count, () =>
            {
                suitMode = true;
                SwitchTab(1);
            });
            DrawWardrobePreview(wardrobe, Catalog.BaseClassic.Values.Concat(Data.EquippedClothIds).ToArray(),
                new Rect(12, 6, 122, 85), Color.white);
            var mount = Entry(2, "经典坐骑", MountCount, Catalog.V1Mounts.Count, () => SwitchTab(2));
            DrawMountIcon(mount, new Rect(13, 9, 120, 79), false);
            var partner = Entry(3, "奇奇形态", QiqiCount, Catalog.QiqiForms.Count, () => SwitchTab(3));
            ui.Art(partner, CompanionThumb(Data.ActiveQiqiId) ?? skin.Token("medal_add"), 31, 10, 84, 78);

            ui.Text(drawerLayer, $"胜利：{Save.Adventure.BattleWins:N0} 场", 1242, 993, 205, 52, 21,
                T.InkPrimary, TextAlignmentOptions.Left);
            ProfileHit(drawerLayer, "Record", 1165, 990, 292, 62, () => SwitchTab(5));
            titlesCount = ui.Text(drawerLayer, "", 1540, 993, 205, 52, 21,
                T.InkPrimary, TextAlignmentOptions.Left);
            RefreshDuration();
            ProfileHit(drawerLayer, "Titles", 1457, 990, 292, 62, OpenTitles);
        }

        void DrawShortcuts()
        {
            // Keep the six native pedestals. Social counters have no offline source.
            ui.Art(drawerLayer, skin.Token("foot_stands"), 192, 964, 841, 100, false, "FootStands");
            void Stand(float cx, string label, Sprite icon, Action open)
            {
                if (icon) ui.Art(drawerLayer, icon, cx - 38, 967, 76, 68);
                var text = ui.Text(drawerLayer, label, cx - 52, 1028, 104, 28, 18, Color.white);
                text.outlineColor = skin.Theme.NameplateOutline;
                text.outlineWidth = 0.18f;
                ProfileHit(drawerLayer, label, cx - 64, 963, 128, 95, open);
            }
            Stand(255, "图鉴", skin.Token("foot_book"), OpenCollection);
            DrawMountIcon(drawerLayer, new Rect(355, 968, 98, 65), true);
            Stand(404, "坐骑", null, () => SwitchTab(2));
            Stand(554, "布阵", skin.Token("foot_star"), OpenFormation);
            Stand(694, "伙伴", CompanionThumb(Data.ActiveQiqiId) ?? skin.Token("medal_add"), () => SwitchTab(3));
            Stand(835, "历程", skin.Token("medal_trophy"), () => SwitchTab(5));
            Stand(975, "称号", skin.Token("medal_badge"), OpenTitles);
        }

        string TitleProgress => $"{Save.Adventure.Titles.Count} / {AdventureRecord.TitleList.Length}";

        void RefreshDuration()
        {
            displayedMinute = Save.Adventure.Minutes;
            if (timeLabel) timeLabel.text = Save.Adventure.Duration;
            if (titlesCount) titlesCount.text = (tab == 0 ? "称号：" : "") + TitleProgress;
        }

        void DrawJourney(int maxLevel)
        {
            var T = skin.Theme;
            var parent = drawerLayer;
            var global = QuestService.GetGlobalStats(Save, questCatalog);
            var rec = QuestService.GetRecommendedNextQuest(Save, questCatalog);
            var progress = rec.IsHeadPhase
                ? new RegionQuestStats(rec.PhaseCompleted, rec.PhaseTotal)
                : rec.HasTarget ? QuestService.GetRegionStats(Save, questCatalog, rec.Region.Id)
                                : global;
            string phase = rec.IsHeadPhase ? "五王主线" : rec.HasTarget ? "区域主线" : "主线任务";
            string task = rec.HasTarget ? rec.Quest.Name : "已完成全部主线";
            if (Save.PrologueStep != PrologueStep.Completed)
            {
                phase = "序章进度";
                progress = new RegionQuestStats((int)Save.PrologueStep, (int)PrologueStep.Completed);
                task = Save.PrologueStep switch
                {
                    PrologueStep.PickStarter => "选择初始伙伴",
                    PrologueStep.FirstBattleWin or PrologueStep.SecondBattleLose => "与乐飞对战",
                    PrologueStep.ReceiveQiqi => "领取奇奇",
                    PrologueStep.HospitalHeal => "前往精灵医院",
                    PrologueStep.ItemshopClaimBalls => "领取精灵球",
                    PrologueStep.CatchPigAndArrange => "捕捉小土猪并布阵",
                    PrologueStep.RematchAndGraduate => "再次挑战乐飞",
                    _ => "初到奥奇广场"
                };
                task = "序章 · " + task;
            }
            ui.Art(parent, skin.Token("title_list"), 1166, 138, 586, 294, false, "JourneyHeader");
            ui.Text(parent, "当前主线", 1196, 139, 245, 54, 29, Color.white, TextAlignmentOptions.Left, true);
            ProfileHit(parent, "Quest", 1166, 195, 586, 170, () => { Close(); hud.OpenQuest(); });
            ui.Text(parent, task, 1210, 212, 496, 64, 29, T.AccentPrimary, TextAlignmentOptions.Center, true);
            ui.Text(parent, $"{phase}    {progress.Completed} / {progress.Total}", 1210, 282, 496, 44, 22, T.InkSecondary);
            ui.Text(parent, "冒险历程", 1196, 374, 245, 54, 29, Color.white, TextAlignmentOptions.Left, true);
            ui.Text(parent, $"任务完成   {global.Completed} / {global.Total}", 1452, 374, 268, 54, 20, Color.white, TextAlignmentOptions.Right);

            for (int i = 0; i < 2; i++)
                ui.Art(parent, skin.Token("title_detail"), 1169, 444 + 306 * i, 579, 297, false, "RecordGroup");
            TMP_Text Add(int row, int col, string key, string value, bool emphasis = false)
            {
                float x = 1186 + col * 281, y = 473 + row / 3 * 306 + row % 3 * 89;
                ui.Text(parent, key, x, y, 117, 40, 20, T.InkSecondary, TextAlignmentOptions.Left);
                return ui.Text(parent, value, x + 117, y, 143, 40, 21, emphasis ? T.AccentPrimary : T.InkPrimary,
                    TextAlignmentOptions.Right, true);
            }
            void Ratio(int row, int col, string key, int count, int total) =>
                Add(row, col, key, $"{count} / {total}", total > 0 && count == total);

            var book = CollectionService.GetCollectionProgress(collectionCatalog, Save);
            var clothes = Catalog.Items.Where(i => !i.IsBase).Select(i => i.Id).ToArray();
            var outfits = Catalog.Suits.Count(OwnsSuit);
            var skins = UserCardSkinPack.LoadRegistry(ui.Store).Where(s => UserCardSkinPack.IsInstalled(ui.Store, s.Id)).ToArray();
            Ratio(0, 0, "图鉴收集", book.Collected, book.Total);
            Add(0, 1, "拥有精灵", $"{Save.OwnedPets.Count(p => p.StorageZone != PetStorageZone.Released)} 只");
            Ratio(1, 0, "修尔试炼", ChallengeCoreService.GetClearedTrialCount(Save, challengeChain), challengeChain.XiuErTest.Stages.Length);
            Ratio(1, 1, "套装收集", outfits, Catalog.Suits.Count);
            Ratio(2, 0, "衣柜装扮", clothes.Count(Data.UnlockedClothIds.Contains), clothes.Length);
            Ratio(2, 1, "经典坐骑", MountCount, Catalog.V1Mounts.Count);
            Ratio(3, 0, "奇奇形态", QiqiCount, Catalog.QiqiForms.Count);
            Ratio(3, 1, "形象卡皮肤", skins.Count(s => Data.UnlockedUserCardSkinIds.Contains(s.Id)), skins.Length);
            Add(4, 0, "满级精灵", $"{maxLevel} 只");
            Add(4, 1, "战斗胜利", $"{Save.Adventure.BattleWins:N0} 场");
            timeLabel = Add(5, 0, "游戏时长", "");
            titlesCount = Add(5, 1, "冒险称号", TitleProgress, true);
            ProfileHit(parent, "ChooseTitle", 1467, 943, 260, 65, OpenTitles);
            RefreshDuration();
        }

        void DrawTitles()
        {
            // TitlePanelOb: current title preview, expandable list and a separate wear checkbox.
            var T = skin.Theme;
            var record = Save.Adventure;
            displayedTitleCount = record.Titles.Count;
            ui.Art(drawerLayer, skin.Token("title_header"), 1166, 138, 586, 294, false, "TitlePanel");
            ui.Text(drawerLayer, record.TitleName ?? "未佩戴称号", 1210, 216, 500, 94, 35,
                T.AccentPrimary, TextAlignmentOptions.Center, true);
            ui.Text(drawerLayer, "已解锁   " + TitleProgress, 1480, 374, 244, 54, 20, Color.white, TextAlignmentOptions.Right);
            float y = 451;
            foreach (var (id, name, condition) in AdventureRecord.TitleList)
            {
                bool owned = record.Titles.Contains(id);
                bool worn = id == record.ActiveTitle;
                bool expanded = expandedTitle == id;
                var row = ui.Art(drawerLayer, skin.Token("title_row"), 1169, y, 580, 51, false, "Title_" + id);
                var arrow = ui.Art(row.transform, skin.Token("title_arrow"), 19, 11, 19, 29);
                if (expanded)
                {
                    arrow.rectTransform.anchoredPosition = new Vector2(43, -16);
                    arrow.rectTransform.localEulerAngles = new Vector3(0, 0, -90);
                }
                ui.Text(row.transform, name, 58, 0, 292, 51, 23, owned ? T.InkPrimary : T.InkSecondary,
                    TextAlignmentOptions.Left, worn);
                ui.Text(row.transform, worn ? "佩戴中" : owned ? "佩戴" : "未解锁", 358, 0, 149, 51, 20,
                    owned ? T.AccentPrimary : T.InkSecondary, TextAlignmentOptions.Right);
                Click(row, () => { expandedTitle = expanded ? null : id; DrawPage(); });
                if (owned)
                {
                    ui.Art(row.transform, skin.Token(worn ? "title_tick" : "title_empty"), 526, 9, worn ? 39 : 32, 32);
                    ProfileHit(row.transform, "Equip", 394, 0, 186, 51, () =>
                    {
                        if (!record.Equip(worn ? "" : id)) return;
                        flow.SaveActive();
                        DrawPage();
                    });
                }
                y += 62;
                if (expanded)
                {
                    ui.Text(drawerLayer, $"获得条件    {condition}", 1226, y, 506, 61, 20, T.InkSecondary, TextAlignmentOptions.Left);
                    y += 83;
                }
            }
        }
    }
}
