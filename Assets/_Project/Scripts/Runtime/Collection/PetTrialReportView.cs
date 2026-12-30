using System;
using Aoqi.Core;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.Collection
{
    internal sealed class PetTrialReportView : IDisposable
    {
        readonly RectTransform root;
        readonly CollectionAssetStore art = new(null, null);
        readonly ExternalAssetProvider assets;
        readonly Action replay, retry, change, back;
        const int Ink = 0x573116, Copper = 0xad430e, Blue = 0x1b517c;
        const int PerPage = 4;

        internal PetTrialReportView(Transform parent, ExternalAssetProvider assets,
            Action replay, Action retry, Action change, Action back)
        {
            this.assets = assets;
            this.replay = replay;
            this.retry = retry;
            this.change = change;
            this.back = back;
            PetTrialArt.Bind(art);
            root = Node(parent, "TrialReport", 0, 0, 1920, 1080);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            root.localScale = Vector3.one * .5f;
            root.gameObject.SetActive(false);
        }

        internal void Hide() => root.gameObject.SetActive(false);
        public void Dispose() => art.Dispose();

        internal void Show(PetTrialRequest request, PreparedBattleV1 battle)
        {
            var report = PetTrialService.Report(request, battle);
            var winner = battle.Result.Outcome.Winner;
            var result = winner == Winner.A ? "胜利" : winner == Winner.B ? "战败" : "平局";
            var scenario = PetTrialService.ScenarioName(request.Scenario);
            var unit = battle.Carrier.Catalog[request.UnitId];
            var profile = string.IsNullOrEmpty(request.InstanceId) ? "标准试用" : "我的培养";
            ClearChildren(root);
            root.gameObject.SetActive(true);
            art.PlaceBox(root, "Dimmer", 0, 0, 1920, 1080, new Color(0, 0, 0, .55f), true);
            var board = art.PlaceSlicedSpriteAt(root, "trial_panel", 300, 82, 1320, 916, true).transform;
            art.Label(board, $"试用战报   ·   {scenario}   ·   {result}", 80, 6, 1160, 74, 41,
                Color.white, TextAnchor.MiddleCenter, true, Hex(0x9c4906));
            var portrait = Node(board, "Portrait", 68, 117, 282, 238).gameObject.AddComponent<Image>();
            portrait.sprite = assets.Portrait(request.UnitId, Side.A);
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            Label(board, unit.Name, 50, 362, 318, 54, 36, Ink);
            Label(board, $"Lv.{report.Level}    战力 {report.Power}", 50, 416, 318, 46, 28, Copper);
            Label(board, profile, 50, 465, 318, 43, 25, Ink);
            if (report.BlockedByShield > 0)
                Label(board, $"自身护盾抵伤 {report.BlockedByShield}", 50, 505, 318, 37, 23, Blue);

            int index = 0;
            void Stat(string name, long value, int color = Ink)
            {
                int x = 382 + index % 4 * 218, y = 114 + index / 4 * 106;
                Label(board, name, x, y, 210, 36, 25, 0x82501d, false);
                Label(board, value.ToString(), x, y + 35, 210, 54, 36, color);
                index++;
            }
            Stat("造成伤害", report.Damage, Copper);
            Stat("承受伤害", report.Taken);
            Stat("有效治疗", report.Healing, 0x18784d);
            Stat("授予护盾抵伤", report.ShieldAbsorbed, Blue);
            Stat("普攻次数", report.Normal);
            Stat("超杀次数", report.Super, Copper);
            Stat("暴击次数", report.Critical);
            Stat("击败敌人", report.Kills);
            Stat("反击次数", report.Counters);
            Stat("施加控制", report.Control);
            Stat("格挡与减伤", report.Mitigated);
            Stat("存活回合", report.Rounds);

            var log = art.PlaceSlicedSpriteAt(board, "trial_slot", 383, 442, 865, 280).transform;
            Label(board, "行动记录", 55, 542, 305, 49, 30, Blue);
            int count = Math.Max(1, (report.Details.Count + PerPage - 1) / PerPage);
            int page = 0;
            var number = Label(board, "", 141, 606, 132, 58, 26, Ink);
            var rows = Node(log, "Entries", 23, 17, 819, 246);
            void Fill(int offset)
            {
                page = (page + count + offset) % count;
                number.text = $"{page + 1} / {count}";
                ClearChildren(rows);
                if (report.Details.Count == 0)
                    Label(rows, "本场未及出手", 0, 0, 819, 246, 28, Blue);
                for (int i = 0; i < PerPage; i++)
                {
                    int n = page * PerPage + i;
                    if (n >= report.Details.Count) break;
                    var text = Label(rows, report.Details[n], 9, 2 + 60 * i, 801, 60, 24, 0x173b58, false);
                    text.alignment = TextAnchor.MiddleLeft;
                }
            }
            if (count > 1)
            {
                Button(board, "TrialDetailsPrev", "上一页", 62, 606, 95, 58, 21, "trial_gold", () => Fill(-1));
                Button(board, "TrialDetailsNext", "下一页", 260, 606, 95, 58, 21, "trial_gold", () => Fill(1));
            }
            Fill(0);
            Button(board, "TrialReplay", "重播", 102, 758, 227, 78, 31, "trial_blue", replay);
            Button(board, "TrialAgain", "再试一次", 397, 758, 227, 78, 31, "trial_go", retry);
            Button(board, "TrialSwitch", "切换场景", 692, 758, 227, 78, 31, "trial_gold", change);
            Button(board, "TrialBack", "返回图鉴", 987, 758, 227, 78, 31, "trial_blue", back);
        }

        Text Label(Transform parent, string title, float x, float y, float w, float h, int size,
            int rgb, bool bold = true)
        {
            var text = art.Label(parent, title, x, y, w, h, size, Hex(rgb), TextAnchor.MiddleCenter, bold);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 17;
            text.resizeTextMaxSize = size;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.supportRichText = false;
            return text;
        }

        void Button(Transform parent, string name, string title, int x, int y, int w, int h,
            int size, string key, Action click)
        {
            var img = art.PlaceSpriteAt(parent, key, x, y, w, h, false);
            img.name = name;
            art.Label(img.transform, title, 0, -2, w, h, size, Color.white, TextAnchor.MiddleCenter,
                true, Hex(key == "trial_blue" ? 0x155992 : 0x9c410b));
            PetTrialSelector.Hover(art.BindClick(img, click));
        }
    }
}
