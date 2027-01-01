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
        TMP_Text timeLabel, titlesCount, winsLabel;
        int displayedWins;
        long displayedMinute;
        Action cancelRename;
        bool showCurrentPower;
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

        void OpenTitles() => SwitchTab(2);
        void OpenFormation() { Close(); hud.OpenTactics(); }
        void OpenCollection() { Close(); hud.OpenPetDictionary(); }

        void DrawInfoTab()
        {
            // MyDetailInfo_1 at 2x stage coordinates. The name field has two widths.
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
            void Field(int row, string key, string value, float width = 275, float size = 28)
            {
                float y = 178 + row * 43;
                ui.Text(drawerLayer, key, 1376, y, 77, 42, 25, T.InkSecondary, TextAlignmentOptions.Left);
                ui.Text(drawerLayer, value, 1460, y, width, 42, size, row == 0 ? T.AccentPrimary : T.InkPrimary,
                    TextAlignmentOptions.Left, true);
            }
            Field(0, "称号", Save.Adventure.TitleName ?? "无");
            ProfileHit(drawerLayer, "ChooseTitle", 1348, 178, 387, 43, OpenTitles);
            Field(1, "冒险龄", $"{ComputeAdventureDays()} 天", 80);
            ui.Text(drawerLayer, "游玩时长", 1550, 221, 103, 42, 25, T.InkSecondary, TextAlignmentOptions.Left);
            timeLabel = ui.Text(drawerLayer, "", 1655, 221, 90, 42, 28, T.InkPrimary, TextAlignmentOptions.Left, true);
            Field(2, "存档", $"第{Save.SlotIndex}档", 80, 26);
            ui.Text(drawerLayer, "初始伙伴", 1550, 264, 103, 42, 25, T.InkSecondary, TextAlignmentOptions.Left);
            var starter = cache.GetAvatar(Save.StarterUnitId);
            if (starter) ui.Art(drawerLayer, starter, 1655, 270, 30, 30, true, "StarterAvatar");
            ui.Text(drawerLayer, ClassicStarterIds.GetDisplayName(Save.StarterUnitId),
                starter ? 1688 : 1655, 264, 57, 42, 26, T.InkPrimary, TextAlignmentOptions.Left, true);
            DrawRename();
            DrawPower(Node(drawerLayer, "CombatPower", 0, 0, 1920, 1120), stats.Power);
            DrawTeam(drawerLayer, stats.Team);
            DrawShowcase();
        }

        void DrawRename()
        {
            var T = skin.Theme;
            var row = Node(drawerLayer, "Rename", 1186, 325, 550, 57);
            var plate = ui.Art(row, skin.Token("name_field", new Vector4(109, 0, 5, 0)),
                0, 0, 451, 57, false, "NamePlate");
            plate.type = Image.Type.Sliced;
            var name = ui.Text(row, Save.PlayerName, 110, 0, 332, 57, 28, T.InkPrimary, TextAlignmentOptions.Center, true);

            void ActionButton(Transform parent, string caption, float x, Action action, bool secondary = false)
            {
                var art = ui.Art(parent, skin.Token(secondary ? "name_cancel" : "name_action"),
                    x, 0, 92, 57, false, caption);
                ui.Text(art.transform, caption, 0, 0, 92, 57, 25, secondary ? T.InkSecondary : Color.white,
                    TextAlignmentOptions.Center, true);
                var button = Click(art, action);
                var colors = button.colors;
                colors.normalColor = secondary ? Color.white : new Color32(255, 210, 235, 255);
                colors.highlightedColor = secondary ? T.AccentPrimary : Color.white;
                colors.pressedColor = new Color32(175, 180, 200, 255);
                colors.fadeDuration = 0.07f;
                button.colors = colors;
                button.transition = Selectable.Transition.ColorTint;
            }

            var display = Node(row, "Display", 0, 0, 550, 57);
            ProfileHit(display, "EditName", 0, 0, 451, 57, BeginEdit);
            ActionButton(display, "修改", 458, BeginEdit);

            void BeginEdit()
            {
                if (cancelRename != null) return;
                display.gameObject.SetActive(false);
                name.gameObject.SetActive(false);
                plate.rectTransform.sizeDelta = new Vector2(352, 57);
                var editor = Node(row, "Editor", 0, 0, 550, 57);
                var box = Node(editor, "NameInput", 105, 2, 242, 53);
                box.gameObject.SetActive(false);
                box.gameObject.AddComponent<Image>().color = Color.clear;
                box.gameObject.AddComponent<RectMask2D>();
                var field = box.gameObject.AddComponent<TMP_InputField>();
                field.textViewport = box;
                field.textComponent = ui.Text(box, "", 0, 0, 242, 53, 27, T.InkPrimary, TextAlignmentOptions.Left);
                field.richText = false;
                field.characterLimit = 12;
                field.onFocusSelectAll = true;
                field.customCaretColor = true;
                field.caretColor = T.AccentPrimary;
                field.caretWidth = 2;
                field.text = Save.PlayerName;

                void EndEdit()
                {
                    cancelRename = null;
                    editor.gameObject.SetActive(false);
                    Destroy(editor.gameObject);
                    plate.rectTransform.sizeDelta = new Vector2(451, 57);
                    name.text = Save.PlayerName;
                    name.gameObject.SetActive(true);
                    display.gameObject.SetActive(true);
                }

                void Confirm()
                {
                    if (cancelRename == null || field.wasCanceled) return;
                    string next = field.text.Trim();
                    if (next.Length == 0 || next.Contains('<'))
                    {
                        popup.Notify(next.Length == 0 ? "奥奇名不能为空。" : "奥奇名中不能包含 < 符号。");
                        field.ActivateInputField();
                        return;
                    }
                    if (next != Save.PlayerName)
                    {
                        Save.PlayerName = next;
                        player.ApplyCharacter(next, Save.Gender);
                        flow.SaveActive();
                        RefreshHeader();
                    }
                    EndEdit();
                }

                cancelRename = EndEdit;
                ActionButton(editor, "取消", 359, EndEdit, true);
                ActionButton(editor, "确定", 458, Confirm);
                field.onSubmit.AddListener(_ => Confirm());
                box.gameObject.SetActive(true);
                field.ActivateInputField();
            }
        }

        void DrawPower(RectTransform parent, int currentPower)
        {
            var currentLabel = skin.Token("zdl_current");
            bool current = currentLabel && showCurrentPower;
            int power = current ? currentPower : Save.Adventure.PeakPower;
            var digits = power.ToString(CultureInfo.InvariantCulture).Select(c => zdlDigits[c - '0']).ToArray();
            bool hasDigits = digits.All(d => d);
            float width = hasDigits ? digits.Sum(d => d.rect.width) + 2 * (digits.Length - 1) : digits.Length * 30;
            float scale = Mathf.Min(1, 279 / width);
            float total = width * scale + 24 + 151 + (currentLabel ? 14 + 33 : 0);
            float x = 1460 - total / 2;
            float labelX = x + width * scale + 24;
            if (hasDigits)
            {
                foreach (var digit in digits)
                {
                    var size = digit.rect.size * scale;
                    ui.Art(parent, digit, x, 451 - size.y / 2, size.x, size.y, false, "PowerDigit");
                    x += size.x + 2 * scale;
                }
            }
            else ui.Text(parent, power.ToString(), x, 420, width * scale, 62, 46, skin.Theme.PowerNumber);
            ui.Art(parent, current ? currentLabel : skin.Token("zdl_mark"), labelX, 438, 151, 26);
            if (!currentLabel) return;
            ui.Art(parent, skin.Token("view_swap"), labelX + 165, 434.5f, 33, 33);
            ProfileHit(parent, "ChangeZDLType", labelX - 8, 418, 214, 70, () =>
            {
                showCurrentPower = !showCurrentPower;
                ClearChildren(parent);
                DrawPower(parent, currentPower);
            });
        }

        void DrawTeam(Transform parent, TeamV1 team)
        {
            var T = skin.Theme;
            ui.Text(parent, "当前出战阵容", 1188, 519, 205, 48, 25, T.InkPrimary, TextAlignmentOptions.Left, true);
            string formation = PetAssetCache.GetFormationName(Save.Tactics.ActiveFormationId);
            ui.Text(parent, formation, 1420, 519, 315, 48, 20, T.InkSecondary, TextAlignmentOptions.Right);
            ProfileHit(parent, "Tactics", 1180, 519, 555, 48, OpenFormation);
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
                ui.Art(parent, cache.GetAvatar(pet.UnitId), x + 6, 589, 102, 102, true, "Avatar");
                bool leader = team?.Leader == pet.InstanceId;
                ui.Text(parent, PetAssetCache.GetPetName(pet), x + 2, 698, 110, 27, 19, Color.white);
                ui.Text(parent, (leader ? "队长 " : "") + $"Lv.{pet.Level}", x, 726, 114, 25, 17,
                    leader ? T.AccentHighlight : Color.white);
                ProfileHit(parent, "Pet_" + i, x, 579, 114, 181, () => { Close(); hud.OpenPetDetails(pet); });
            }
        }

        int MountCount => Catalog.V1Mounts.Count(m => Data.UnlockedMountSkinIds.Contains(m.SkinId));
        int QiqiCount => Catalog.QiqiForms.Count(q => Data.UnlockedQiqiIds.Contains(q.Id));

        void DrawShowcase()
        {
            var T = skin.Theme;
            ui.Text(drawerLayer, "收集展示", 1188, 777, 160, 48, 25, T.InkPrimary, TextAlignmentOptions.Left, true);
            ui.Text(drawerLayer, "冒险历程  〉", 1496, 777, 245, 48, 20, T.InkSecondary, TextAlignmentOptions.Right);
            ProfileHit(drawerLayer, "Journey", 1165, 777, 585, 48, () => SwitchTab(3));
            RectTransform Entry(int index, string text, int count, int total, Action open)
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
            RectTransform mountIcon = null, partnerIcon = null;
            RectTransform mount = null, partner = null;
            mount = Entry(2, "经典坐骑", MountCount, Catalog.V1Mounts.Count, () => OpenMounts(RefreshMount));
            partner = Entry(3, "奇奇形态", QiqiCount, Catalog.QiqiForms.Count, () => OpenQiqi(RefreshPartner));
            void RefreshMount()
            {
                mountIcon = Replace(mount, mountIcon, "Mount", 0, 0, 146, 92);
                int id = Data.ActiveMountSkinId;
                if (id > 0)
                    DrawWorldPreview(mountIcon, new[] { id }, Motion.Ride, new Rect(13, 9, 120, 79), Color.white, id);
                else ui.Art(mountIcon, skin.Token("medal_add"), 55, 30, 36, 36);
            }
            void RefreshPartner()
            {
                partnerIcon = Replace(partner, partnerIcon, "Qiqi", 0, 0, 146, 92);
                var thumb = Data.QiqiFollowing ? CompanionThumb(Data.ActiveQiqiId) : null;
                if (thumb) ui.Art(partnerIcon, thumb, 31, 10, 84, 78);
                else ui.Art(partnerIcon, skin.Token("medal_add"), 55, 30, 36, 36);
            }
            RefreshMount();
            RefreshPartner();

            winsLabel = ui.Text(drawerLayer, "", 1242, 993, 205, 52, 21,
                T.InkPrimary, TextAlignmentOptions.Left);
            ProfileHit(drawerLayer, "Record", 1165, 990, 292, 62, () => SwitchTab(3));
            titlesCount = ui.Text(drawerLayer, "", 1540, 993, 205, 52, 21,
                T.InkPrimary, TextAlignmentOptions.Left);
            RefreshCounters();
            ProfileHit(drawerLayer, "Titles", 1457, 990, 292, 62, OpenTitles);
        }

        string TitleProgress => $"{Save.Adventure.Titles.Count} / {AdventureRecord.TitleList.Length}";

        void RefreshCounters()
        {
            displayedMinute = Save.Adventure.Minutes;
            displayedWins = Save.Adventure.BattleWins;
            if (winsLabel) winsLabel.text = (tab == 0 ? "胜利：" : "") + $"{displayedWins:N0} 场";
            if (timeLabel) timeLabel.text = tab == 0 ? Save.Adventure.PlayTime : Save.Adventure.Duration;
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
            ProfileHit(parent, "Quest", 1166, 195, 586, 108, () => { Close(); hud.OpenQuest(); });
            ui.Text(parent, task, 1210, 209, 496, 49, 29, T.AccentPrimary, TextAlignmentOptions.Center, true);
            ui.Text(parent, $"{phase}    {progress.Completed} / {progress.Total}", 1210, 260, 496, 36, 22, T.InkSecondary);
            ui.Text(parent, $"初始伙伴  {ClassicStarterIds.GetDisplayName(Save.StarterUnitId)}",
                1186, 307, 252, 36, 20, T.InkSecondary);
            ui.Text(parent, $"所在地图  {maps?.CurrentMap?.Name ?? Save.CurrentMapId}",
                1440, 307, 288, 36, 20, T.InkSecondary);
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
            winsLabel = Add(4, 1, "战斗胜利", "");
            timeLabel = Add(5, 0, "游戏时长", "");
            titlesCount = Add(5, 1, "冒险称号", TitleProgress, true);
            ProfileHit(parent, "ChooseTitle", 1467, 943, 260, 65, OpenTitles);
            RefreshCounters();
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
