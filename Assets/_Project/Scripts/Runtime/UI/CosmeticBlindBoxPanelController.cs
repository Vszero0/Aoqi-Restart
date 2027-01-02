using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Official 1:1 「潮流盲盒」(Daily Finite Cosmetic Blind Box) panel controller:
    /// - Left stage: spotless UserCard skin_1 starry sky-blue stage with live HD 2x MSAA vector paperdoll try-on
    ///   (previewing any selected Suit, Single Item, Qiqi form, or Classic Mount!) + 「保留至明日」 free lock toggle + midnight countdown.
    /// - Center notebook: 12 interactive mystery boxes (`box_closed` / `box_selected` / `box_opened`) + official `拆开` & `首次免费` + `全部开启`.
    /// - Right gallery: all 12 items in today's pool (`bonus_slot_bg` + `已获得` stamp + rarity bar), clickable to try on & lock.
    /// - Launches `CosmeticBlindBoxRevealOverlay` for the 4-Act Honor-of-Kings-grade Starlight Reveal & 3D Holographic Foil Card!
    /// </summary>
    public sealed class CosmeticBlindBoxPanelController : MonoBehaviour
    {
        const string AssetPrefix = "ui/cosmetic_blindbox/";

        sealed class CenterBoxWidget
        {
            public int BoxIndex;
            public RectTransform Rt;
            public Image FrameImg;
            public Image RevealedIcon;
            public Image GotBadge;
            public TMP_Text IndexLabel;
            public Button Btn;
        }

        sealed class GallerySlotWidget
        {
            public int SlotIndex;
            public string EntryKey;
            public RectTransform Rt;
            public Image BgImg;
            public Image RarityBar;
            public Image PreviewImg;
            public Image GotStamp;
            public Image LockBadge;
            public Image SelectedRing;
            public TMP_Text NameText;
            public Button Btn;
        }

        RectTransform root, frameLayer, coreLayer, optionalLayer;
        RectTransform leftAvatarAnchor;
        Image leftQiqiMountImg, freeBadgeImg, openBtnImg, drawAllBtnImg;
        readonly Image[] leftAvatarLayers = new Image[63];
        readonly List<CenterBoxWidget> centerBoxes = new();
        readonly List<GallerySlotWidget> gallerySlots = new();

        TMP_Text diamondReadoutText, poolProgressText, countdownText;
        TMP_Text previewTitleText, previewSubText, previewRarityText, lockBtnText, openCostText, drawAllCostText, toastText;
        Button openBtn, drawAllBtn, lockBtn, restoreOutfitBtn;

        CosmeticBlindBoxRevealOverlay revealOverlay;
        PetAssetCache cache;
        PaperdollAssetStore store;
        WorldPlayerController player;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        JObject layout;

        Sprite spPanelBg, spBtnClose, spBtnOpen, spBadgeFree;
        Sprite spBoxClosed, spBoxSelected, spBoxOpened;
        Sprite spBonusBg, spBonusGot, spDiamondIcon;

        Action onOpenDiamondTask;
        Action onChanged;
        int selectedBoxIndex = -1;
        string previewEntryKey = "";
        float toastTimer, countdownTick;

        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        PlayerSaveProfile Save => flow?.ActiveSave;
        PaperdollCatalog Catalog => store?.Catalog;

        internal void Bind(RectTransform stageRoot, PetAssetCache assets, PaperdollAssetStore paperdollStore,
            WorldPlayerController playerCtrl, TMP_FontAsset font, GameFlowManager gameFlow,
            Action openDiamondTaskCallback, Action changedCallback)
        {
            cache = assets;
            store = paperdollStore;
            player = playerCtrl;
            cnFont = font;
            flow = gameFlow;
            onOpenDiamondTask = openDiamondTaskCallback;
            onChanged = changedCallback;
            EnsureBound(stageRoot);
        }

        void Awake()
        {
            if (root != null) root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                if (toastTimer <= 0f && toastText != null)
                    toastText.transform.parent.gameObject.SetActive(false);
            }
            countdownTick += Time.unscaledDeltaTime;
            if (countdownTick >= 0.5f)
            {
                countdownTick = 0f;
                UpdateCountdown();
            }
            // Gentle serene float on try-on avatar
            if (leftAvatarAnchor != null)
                leftAvatarAnchor.anchoredPosition = new Vector2(388f, -(748f + Mathf.Sin(Time.unscaledTime * 2.1f) * 4f));
        }

        void EnsureBound(RectTransform stageRoot)
        {
            if (root != null || stageRoot == null || cache == null) return;
            LoadAssets();

            root = Node(stageRoot, "CosmeticBlindBoxPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);

            // 3-layer subtraction hierarchy
            frameLayer = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            optionalLayer = Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);

            var bg = PlaceArt(frameLayer, "PanelBg", spPanelBg, 0, 0, 1920, 1120);
            bg.raycastTarget = true;

            // Top-left unified title header
            MakeLabel(coreLayer, "潮流盲盒 · 每日星池", 68, 34, 450, 56, 36, new Color(1f, 0.96f, 0.72f), TextAlignmentOptions.MidlineLeft, true);
            MakeLabel(coreLayer, "无重复有限池 · 每日免费首抽 · 00:00 刷新", 68, 86, 620, 34, 20, new Color(0.78f, 0.92f, 1f), TextAlignmentOptions.MidlineLeft, false);

            // Top center Diamond readout + quick "+ 赚钻石" button (links directly to Diamond Task!)
            var curPill = MakeBox(coreLayer, "DiamondBar", 760, 42, 410, 58, new Color(0.06f, 0.17f, 0.36f, 0.86f));
            if (spDiamondIcon != null) PlaceArt(curPill, "Dia", spDiamondIcon, 14, 8, 42, 42, true);
            diamondReadoutText = MakeLabel(curPill, "0", 64, 0, 180, 58, 28, new Color(1f, 0.94f, 0.56f), TextAlignmentOptions.MidlineLeft, true);
            var addDia = MakeBox(curPill, "BtnEarnDiamonds", 252, 9, 146, 40, new Color(0.16f, 0.58f, 0.96f, 1f));
            MakeLabel(addDia, "+ 钻石任务", 0, 0, 146, 40, 20, Color.white, TextAlignmentOptions.Center, true);
            MakeJuicyBtn(addDia.GetComponent<Image>(), () => { Close(); onOpenDiamondTask?.Invoke(); });

            // Top countdown + remaining progress pill
            var cdPill = MakeBox(coreLayer, "CountdownBar", 1196, 42, 540, 58, new Color(0.06f, 0.17f, 0.36f, 0.82f));
            poolProgressText = MakeLabel(cdPill, "今日剩余 12 / 12", 18, 0, 224, 58, 23, new Color(0.76f, 0.96f, 1f), TextAlignmentOptions.MidlineLeft, true);
            countdownText = MakeLabel(cdPill, "刷新倒计时 00:00:00", 246, 0, 276, 58, 22, new Color(1f, 0.92f, 0.56f), TextAlignmentOptions.MidlineRight, true);

            // Close button (nudged slightly inward from corner so zero clipping!)
            var clImg = PlaceArt(coreLayer, "BtnClose", spBtnClose, 1796, 36, 94, 94, true);
            MakeJuicyBtn(clImg, Close);

            // --- LEFT STAGE: Live HD Paperdoll Try-On ---
            BuildLeftTryOnStage();

            // --- CENTER NOTEBOOK: 4x3 = 12 Interactive Mystery Boxes + Draw Controls ---
            BuildCenterMysteryBoxes();

            // --- RIGHT GALLERY: 3x4 = 12 Full Pool Preview Slots ---
            BuildRightGallery();

            // Feedback toast
            var toastBg = MakeBox(coreLayer, "ToastBanner", 560, 1024, 800, 54, new Color(0.04f, 0.13f, 0.28f, 0.94f));
            toastText = MakeLabel(toastBg, "", 16, 0, 768, 54, 23, new Color(1f, 0.94f, 0.52f), TextAlignmentOptions.Center, true);
            toastBg.gameObject.SetActive(false);

            // 4-Act Honor-of-Kings-grade Starlight Blind Box Reveal Overlay!
            revealOverlay = gameObject.AddComponent<CosmeticBlindBoxRevealOverlay>();
            revealOverlay.Bind(root, store, cnFont, spBoxClosed, () => Save, HandleEquipFromReveal, () =>
            {
                Refresh();
                onChanged?.Invoke();
            });
        }

        void BuildLeftTryOnStage()
        {
            var vp = Node(coreLayer, "AvatarTryOnViewport", 44, 144, 686, 690);
            vp.gameObject.AddComponent<RectMask2D>();
            leftAvatarAnchor = Node(vp, "AvatarAnchor", 388, 748, 0, 0);
            for (int pos = 62; pos >= 0; pos--)
            {
                var lrt = Node(leftAvatarAnchor, $"L_{pos:D2}", 0, 0, 0, 0);
                lrt.pivot = new Vector2(0f, 1f);
                var img = lrt.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.enabled = false;
                leftAvatarLayers[pos] = img;
            }
            var qmRt = Node(vp, "QiqiMountPreview", 148, 130, 390, 420);
            leftQiqiMountImg = qmRt.gameObject.AddComponent<Image>();
            leftQiqiMountImg.preserveAspect = true;
            leftQiqiMountImg.raycastTarget = false;
            leftQiqiMountImg.enabled = false;

            // Preview info card below avatar
            var card = MakeBox(coreLayer, "PreviewInfoCard", 64, 838, 646, 178, new Color(0.05f, 0.14f, 0.30f, 0.86f));
            previewRarityText = MakeLabel(card, "★ 今日大奖套装 ★", 20, 10, 360, 36, 22, new Color(1f, 0.88f, 0.34f), TextAlignmentOptions.MidlineLeft, true);
            previewTitleText = MakeLabel(card, "点击右侧奖品可试穿与锁定", 20, 46, 400, 44, 30, Color.white, TextAlignmentOptions.MidlineLeft, true);
            previewSubText = MakeLabel(card, "左键点击中央神秘盲盒，直接挑选开启！", 20, 92, 410, 34, 20, new Color(0.76f, 0.90f, 1f), TextAlignmentOptions.MidlineLeft, false);

            // Lock 1 item for tomorrow (free!)
            var lockBg = MakeBox(card, "BtnLockTomorrow", 434, 18, 194, 62, new Color(0.24f, 0.44f, 0.84f, 1f));
            lockBtnText = MakeLabel(lockBg, "🔒 保留至明日", 0, 0, 194, 62, 22, Color.white, TextAlignmentOptions.Center, true);
            lockBtn = MakeJuicyBtn(lockBg.GetComponent<Image>(), OnToggleLockClicked);

            // Restore current outfit preview button (03_Modern_Optional)
            var rstBg = MakeBox(optionalLayer, "BtnRestoreOutfit", 498, 932, 194, 54, new Color(0.14f, 0.28f, 0.48f, 0.92f));
            MakeLabel(rstBg, "还原当前穿搭", 0, 0, 194, 54, 20, new Color(0.86f, 0.94f, 1f), TextAlignmentOptions.Center, true);
            restoreOutfitBtn = MakeJuicyBtn(rstBg.GetComponent<Image>(), () =>
            {
                previewEntryKey = "";
                RefreshLeftPreview(null);
            });
        }

        void BuildCenterMysteryBoxes()
        {
            MakeLabel(coreLayer, "点击任意星辉盲盒挑选开启，或点下方直接拆开", 772, 214, 650, 38, 22,
                new Color(0.22f, 0.34f, 0.62f), TextAlignmentOptions.Center, true);

            centerBoxes.Clear();
            var boxArr = layout?["boxSlots"] as JArray;
            for (int i = 0; i < CosmeticBlindBoxService.PoolCapacity; i++)
            {
                int boxIdx = i;
                float bx = 778f + (i % 4) * 162f;
                float by = 260f + (i / 4) * 168f;
                float bw = 152f, bh = 156f;
                if (boxArr != null && i < boxArr.Count)
                {
                    bx = (float)boxArr[i][0]; by = (float)boxArr[i][1];
                    bw = (float)boxArr[i][2]; bh = (float)boxArr[i][3];
                }

                var rt = Node(coreLayer, $"MysteryBox_{i:D2}", bx, by, bw, bh);
                var frame = rt.gameObject.AddComponent<Image>();
                frame.sprite = spBoxClosed;
                frame.preserveAspect = true;

                var revIconRt = Node(rt, "RevealedIcon", 22, 22, bw - 44, bh - 50);
                var revImg = revIconRt.gameObject.AddComponent<Image>();
                revImg.preserveAspect = true;
                revImg.raycastTarget = false;
                revImg.enabled = false;

                var gotRt = Node(rt, "GotBadge", bw - 62, 6, 56, 48);
                var gotImg = gotRt.gameObject.AddComponent<Image>();
                gotImg.sprite = spBonusGot;
                gotImg.preserveAspect = true;
                gotImg.raycastTarget = false;
                gotImg.enabled = false;

                var idxLbl = MakeLabel(rt, $"#{i + 1}", 8, bh - 34, bw - 16, 28, 17,
                    new Color(0.24f, 0.32f, 0.56f), TextAlignmentOptions.Center, true);

                var btn = MakeJuicyBtn(frame, () => OnCenterBoxClicked(boxIdx));
                centerBoxes.Add(new CenterBoxWidget
                {
                    BoxIndex = boxIdx,
                    Rt = rt,
                    FrameImg = frame,
                    RevealedIcon = revImg,
                    GotBadge = gotImg,
                    IndexLabel = idxLbl,
                    Btn = btn
                });
            }

            // Bottom center action bar: Official `btn_open` (拆开 1 次) + `badge_free` + `全部开启`
            openBtnImg = PlaceArt(coreLayer, "BtnOpenOne", spBtnOpen, 788, 868, 304, 110, true);
            openBtn = MakeJuicyBtn(openBtnImg, OnOpenOneClicked);
            openCostText = MakeLabel(coreLayer, "今日首次免费！", 788, 976, 304, 38, 22,
                new Color(0.16f, 0.28f, 0.54f), TextAlignmentOptions.Center, true);

            freeBadgeImg = PlaceArt(coreLayer, "BadgeFree", spBadgeFree, 1024, 822, 128, 118, true);
            freeBadgeImg.raycastTarget = false;

            var allRt = MakeBox(coreLayer, "BtnDrawAll", 1138, 882, 276, 86, new Color(0.95f, 0.58f, 0.12f, 1f));
            drawAllBtnImg = allRt.GetComponent<Image>();
            MakeLabel(allRt, "✦ 全部开启", 0, 0, 276, 86, 30, Color.white, TextAlignmentOptions.Center, true);
            drawAllBtn = MakeJuicyBtn(drawAllBtnImg, OnOpenAllClicked);
            drawAllCostText = MakeLabel(coreLayer, "💎 440 清空今日奖池", 1120, 976, 312, 38, 21,
                new Color(0.45f, 0.24f, 0.04f), TextAlignmentOptions.Center, true);
        }

        void BuildRightGallery()
        {
            MakeLabel(coreLayer, "今日星池 · 12件全览", 1482, 212, 390, 42, 25,
                new Color(0.24f, 0.42f, 0.72f), TextAlignmentOptions.Center, true);

            gallerySlots.Clear();
            var sArr = layout?["bonusSlots"] as JArray;
            for (int i = 0; i < CosmeticBlindBoxService.PoolCapacity; i++)
            {
                int slotIdx = i;
                float sx = 1486f + (i % 3) * 132f;
                float sy = 260f + (i / 3) * 132f;
                float sw = 124f, sh = 124f;
                if (sArr != null && i < sArr.Count)
                {
                    sx = (float)sArr[i][0]; sy = (float)sArr[i][1];
                    sw = (float)sArr[i][2]; sh = (float)sArr[i][3];
                }

                var rt = Node(coreLayer, $"GallerySlot_{i:D2}", sx, sy, sw, sh);
                var bgImg = rt.gameObject.AddComponent<Image>();
                bgImg.sprite = spBonusBg;
                bgImg.preserveAspect = true;

                // Selected highlight border
                var selRt = Node(rt, "SelectedRing", -4, -4, sw + 8, sh + 8);
                var selImg = selRt.gameObject.AddComponent<Image>();
                selImg.color = new Color(1f, 0.84f, 0.22f, 0.42f);
                selImg.raycastTarget = false;
                selImg.enabled = false;
                selRt.SetAsFirstSibling();

                // Top rarity color strip
                var rBarRt = Node(rt, "RarityBar", 10, 6, sw - 20, 7);
                var rBar = rBarRt.gameObject.AddComponent<Image>();
                rBar.raycastTarget = false;

                // Crisp cosmetic thumbnail
                var prevRt = Node(rt, "PreviewIcon", 14, 14, sw - 28, sh - 46);
                var prevImg = prevRt.gameObject.AddComponent<Image>();
                prevImg.preserveAspect = true;
                prevImg.raycastTarget = false;

                // Bottom caption inside official footer strip
                var nmTxt = MakeLabel(rt, "", 6, sh - 30, sw - 12, 26, 15, Color.white, TextAlignmentOptions.Center, true);

                // Official "已获得" stamp
                var gotRt = Node(rt, "GotStamp", sw - 54, 6, 50, 42);
                var gotImg = gotRt.gameObject.AddComponent<Image>();
                gotImg.sprite = spBonusGot;
                gotImg.preserveAspect = true;
                gotImg.raycastTarget = false;
                gotImg.enabled = false;

                // Lock badge ("留" tag for tomorrow-locked item)
                var lkRt = MakeBox(rt, "LockBadge", 4, 6, 40, 28, new Color(0.95f, 0.62f, 0.12f, 0.96f));
                MakeLabel(lkRt, "保留", 0, 0, 40, 28, 14, Color.white, TextAlignmentOptions.Center, true);
                var lkImg = lkRt.GetComponent<Image>();
                lkRt.gameObject.SetActive(false);

                var btn = MakeJuicyBtn(bgImg, () => OnGallerySlotClicked(slotIdx));
                gallerySlots.Add(new GallerySlotWidget
                {
                    SlotIndex = slotIdx,
                    Rt = rt,
                    BgImg = bgImg,
                    RarityBar = rBar,
                    PreviewImg = prevImg,
                    GotStamp = gotImg,
                    LockBadge = lkImg,
                    SelectedRing = selImg,
                    NameText = nmTxt,
                    Btn = btn
                });
            }

            MakeLabel(coreLayer, "点击右侧任意奖品可实时试穿，并免费锁定 1 件保留到明天！", 1468, 804, 418, 66, 19,
                new Color(0.22f, 0.34f, 0.58f), TextAlignmentOptions.Center, false);
        }

        public void Open()
        {
            if (root == null || Save == null || Catalog == null) return;
            CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            flow.SaveActive();
            selectedBoxIndex = -1;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            Refresh();
            // Auto-preview today's Legendary Grand Prize Suit on first open!
            var grand = Save.CosmeticBlindBox.PoolEntries.FirstOrDefault(e => !e.Opened)
                        ?? Save.CosmeticBlindBox.PoolEntries.FirstOrDefault();
            if (grand != null)
            {
                previewEntryKey = grand.EntryKey;
                RefreshLeftPreview(grand);
                HighlightSelectedGallerySlot();
            }
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (revealOverlay != null && revealOverlay.IsActive) revealOverlay.Close();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (revealOverlay != null && revealOverlay.IsActive) return revealOverlay.TryHandleEscape();
            Close();
            return true;
        }

        public void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        public void Refresh()
        {
            if (root == null || Save == null || Catalog == null) return;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            int total = data.PoolEntries.Count;
            int remaining = CosmeticBlindBoxService.RemainingUnopenedCount(data);

            diamondReadoutText.text = $"{Save.GetCurrency(CurrencyIds.Diamond):N0}";
            poolProgressText.text = total == 0 ? "本版本外观已全收集！" : $"今日剩余 {remaining} / {total}";
            UpdateCountdown();

            bool canDraw = remaining > 0;
            bool freeReady = !data.FreeDrawUsed && canDraw;
            int singleCost = CosmeticBlindBoxService.NextSingleDrawCost(data);
            int allCost = CosmeticBlindBoxService.DrawAllCost(data);

            freeBadgeImg.gameObject.SetActive(freeReady);
            openBtn.interactable = canDraw;
            openBtnImg.color = canDraw ? Color.white : new Color(0.65f, 0.70f, 0.78f, 0.75f);
            openCostText.text = !canDraw
                ? "今日奖池已全部抽完"
                : freeReady ? "✨ 今日首次免费开启！" : $"单次开启：💎 {singleCost}";

            drawAllBtn.interactable = canDraw;
            drawAllBtnImg.color = canDraw ? new Color(0.95f, 0.58f, 0.12f, 1f) : new Color(0.55f, 0.58f, 0.65f, 0.72f);
            drawAllCostText.text = !canDraw
                ? "明日 00:00 刷新全新星池"
                : allCost == 0 ? "✨ 免费开启最后 1 盒" : $"💎 {allCost} 一键清空剩余 {remaining} 盒";

            // Sync 12 center mystery boxes
            var byBoxIdx = data.PoolEntries.ToDictionary(e => e.BoxIndex);
            for (int i = 0; i < centerBoxes.Count; i++)
            {
                var w = centerBoxes[i];
                bool exists = byBoxIdx.TryGetValue(w.BoxIndex, out var entry);
                w.Rt.gameObject.SetActive(exists);
                if (!exists) continue;

                if (entry.Opened)
                {
                    w.FrameImg.sprite = spBoxOpened;
                    w.RevealedIcon.sprite = ResolveThumbnail(entry);
                    w.RevealedIcon.enabled = w.RevealedIcon.sprite != null;
                    w.GotBadge.enabled = spBonusGot != null;
                    w.IndexLabel.text = ShortName(entry.DisplayName, 5);
                }
                else
                {
                    bool sel = selectedBoxIndex == w.BoxIndex;
                    w.FrameImg.sprite = sel && spBoxSelected != null ? spBoxSelected : spBoxClosed;
                    w.RevealedIcon.enabled = false;
                    w.GotBadge.enabled = false;
                    w.IndexLabel.text = sel ? $"已选 #{w.BoxIndex + 1}" : $"盲盒 #{w.BoxIndex + 1}";
                }
            }

            // Sync 12 right gallery slots
            for (int i = 0; i < gallerySlots.Count; i++)
            {
                var g = gallerySlots[i];
                bool exists = i < data.PoolEntries.Count;
                g.Rt.gameObject.SetActive(exists);
                if (!exists) continue;

                var entry = data.PoolEntries[i];
                g.EntryKey = entry.EntryKey;
                g.NameText.text = ShortName(entry.DisplayName, 6);
                g.RarityBar.color = RarityAccentColor(entry.Rarity);
                g.PreviewImg.sprite = ResolveThumbnail(entry);
                g.PreviewImg.color = entry.Opened ? new Color(0.75f, 0.80f, 0.88f, 0.78f) : Color.white;
                g.GotStamp.enabled = entry.Opened && spBonusGot != null;
                bool isLocked = !entry.Opened && string.Equals(data.LockedEntryKey, entry.EntryKey, StringComparison.Ordinal);
                g.LockBadge.transform.gameObject.SetActive(isLocked);
            }

            var currentEntry = data.PoolEntries.Find(e => string.Equals(e.EntryKey, previewEntryKey, StringComparison.Ordinal));
            RefreshLeftPreview(currentEntry);
            HighlightSelectedGallerySlot();
        }

        void UpdateCountdown()
        {
            if (countdownText == null) return;
            var rem = CosmeticBlindBoxService.TimeUntilMidnight();
            countdownText.text = $"00:00 刷新倒计时 {(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";
        }

        void OnCenterBoxClicked(int boxIdx)
        {
            if (Save == null || Catalog == null) return;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            var entry = data.PoolEntries.Find(e => e.BoxIndex == boxIdx);
            if (entry == null) return;
            if (entry.Opened)
            {
                previewEntryKey = entry.EntryKey;
                RefreshLeftPreview(entry);
                HighlightSelectedGallerySlot();
                return;
            }
            if (selectedBoxIndex == boxIdx)
            {
                // Clicking an already-selected box opens it directly!
                OpenBoxWithLuxuryReveal(boxIdx);
                return;
            }
            selectedBoxIndex = boxIdx;
            ShowToast($"已选中 盲盒 #{boxIdx + 1}！再次点击该盲盒或点下方【拆开】即可开启！");
            Refresh();
        }

        void OnGallerySlotClicked(int slotIdx)
        {
            if (Save == null || Catalog == null) return;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            if (slotIdx < 0 || slotIdx >= data.PoolEntries.Count) return;
            var entry = data.PoolEntries[slotIdx];
            previewEntryKey = entry.EntryKey;
            RefreshLeftPreview(entry);
            HighlightSelectedGallerySlot();
        }

        void OnOpenOneClicked()
        {
            if (Save == null || Catalog == null) return;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            int targetBox = selectedBoxIndex;
            if (targetBox < 0 || !data.PoolEntries.Exists(e => e.BoxIndex == targetBox && !e.Opened))
            {
                var first = data.PoolEntries.FirstOrDefault(e => !e.Opened);
                if (first == null) { ShowToast("今日奖池已全部抽完，明天 00:00 再来吧！"); return; }
                targetBox = first.BoxIndex;
            }
            OpenBoxWithLuxuryReveal(targetBox);
        }

        void OpenBoxWithLuxuryReveal(int boxIdx)
        {
            if (!CosmeticBlindBoxService.TryOpenBox(Save, Catalog, boxIdx, out var outcome, out string err))
            {
                ShowToast(err);
                return;
            }
            selectedBoxIndex = -1;
            flow.SaveActive();
            var w = centerBoxes.Find(b => b.BoxIndex == boxIdx);
            Vector2 boxCenter = w != null
                ? new Vector2(w.Rt.anchoredPosition.x + w.Rt.sizeDelta.x * 0.5f, -w.Rt.anchoredPosition.y + w.Rt.sizeDelta.y * 0.5f)
                : new Vector2(1080f, 520f);
            revealOverlay.PlayReveal(new List<BlindBoxDrawOutcome> { outcome }, boxCenter);
        }

        void OnOpenAllClicked()
        {
            if (!CosmeticBlindBoxService.TryOpenAllRemaining(Save, Catalog, out var outcomes, out _, out string err))
            {
                ShowToast(err);
                return;
            }
            selectedBoxIndex = -1;
            flow.SaveActive();
            revealOverlay.PlayReveal(outcomes, new Vector2(1090f, 520f));
        }

        void OnToggleLockClicked()
        {
            if (string.IsNullOrEmpty(previewEntryKey))
            {
                ShowToast("请先点击右侧奖池里的某件未获得奖励，再设为保留至明日！");
                return;
            }
            if (!CosmeticBlindBoxService.TryToggleLock(Save, Catalog, previewEntryKey, out bool isLocked, out string err))
            {
                ShowToast(err);
                return;
            }
            flow.SaveActive();
            ShowToast(isLocked
                ? "已免费锁定！明天 00:00 刷新时将自动保留此奖励至明日奖池。"
                : "已取消明日保留锁定。");
            Refresh();
        }

        bool HandleEquipFromReveal(BlindBoxPoolEntry entry)
        {
            if (Save == null || Catalog == null) return false;
            bool ok = CosmeticBlindBoxService.TryEquipOutcome(Save, Catalog, entry, id => store.Skin(id));
            if (ok)
            {
                flow.SaveActive();
                player?.RefreshAppearanceFromSave();
                onChanged?.Invoke();
            }
            return ok;
        }

        void RefreshLeftPreview(BlindBoxPoolEntry entry)
        {
            for (int i = 0; i < 63; i++) leftAvatarLayers[i].enabled = false;
            leftQiqiMountImg.enabled = false;

            if (entry == null)
            {
                previewRarityText.text = "当前穿着形象";
                previewRarityText.color = new Color(0.76f, 0.92f, 1f);
                previewTitleText.text = Save?.PlayerName ?? "小奥奇";
                previewSubText.text = "点击右侧任意奖励即可在左侧高清试穿";
                lockBtn.interactable = false;
                lockBtnText.text = "🔒 保留至明日";
                if (Save != null && Catalog != null)
                    CosmeticBlindBoxRevealOverlay.RenderHdPaperdollToLayers(store, Catalog, Save.Paperdoll.EquippedClothIds, leftAvatarLayers, 560f, 580f);
                return;
            }

            bool isLocked = string.Equals(Save.CosmeticBlindBox?.LockedEntryKey, entry.EntryKey, StringComparison.Ordinal);
            previewRarityText.text = entry.Rarity switch
            {
                BlindBoxRarity.Legendary => "★ 珍品传世 · 今日大奖套装 ★",
                BlindBoxRarity.Epic => "◆ 典藏稀世 · 特别伙伴/坐骑 ◆",
                BlindBoxRarity.Rare => "◇ 臻彩稀有 · 翅膀/载具/法阵 ◇",
                _ => "· 潮流精选 · 时尚单品 ·"
            };
            previewRarityText.color = RarityAccentColor(entry.Rarity);
            previewTitleText.text = entry.DisplayName;
            previewSubText.text = entry.Opened
                ? $"{entry.Subtitle}  ·  ✓ 今日已获得"
                : isLocked ? $"{entry.Subtitle}  ·  🔒 已锁定保留至明日" : $"{entry.Subtitle}  ·  未获得（实时试穿预览中）";

            lockBtn.interactable = !entry.Opened;
            lockBtnText.text = entry.Opened ? "已获得" : (isLocked ? "🔓 取消保留" : "🔒 保留至明日");

            if (entry.Kind == BlindBoxRewardKind.QiqiForm)
            {
                var sp = store.Slice($"ui/collections/{entry.TargetId}.png");
                if (sp != null) { leftQiqiMountImg.sprite = sp; leftQiqiMountImg.enabled = true; return; }
            }
            else if (entry.Kind == BlindBoxRewardKind.Mount)
            {
                var skin = store.Skin(entry.TargetId);
                var p0 = skin?.Parts?.FirstOrDefault();
                var sp = p0 != null ? store.Slice($"ui/collections/ride4x/{p0.No}.png") : null;
                if (sp != null) { leftQiqiMountImg.sprite = sp; leftQiqiMountImg.enabled = true; return; }
            }

            var previewIds = CosmeticBlindBoxRevealOverlay.BuildPreviewOutfitIds(Save, Catalog, entry);
            CosmeticBlindBoxRevealOverlay.RenderHdPaperdollToLayers(store, Catalog, previewIds, leftAvatarLayers, 560f, 580f);
        }

        void HighlightSelectedGallerySlot()
        {
            foreach (var g in gallerySlots)
                g.SelectedRing.enabled = !string.IsNullOrEmpty(previewEntryKey) &&
                                         string.Equals(g.EntryKey, previewEntryKey, StringComparison.Ordinal);
        }

        Sprite ResolveThumbnail(BlindBoxPoolEntry entry)
        {
            if (store == null || Catalog == null || entry == null) return null;
            if (entry.Kind == BlindBoxRewardKind.QiqiForm)
                return store.Slice($"ui/collections/{entry.TargetId}.png");
            if (entry.Kind == BlindBoxRewardKind.Mount)
            {
                var skin = store.Skin(entry.TargetId);
                var p0 = skin?.Parts?.FirstOrDefault();
                return p0 != null ? store.Slice($"ui/collections/ride4x/{p0.No}.png") : null;
            }
            int itemId = entry.TargetId;
            if (entry.Kind == BlindBoxRewardKind.Suit)
            {
                var suit = Catalog.Suits.Find(s => s.SuitId == entry.TargetId);
                if (suit?.ItemIds != null && suit.ItemIds.Length > 0)
                {
                    // Prefer outfit (type 4) or hair (type 1) as the suit's iconic thumbnail!
                    itemId = suit.ItemIds.FirstOrDefault(id => Catalog.Items.Find(x => x.Id == id)?.AvatarType == 4);
                    if (itemId <= 0) itemId = suit.ItemIds[0];
                }
            }
            var sv = store.SkinView(itemId);
            if (sv?.Parts != null && sv.Parts.Length > 0)
            {
                // Pick the largest visual part of the item as its crisp vector thumbnail
                var best = sv.Parts.OrderByDescending(p => p.Rect != null && p.Rect.Length >= 4 ? p.Rect[2] * p.Rect[3] : 0).First();
                return store.SkinViewPart(sv, best, out _);
            }
            return null;
        }

        static Color RarityAccentColor(BlindBoxRarity r) => r switch
        {
            BlindBoxRarity.Legendary => new Color(1.00f, 0.84f, 0.24f),
            BlindBoxRarity.Epic => new Color(0.98f, 0.54f, 0.92f),
            BlindBoxRarity.Rare => new Color(0.68f, 0.48f, 1.00f),
            _ => new Color(0.36f, 0.80f, 1.00f)
        };

        static string ShortName(string s, int max) =>
            string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s.Substring(0, max) + "…");

        void ShowToast(string msg)
        {
            if (toastText == null || string.IsNullOrEmpty(msg)) return;
            toastText.text = msg;
            toastText.transform.parent.SetAsLastSibling();
            toastText.transform.parent.gameObject.SetActive(true);
            toastTimer = 3.2f;
        }

        void LoadAssets()
        {
            string lp = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "cosmetic_blindbox", "layout.json");
            if (File.Exists(lp)) layout = JObject.Parse(File.ReadAllText(lp));

            spPanelBg = cache.LoadExternalSprite(AssetPrefix + "panel_bg.png");
            spBtnClose = cache.LoadExternalSprite(AssetPrefix + "btn_close.png");
            spBtnOpen = cache.LoadExternalSprite(AssetPrefix + "btn_open.png");
            spBadgeFree = cache.LoadExternalSprite(AssetPrefix + "badge_free.png");
            spBoxClosed = cache.LoadExternalSprite(AssetPrefix + "box_closed.png");
            spBoxSelected = cache.LoadExternalSprite(AssetPrefix + "box_selected.png");
            spBoxOpened = cache.LoadExternalSprite(AssetPrefix + "box_opened.png");
            spBonusBg = cache.LoadExternalSprite(AssetPrefix + "bonus_slot_bg.png");
            spBonusGot = cache.LoadExternalSprite(AssetPrefix + "bonus_sign_1.png");
            spDiamondIcon = cache.LoadExternalSprite("ui/diamond_task/diamond_icon.png")
                            ?? cache.LoadExternalSprite("ui/currency/icon_diamond.png");
        }

        static Image PlaceArt(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, bool preserveAspect = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            img.color = sprite != null ? Color.white : new Color(0.14f, 0.28f, 0.50f, 0.9f);
            return img;
        }

        static RectTransform MakeBox(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Node(parent, name, x, y, w, h);
            rt.gameObject.AddComponent<Image>().color = color;
            return rt;
        }

        TMP_Text MakeLabel(Transform parent, string text, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions align, bool bold)
        {
            var rt = Node(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = cnFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeJuicyBtn(Image target, Action onClick)
        {
            var btn = target.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            OfficialUiHoverManager.AttachJuicyButton(btn, 1.07f, 0.96f, 2f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: target.preserveAspect);
            return btn;
        }
    }
}
