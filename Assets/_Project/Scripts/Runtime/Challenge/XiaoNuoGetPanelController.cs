using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash 2012-2013 小诺获得 (interactext/xiaonuoget: 伙伴！给我力量吧！).
    /// Gather the 4 partners (哆哆咔/武月天/米淇淋/泰格), watch their 4 official Flash comics
    /// to learn their powers, and claim Lv.10 小诺.
    /// </summary>
    public sealed class XiaoNuoGetPanelController : FiveKingPanel
    {
        protected override string PanelId => "xiaonuoget";
        protected override string AssetFolder => "ui/challenges/xiaonuoget";

        readonly Image[] powerBtns = new Image[XiaoNuoPartnerCount];
        readonly Image[] powerDones = new Image[XiaoNuoPartnerCount];
        Image btnClaimImg;

        Action<string> onNavigateToMap;

        // Official HintPanel0..3 overlay (when player doesn't own the partner pet yet)
        readonly RectTransform[] hintOverlays = new RectTransform[XiaoNuoPartnerCount];
        int activeHintIndex = -1;

        // Official Comic0..3 reader overlay (pure black letterbox + official pages & buttons)
        RectTransform comicOverlay;
        readonly List<GameObject> comicPageNodes = new();
        int activeComicIndex = -1;
        int activeComicPage;

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup, Action<string> navigateToMap = null)
        {
            onNavigateToMap = navigateToMap;
            base.Bind(assets, font, owner, session, null, popup);
        }

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            Art(core, "main_btn_close", Close);
            btnClaimImg = Art(core, "main_btn_claim", OnClickClaimXiaoNuo);
            for (int i = 0; i < XiaoNuoPartnerCount; i++)
            {
                int idx = i;
                powerBtns[i] = Art(core, $"main_btn_p{i}", () => OnClickPartner(idx));
                powerDones[i] = Art(core, $"main_done_p{i}");
                powerDones[i].raycastTarget = false;
            }
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoNuo(Save);
            bool canClaim = CanClaimXiaoNuo(Save);
            for (int i = 0; i < XiaoNuoPartnerCount; i++)
            {
                bool learned = claimed || HasLearnedXiaoNuoPower(Save, i);
                if (powerDones[i] != null) powerDones[i].gameObject.SetActive(learned);
                if (powerBtns[i] != null) powerBtns[i].gameObject.SetActive(!learned);
            }
            if (btnClaimImg != null)
                btnClaimImg.color = canClaim ? Color.white : new Color(0.58f, 0.58f, 0.58f, 1f);
        }

        protected override void OnOpened()
        {
            HideSubOverlays();
            Refresh();
        }

        public override void Close()
        {
            HideSubOverlays();
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (activeComicIndex >= 0) { CloseComic(complete: false); return true; }
            if (activeHintIndex >= 0) { HideHint(); return true; }
            Close();
            return true;
        }

        void HideSubOverlays()
        {
            HideHint();
            CloseComic(complete: false);
        }

        void OnClickPartner(int partnerIndex)
        {
            if (Save == null) return;
            if (HasXiaoNuoPartnerPet(Save, partnerIndex) || HasLearnedXiaoNuoPower(Save, partnerIndex))
            {
                OpenComic(partnerIndex);
                return;
            }
            OpenHint(partnerIndex);
        }

        void OpenHint(int idx)
        {
            HideHint();
            if (idx is < 0 or >= XiaoNuoPartnerCount) return;
            if (hintOverlays[idx] == null)
            {
                var ov = Overlay($"HintOverlay_{idx}", new Color(0f, 0f, 0f, 0.62f));
                Art(ov, $"hint{idx}_bg");
                Art(ov, $"hint{idx}_btn_close", HideHint);
                int captured = idx;
                Art(ov, $"hint{idx}_btn_go", () => OnClickHintGo(captured));
                hintOverlays[idx] = ov;
            }
            activeHintIndex = idx;
            hintOverlays[idx].SetAsLastSibling();
            hintOverlays[idx].gameObject.SetActive(true);
        }

        void HideHint()
        {
            if (activeHintIndex >= 0 && activeHintIndex < hintOverlays.Length && hintOverlays[activeHintIndex] != null)
                hintOverlays[activeHintIndex].gameObject.SetActive(false);
            activeHintIndex = -1;
        }

        void OnClickHintGo(int partnerIndex)
        {
            HideHint();
            string guide = partnerIndex switch
            {
                0 => "【哆哆咔】原版专属活动（duoduokafight）待复刻完成后接入！",
                1 => "【武月天】地下殿原版专属小游戏（wuyuetian）待复刻完成后接入！",
                2 => "【米淇淋】风铃路口原版专属小游戏「米淇淋的美食考验」（miqilin）待复刻完成后接入！",
                3 => "【泰格】初级试炼场原版专属任务「初级精灵训练师」（task148）待复刻完成后接入！",
                _ => "该伙伴原版专属获取活动待复刻完成后接入！"
            };
            Message(guide);
        }

        void OpenComic(int partnerIndex)
        {
            if (layout["comics"]?[partnerIndex.ToString()] is not JArray pages || pages.Count == 0)
            {
                FinishComic(partnerIndex);
                return;
            }
            if (comicOverlay == null)
                comicOverlay = Overlay("XiaoNuoComicOverlay", Color.black);
            activeComicIndex = partnerIndex;
            activeComicPage = 0;
            comicOverlay.SetAsLastSibling();
            comicOverlay.gameObject.SetActive(true);
            RenderComicPage();
        }

        void ClearComicPageNodes()
        {
            for (int i = 0; i < comicPageNodes.Count; i++)
                if (comicPageNodes[i] != null) Destroy(comicPageNodes[i]);
            comicPageNodes.Clear();
        }

        void RenderComicPage()
        {
            ClearComicPageNodes();
            if (activeComicIndex < 0) return;
            var pages = layout["comics"]?[activeComicIndex.ToString()] as JArray;
            if (pages == null || activeComicPage < 0 || activeComicPage >= pages.Count)
            {
                CloseComic(complete: true);
                return;
            }
            var page = pages[activeComicPage] as JObject;
            string bgKey = (string)page["bg"];
            if (!string.IsNullOrEmpty(bgKey))
            {
                var bg = Art(comicOverlay, bgKey);
                bg.raycastTarget = false;
                comicPageNodes.Add(bg.gameObject);
            }
            string prevKey = (string)page["prev"];
            if (!string.IsNullOrEmpty(prevKey) && activeComicPage > 0)
            {
                var b = Art(comicOverlay, prevKey, () => { activeComicPage--; RenderComicPage(); });
                comicPageNodes.Add(b.gameObject);
            }
            string nextKey = (string)page["next"];
            if (!string.IsNullOrEmpty(nextKey) && activeComicPage + 1 < pages.Count)
            {
                var b = Art(comicOverlay, nextKey, () => { activeComicPage++; RenderComicPage(); });
                comicPageNodes.Add(b.gameObject);
            }
            string closeKey = (string)page["close"];
            if (!string.IsNullOrEmpty(closeKey))
            {
                bool isLast = activeComicPage + 1 >= pages.Count;
                var b = Art(comicOverlay, closeKey, () => CloseComic(complete: isLast));
                comicPageNodes.Add(b.gameObject);
            }
        }

        void CloseComic(bool complete)
        {
            int idx = activeComicIndex;
            activeComicIndex = -1;
            ClearComicPageNodes();
            if (comicOverlay != null) comicOverlay.gameObject.SetActive(false);
            if (complete && idx >= 0) FinishComic(idx);
        }

        void FinishComic(int partnerIndex)
        {
            if (Save == null) return;
            bool newlyLearned = RecordXiaoNuoPowerLearned(Save, partnerIndex);
            if (newlyLearned)
            {
                flow.SaveActive();
                Refresh();
                int count = GetXiaoNuoLearnedCount(Save);
                Message(count >= XiaoNuoPartnerCount
                    ? $"已领悟【{XiaoNuoPowerNames[partnerIndex]}】！全部 4 种伙伴力量集齐，快点击【领取小诺】吧！"
                    : $"成功领悟【{XiaoNuoPowerNames[partnerIndex]}】！（当前进度 {count}/{XiaoNuoPartnerCount}）");
            }
            else
            {
                Refresh();
            }
        }

        void OnClickClaimXiaoNuo()
        {
            if (Save == null) return;
            if (HasClaimedXiaoNuo(Save))
            {
                Message("你已经领取过 Lv.10 小诺啦！点击高台上的诺亚雕像即可开启【诺亚传奇试炼】！");
                return;
            }
            if (!TryClaimXiaoNuo(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation, out var pet, out var err))
            {
                Message(err ?? "领悟完全部 4 种伙伴力量后，即可领取小诺哦！");
                return;
            }
            flow.SaveActive();
            Refresh();
            string storage = pet != null && pet.StorageZone == PetStorageZone.Warehouse
                ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
            if (classicPopup != null && pet != null)
                classicPopup.ShowGetPet(XiaoNuoUnitId, XiaoNuoGrantLevel, storage, Refresh);
            else
                Message("恭喜领悟全部 4 种伙伴力量，获得 Lv.10 小诺！");
        }
    }
}
