using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash Classic Tactics Formation Panel ("战术面板" FormationMainPanelV2).
    /// Features exact Flash AS3 layout, 16 slots/page (4x4), genuine official element icons,
    /// fiery/green bitmap art digits, large grey 1..5 empty tile indices, and 10 official formation bars
    /// (6 Classic Five-Kings active + 4 Modern Optional cleanly isolated under 03_Modern_Optional).
    /// </summary>
    public sealed class TacticsPanelController : MonoBehaviour
    {
        public const int CandidatesPerPage = 16;

        [System.Serializable]
        public sealed class GridCellRefs
        {
            public int Row;       // 0=top, 1=mid, 2=bot
            public int ScreenCol; // 0=left(back), 1=mid, 2=right(front)
            public Button Button;
            public Image TileBg;
            public Image OrderNumberImage;
            public GameObject PetOccupiedRoot;
            public Image PetFrameImage;
            public Image AvatarImage;
            public Image AttrRingImage;
            public Image ElementIconImage;
            public TMP_Text LevelText;
            public Image SelectionBorder;
        }

        [System.Serializable]
        public sealed class FormationOptionRefs
        {
            public string FormationId;
            public string DisplayName;
            public string BonusText;
            public bool IsClassic;
            public Button Button;
            public Image BgImage;
            public TMP_Text TitleText;
            public TMP_Text SubtitleText;
            public GameObject SubtitleRoot;
        }

        [System.Serializable]
        public sealed class CandidateSlotRefs
        {
            public Button Button;
            public Image SlotBg;
            public Image AvatarImage;
            public Image AttrRingImage;
            public Image ElementIconImage;
            public TMP_Text LevelText;
            public GameObject DeployedBadge;
            public Image SelectionBorder;
            public GameObject VipPlaceholderObject;
        }

        [System.Serializable]
        public sealed class OptionalFeatureBinding
        {
            public Button Button;
            public string FeatureTitle;
            public string HintMessage;
        }

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text toastText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Bitmap Digits (Power & Speed)")]
        [SerializeField] Image[] powerDigitImages; // 6 digits
        [SerializeField] Image[] speedDigitImages; // 5 digits
        [SerializeField] Sprite[] powerDigitSprites; // 0..9
        [SerializeField] Sprite[] speedDigitSprites; // 0..9

        [Header("Left 10-Formation Bars")]
        [SerializeField] FormationOptionRefs[] formationButtons;
        [SerializeField] Sprite barOnSprite;
        [SerializeField] Sprite barOffSprite;

        [Header("Center 3x3 Tactical Grid (9 cells)")]
        [SerializeField] GridCellRefs[] gridCells;
        [SerializeField] Sprite tileActiveSprite;
        [SerializeField] Sprite tileBlockedSprite;
        [SerializeField] Sprite[] orderSprites; // index 0..4 => order 1..5

        [Header("Element Icons (indexed by (int)Aoqi.Core.Element 0..10)")]
        [SerializeField] Sprite[] elementIconSprites;

        [Header("Right 4x4 Bag Candidate List")]
        [SerializeField] CandidateSlotRefs[] candidateSlots;
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;
        [SerializeField] Button autoDeployButton;
        [SerializeField] Button sortCandidatesButton;

        [Header("Optional Modern Controls (Safely Deletable in Hierarchy)")]
        [SerializeField] OptionalFeatureBinding[] optionalButtons;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
#pragma warning disable CS0067
        public event Action OnOpenBagRequested;
#pragma warning restore CS0067

        string viewingFormationId; // formation currently viewed/edited in this panel (distinct from ActiveFormationId until confirmed)
        int selectedSlotOrder = -1; // 0..4 active order slot
        string selectedCandidateInstanceId; // right-side pet selected for click-to-place
        int currentPage;
        int candidateSortMode; // 0=默认, 1=战力, 2=等级
        int candidateTab; // 0=竞技精灵, 1=BOSS克星
        bool bossTacticsMode; // false=竞技战术, true=BOSS战术
        Button topArenaTabButton;
        Button topBossTabButton;
        Image topArenaTabImage;
        Image topBossTabImage;
        Sprite topTabArenaOn, topTabArenaOff, topTabBossOn, topTabBossOff;
        Button arenaTabButton;
        Button bossTabButton;
        Image arenaTabImage;
        Image bossTabImage;
        Sprite tabArenaOn, tabArenaOff, tabBossOn, tabBossOff, bossRibbonSprite;
        Image[] gridBossRibbons;
        OfficialClassicPopupController classicPopup;
        readonly List<OwnedPetInstance> bagCandidates = new();
        Button setActiveFormationButton;
        Image setActiveFormationBg;
        TMP_Text setActiveFormationText;
        Sprite setActiveOnSprite;
        Sprite setActiveCurSprite;
        readonly Dictionary<string, GameObject> activeBarBadges = new(StringComparer.Ordinal);

        // Official drag-and-drop state (compatible with click-select/click-place)
        bool isDragging;
        bool dragFromGrid;
        int dragSourceOrder = -1;
        string dragPetInstanceId;
        int dragHoverOrder = -1;
        int suppressClickFrame = -1;
        GameObject dragGhostGo;
        RectTransform dragGhostRt;
        Image dragGhostImg;

        // v1 scoring: cached ruleset + a dynamic breakdown label under 03_Modern_Optional (deletable).
        BattleRuleSetV1 v1Rules;
        TMP_Text v1Info;
        GameObject v1InfoGo;

        // Official FightPower change animation (0.5s smooth digit roll + Up_Res/Down_Res burst VFX)
        // Bottom stats cluster centered under the 3x3 formation grid (centerX = 726, y = 866..1046)
        const float BottomPowerBgX = 477f;
        const float BottomPowerBgY = 866f;
        const float PowerDigitsStartX = 711f;
        const float PowerDigitsStartY = 878f;
        const float SpeedDigitsStartX = 710f;
        const float SpeedDigitsStartY = 951f;
        const float PowerHelpX = 920f;
        const float PowerHelpY = 869f;
        const float DigitSlotHeight = 49f;
        const float PowerAnimDuration = 0.5f;
        FightPowerEffectPlayer powerEft;
        ItemHoverTooltip hoverTooltip;
        TeamV1 lastPreviewTeam;
        bool hasPowerBaseline;
        int powerTarget, powerAnimStart, powerDisplayed;
        float powerAnimElapsed = PowerAnimDuration;

        internal void BindClassicPopup(OfficialClassicPopupController popup) => classicPopup = popup;

        public void Configure1To1(
            GameObject root,
            Button closeBtn,
            TMP_Text toastTxt,
            PetAssetCache cache,
            FormationOptionRefs[] formBtns,
            Sprite barOn,
            Sprite barOff,
            GridCellRefs[] cells9,
            Sprite activeTile,
            Sprite blockedTile,
            Sprite[] orders1To5,
            Sprite[] elementByEnum,
            Image[] powDigits,
            Image[] spdDigits,
            Sprite[] powSprites0To9,
            Sprite[] spdSprites0To9,
            CandidateSlotRefs[] candSlots16,
            Button prevBtn,
            Button nextBtn,
            TMP_Text pageTxt,
            Button autoBtn,
            Button sortBtn,
            OptionalFeatureBinding[] optBtns)
        {
            panelRoot = root;
            closeButton = closeBtn;
            toastText = toastTxt;
            assetCache = cache;
            formationButtons = formBtns;
            barOnSprite = barOn;
            barOffSprite = barOff;
            gridCells = cells9;
            tileActiveSprite = activeTile;
            tileBlockedSprite = blockedTile;
            orderSprites = orders1To5;
            elementIconSprites = elementByEnum;
            powerDigitImages = powDigits;
            speedDigitImages = spdDigits;
            powerDigitSprites = powSprites0To9;
            speedDigitSprites = spdSprites0To9;
            candidateSlots = candSlots16;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pageTxt;
            autoDeployButton = autoBtn;
            sortCandidatesButton = sortBtn;
            optionalButtons = optBtns;
        }

        bool isBound;

        void Awake()
        {
            EnsureBound();
        }

        void EnsureBound()
        {
            if (isBound) return;
            isBound = true;

            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (prevPageButton != null) prevPageButton.onClick.AddListener(() => ChangePage(-1));
            if (nextPageButton != null) nextPageButton.onClick.AddListener(() => ChangePage(1));
            if (autoDeployButton != null) autoDeployButton.onClick.AddListener(OnAutoDeployClicked);
            if (sortCandidatesButton != null) sortCandidatesButton.onClick.AddListener(OnSortCandidatesClicked);

            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb?.Button == null) continue;
                    var localFb = fb;
                    fb.Button.onClick.AddListener(() => OnSelectFormation(localFb));
                    if (fb.SubtitleText != null)
                    {
                        fb.SubtitleText.enableWordWrapping = false;
                        fb.SubtitleText.overflowMode = TextOverflowModes.Overflow;
                        fb.SubtitleText.enableAutoSizing = true;
                        fb.SubtitleText.fontSizeMin = 14f;
                        fb.SubtitleText.fontSizeMax = 19f;
                        var srt = fb.SubtitleText.rectTransform;
                        srt.anchoredPosition = new Vector2(84f, -38f);
                        srt.sizeDelta = new Vector2(182f, 26f);
                    }
                }
            }

            if (gridCells != null)
            {
                foreach (var cell in gridCells)
                {
                    if (cell?.Button == null) continue;
                    int r = cell.Row;
                    int c = cell.ScreenCol;
                    cell.Button.onClick.AddListener(() => OnGridCellClicked(r, c));
                    AttachDragRelay(cell.Button.gameObject,
                        e => BeginGridDrag(r, c, e),
                        UpdateDrag,
                        EndDrag);
                }
            }

            if (candidateSlots != null)
            {
                for (int i = 0; i < candidateSlots.Length; i++)
                {
                    int localIdx = i;
                    if (candidateSlots[i]?.Button != null)
                    {
                        candidateSlots[i].Button.onClick.AddListener(() => OnCandidateClicked(localIdx));
                        AttachDragRelay(candidateSlots[i].Button.gameObject,
                            e => BeginCandidateDrag(localIdx, e),
                            UpdateDrag,
                            EndDrag);
                    }
                }
            }

            if (optionalButtons != null)
            {
                foreach (var opt in optionalButtons)
                {
                    if (opt?.Button == null) continue;
                    string objName = opt.Button.gameObject.name;
                    if (objName == "Btn_SwitchNewVersion")
                    {
                        topBossTabButton = opt.Button;
                        topBossTabImage = opt.Button.GetComponent<Image>();
                        continue;
                    }
                    if (objName == "Tab_BorrowPet")
                    {
                        bossTabButton = opt.Button;
                        bossTabImage = opt.Button.GetComponent<Image>();
                        continue;
                    }
                    string msg = opt.HintMessage;
                    opt.Button.onClick.AddListener(() => ShowNotice(msg));
                }
            }

            BindCandidateTabsAndCleanup();
            HideLegacyToastBanner();
            EnsureSetActiveFormationUi();
            ApplyClassicDropdownLayout();
        }

        static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child.name == name) return child;
                var nested = FindDescendant(child, name);
                if (nested != null) return nested;
            }
            return null;
        }

        void BindCandidateTabsAndCleanup()
        {
            if (panelRoot == null) return;

            var topArenaTr = FindDescendant(panelRoot.transform, "Tab_ArenaTactics");
            if (topArenaTr != null)
            {
                topArenaTabImage = topArenaTr.GetComponent<Image>();
                if (topArenaTabImage != null) topArenaTabImage.raycastTarget = true;
                topArenaTabButton = topArenaTr.GetComponent<Button>() ?? topArenaTr.gameObject.AddComponent<Button>();
                topArenaTabButton.targetGraphic = topArenaTabImage;
                topArenaTabButton.transition = Selectable.Transition.None;
                topArenaTabButton.onClick.AddListener(() => SelectTacticsMode(false));
            }

            if (topBossTabButton == null)
            {
                var switchVer = FindDescendant(panelRoot.transform, "Btn_SwitchNewVersion");
                if (switchVer != null)
                {
                    topBossTabImage = switchVer.GetComponent<Image>();
                    topBossTabButton = switchVer.GetComponent<Button>() ?? switchVer.gameObject.AddComponent<Button>();
                }
            }
            if (topBossTabButton != null)
            {
                topBossTabButton.gameObject.SetActive(true);
                if (topBossTabImage != null) topBossTabImage.raycastTarget = true;
                topBossTabButton.targetGraphic = topBossTabImage;
                topBossTabButton.transition = Selectable.Transition.None;
                topBossTabButton.onClick.AddListener(() => SelectTacticsMode(true));
            }

            var arenaTr = FindDescendant(panelRoot.transform, "Tab_BagActive");
            if (arenaTr != null)
            {
                arenaTabImage = arenaTr.GetComponent<Image>();
                if (arenaTabImage != null) arenaTabImage.raycastTarget = true;
                arenaTabButton = arenaTr.GetComponent<Button>() ?? arenaTr.gameObject.AddComponent<Button>();
                arenaTabButton.targetGraphic = arenaTabImage;
                arenaTabButton.transition = Selectable.Transition.None;
                arenaTabButton.onClick.AddListener(() => SelectCandidateTab(0));
            }

            if (bossTabButton == null)
            {
                var bossTr = FindDescendant(panelRoot.transform, "Tab_BorrowPet");
                if (bossTr != null)
                {
                    bossTabImage = bossTr.GetComponent<Image>();
                    bossTabButton = bossTr.GetComponent<Button>() ?? bossTr.gameObject.AddComponent<Button>();
                }
            }
            if (bossTabButton != null)
            {
                bossTabButton.gameObject.SetActive(true);
                if (bossTabImage != null) bossTabImage.raycastTarget = true;
                bossTabButton.targetGraphic = bossTabImage;
                bossTabButton.transition = Selectable.Transition.None;
                bossTabButton.onClick.AddListener(() => SelectCandidateTab(1));
            }

            if (assetCache != null)
            {
                topTabArenaOn = assetCache.LoadExternalSprite("ui/tactics/top_tab_arena_on.png");
                topTabArenaOff = assetCache.LoadExternalSprite("ui/tactics/top_tab_arena_off.png");
                topTabBossOn = assetCache.LoadExternalSprite("ui/tactics/top_tab_boss_on.png");
                topTabBossOff = assetCache.LoadExternalSprite("ui/tactics/top_tab_boss_off.png");
                tabArenaOn = assetCache.LoadExternalSprite("ui/tactics/tab_arena_on.png");
                tabArenaOff = assetCache.LoadExternalSprite("ui/tactics/tab_arena_off.png");
                tabBossOn = assetCache.LoadExternalSprite("ui/tactics/tab_boss_on.png");
                tabBossOff = assetCache.LoadExternalSprite("ui/tactics/tab_boss_off.png");
                bossRibbonSprite = assetCache.LoadExternalSprite("ui/tactics/badge_boss_ribbon.png");
            }

            if (gridBossRibbons == null && gridCells != null)
            {
                gridBossRibbons = new Image[gridCells.Length];
                for (int i = 0; i < gridCells.Length; i++)
                {
                    var occ = gridCells[i]?.PetOccupiedRoot;
                    if (occ == null) continue;
                    var existing = occ.transform.Find("BossKillerRibbon");
                    Image img;
                    if (existing != null)
                    {
                        img = existing.GetComponent<Image>();
                    }
                    else
                    {
                        var go = new GameObject("BossKillerRibbon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        go.transform.SetParent(occ.transform, false);
                        var rt = go.GetComponent<RectTransform>();
                        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
                        rt.anchoredPosition = new Vector2(2f, 2f);
                        rt.sizeDelta = new Vector2(60f, 51f);
                        img = go.GetComponent<Image>();
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                    }
                    if (img != null)
                    {
                        img.sprite = bossRibbonSprite;
                        img.gameObject.SetActive(false);
                    }
                    gridBossRibbons[i] = img;
                }
            }

            UpdateTopTacticsTabVisuals();
            UpdateCandidateTabVisuals();
        }

        void SelectTacticsMode(bool bossMode)
        {
            if (bossTacticsMode == bossMode) return;
            bossTacticsMode = bossMode;
            candidateTab = bossMode ? 1 : 0;
            var save = GameFlowManager.EnsureInstance().ActiveSave;
            viewingFormationId = save != null ? save.GetActiveFormationId(bossTacticsMode) : "P";
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            currentPage = 0;
            hasPowerBaseline = false;
            Refresh();
        }

        void UpdateTopTacticsTabVisuals()
        {
            if (topArenaTabImage != null)
            {
                var sp = bossTacticsMode ? topTabArenaOff : topTabArenaOn;
                if (sp != null) topArenaTabImage.sprite = sp;
            }
            if (topBossTabImage != null)
            {
                var sp = bossTacticsMode ? topTabBossOn : topTabBossOff;
                if (sp != null) topBossTabImage.sprite = sp;
            }
        }

        void SelectCandidateTab(int tab)
        {
            int next = tab == 1 ? 1 : 0;
            if (candidateTab == next) return;
            candidateTab = next;
            currentPage = 0;
            selectedCandidateInstanceId = null;
            Refresh();
        }

        void UpdateCandidateTabVisuals()
        {
            bool bossMode = candidateTab == 1;
            if (arenaTabImage != null)
            {
                var sp = bossMode ? tabArenaOff : tabArenaOn;
                if (sp != null) arenaTabImage.sprite = sp;
                arenaTabImage.rectTransform.sizeDelta = new Vector2(168f, bossMode ? 51f : 50f);
            }
            if (bossTabImage != null)
            {
                var sp = bossMode ? tabBossOn : tabBossOff;
                if (sp != null) bossTabImage.sprite = sp;
                bossTabImage.rectTransform.sizeDelta = new Vector2(168f, bossMode ? 50f : 51f);
            }
        }

        static bool IsBossKillerPet(int unitId) =>
            ClassicBossKillerIds.IsBossKiller(unitId, GameFlowManager.Instance?.FullUnitCatalog);

        void ApplyClassicDropdownLayout()
        {
            if (panelRoot == null) return;
            var optLayer = panelRoot.transform.Find("03_Modern_Optional");

            void SetObjActive(string objName, bool active)
            {
                var tr = optLayer != null ? optLayer.Find(objName) : null;
                if (tr != null) tr.gameObject.SetActive(active);
            }

            // Keep ONLY 2 dropdown pills on top above the 3x3 grid: 英雄 (left) and 契约兽 (right).
            SetObjActive("Dropdown_Psychics", false);
            SetObjActive("Dropdown_Transform", false);
            SetObjActive("Dropdown_Ride", false);

            if (optionalButtons != null)
            {
                foreach (var opt in optionalButtons)
                {
                    if (opt?.Button == null) continue;
                    string n = opt.Button.gameObject.name;
                    if (n is "Dropdown_Psychics" or "Dropdown_Transform" or "Dropdown_Ride")
                        opt.Button.gameObject.SetActive(false);
                }
            }

            var heroTr = optLayer != null ? optLayer.Find("Dropdown_Hero") as RectTransform : null;
            if (heroTr != null)
            {
                heroTr.gameObject.SetActive(true);
                heroTr.anchorMin = heroTr.anchorMax = heroTr.pivot = new Vector2(0f, 1f);
                heroTr.anchoredPosition = new Vector2(488f, -163f);
                heroTr.sizeDelta = new Vector2(221f, 56f);
                var heroImg = heroTr.GetComponent<Image>();
                var topSp = assetCache != null ? assetCache.LoadExternalSprite("ui/tactics/opt_hero_top.png") : null;
                if (heroImg != null && topSp != null)
                    heroImg.sprite = topSp;
            }

            var summonTr = optLayer != null ? optLayer.Find("Dropdown_Summon") as RectTransform : null;
            if (summonTr != null)
            {
                summonTr.gameObject.SetActive(true);
                summonTr.anchorMin = summonTr.anchorMax = summonTr.pivot = new Vector2(0f, 1f);
                summonTr.anchoredPosition = new Vector2(743f, -163f);
                summonTr.sizeDelta = new Vector2(221f, 56f);
            }

            // Center bottom FightPower/Speed cluster under the 3x3 grid (477..975, centerX = 726)
            var fpBgTr = FindDescendant(panelRoot.transform, "FightPowerBg") as RectTransform;
            if (fpBgTr != null)
            {
                fpBgTr.anchorMin = fpBgTr.anchorMax = fpBgTr.pivot = new Vector2(0f, 1f);
                fpBgTr.anchoredPosition = new Vector2(BottomPowerBgX, -BottomPowerBgY);
                fpBgTr.sizeDelta = new Vector2(476f, 132f);
            }

            // Attach official hover tooltip to '?' help button beside FightPower
            var helpTr = optLayer != null ? optLayer.Find("Btn_PowerHelp") as RectTransform : null;
            if (helpTr != null)
            {
                helpTr.anchorMin = helpTr.anchorMax = helpTr.pivot = new Vector2(0f, 1f);
                helpTr.anchoredPosition = new Vector2(PowerHelpX, -PowerHelpY);
                helpTr.sizeDelta = new Vector2(55f, 58f);
            }
            if (helpTr != null && helpTr.GetComponent<EventTrigger>() == null && assetCache != null)
            {
                hoverTooltip ??= new ItemHoverTooltip(panelRoot.GetComponent<RectTransform>(), assetCache);
                var trig = helpTr.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ =>
                {
                    string body = "全员战斗力 = 精灵战斗力 + 英雄技战斗力加成 + 阵型战斗力加成";
                    if (lastPreviewTeam != null)
                    {
                        int personal = lastPreviewTeam.Members.Sum(m => m.Power);
                        int heroInc = lastPreviewTeam.Members.Sum(m => m.HeroIncrement);
                        int lv = lastPreviewTeam.FormationLevel;
                        body = $"精灵个人战力：{personal}\n英雄技战力加成：{heroInc}\n阵型战力加成（{lv}级 +{lv}%）：{lastPreviewTeam.FormationPowerBonus}\n\n{body}";
                    }
                    hoverTooltip?.Show(helpTr, "全员战斗力", $"当前全员战斗力：{powerTarget}", body, 420f);
                });
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => hoverTooltip?.Hide());
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);
            }
        }

        static void AttachDragRelay(GameObject go, Action<PointerEventData> onBegin,
            Action<PointerEventData> onDrag, Action<PointerEventData> onEnd)
        {
            var relay = go.GetComponent<TacticsDragRelay>() ?? go.AddComponent<TacticsDragRelay>();
            relay.OnBegin = onBegin;
            relay.OnMove = onDrag;
            relay.OnEnd = onEnd;
        }

        sealed class TacticsDragRelay : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            internal Action<PointerEventData> OnBegin, OnMove, OnEnd;
            public void OnBeginDrag(PointerEventData e) => OnBegin?.Invoke(e);
            public void OnDrag(PointerEventData e) => OnMove?.Invoke(e);
            public void OnEndDrag(PointerEventData e) => OnEnd?.Invoke(e);
        }

        void EnsureSetActiveFormationUi()
        {
            if (autoDeployButton == null) return;
            var parent = autoDeployButton.transform.parent as RectTransform;
            if (parent == null) return;

            // Place "一键布阵" and "设为出战" side-by-side cleanly on the top bezel of the 3x3 grid (x=481..970)
            var autoRt = autoDeployButton.GetComponent<RectTransform>();
            if (autoRt != null)
            {
                autoRt.anchoredPosition = new Vector2(476f, -240f);
                autoRt.sizeDelta = new Vector2(246f, 60f);
            }

            if (setActiveFormationButton == null)
            {
                setActiveOnSprite = assetCache != null ? assetCache.LoadExternalSprite("ui/tactics/btn_set_active_on.png") : null;
                setActiveCurSprite = assetCache != null ? assetCache.LoadExternalSprite("ui/tactics/btn_set_active_cur.png") : null;

                var existing = parent.Find("Btn_SetActiveFormation");
                if (existing != null)
                {
                    setActiveFormationButton = existing.GetComponent<Button>();
                    setActiveFormationBg = existing.GetComponent<Image>();
                    setActiveFormationText = existing.GetComponentInChildren<TMP_Text>(true);
                }
                else
                {
                    var go = new GameObject("Btn_SetActiveFormation", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                    go.transform.SetParent(parent, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.anchoredPosition = new Vector2(730f, -240f);
                    rt.sizeDelta = new Vector2(246f, 60f);

                    setActiveFormationBg = go.GetComponent<Image>();
                    setActiveFormationBg.sprite = setActiveOnSprite != null ? setActiveOnSprite : barOnSprite;
                    setActiveFormationBg.type = Image.Type.Simple;
                    setActiveFormationBg.preserveAspect = true;

                    setActiveFormationButton = go.GetComponent<Button>();
                    setActiveFormationButton.targetGraphic = setActiveFormationBg;

                    var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                    txtGo.transform.SetParent(go.transform, false);
                    var txtRt = txtGo.GetComponent<RectTransform>();
                    txtRt.anchorMin = Vector2.zero;
                    txtRt.anchorMax = Vector2.one;
                    txtRt.offsetMin = new Vector2(8f, 4f);
                    txtRt.offsetMax = new Vector2(-8f, -4f);

                    var label = txtGo.GetComponent<TextMeshProUGUI>();
                    label.font = toastText != null ? toastText.font : (formationButtons != null && formationButtons.Length > 0 ? formationButtons[0]?.TitleText?.font : null);
                    label.text = "设为出战";
                    label.fontSize = 26;
                    label.fontStyle = FontStyles.Bold;
                    label.alignment = TextAlignmentOptions.Center;
                    label.color = Color.white;
                    label.outlineWidth = 0.25f;
                    label.outlineColor = new Color32(10, 52, 36, 255);
                    label.raycastTarget = false;
                    setActiveFormationText = label;
                    if (setActiveOnSprite != null)
                        txtGo.SetActive(false);
                }

                if (setActiveFormationButton != null)
                    setActiveFormationButton.onClick.AddListener(OnSetActiveFormationClicked);
            }

            // Clone official "出战" badge onto each left formation bar to clearly mark the active battle formation
            Sprite fightBadgeSprite = null;
            if (candidateSlots != null)
            {
                for (int i = 0; i < candidateSlots.Length; i++)
                {
                    var badgeObj = candidateSlots[i]?.DeployedBadge;
                    if (badgeObj == null) continue;
                    var badgeImg = badgeObj.GetComponent<Image>();
                    if (badgeImg != null && badgeImg.sprite != null)
                    {
                        fightBadgeSprite = badgeImg.sprite;
                        break;
                    }
                }
            }

            if (formationButtons != null && fightBadgeSprite != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb?.BgImage == null || string.IsNullOrEmpty(fb.FormationId) || activeBarBadges.ContainsKey(fb.FormationId))
                        continue;
                    var barRt = fb.BgImage.rectTransform;
                    var badgeTf = barRt.Find("ActiveBattleBadge");
                    GameObject badgeGo;
                    if (badgeTf != null)
                    {
                        badgeGo = badgeTf.gameObject;
                    }
                    else
                    {
                        badgeGo = new GameObject("ActiveBattleBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        badgeGo.transform.SetParent(barRt, false);
                        var brt = badgeGo.GetComponent<RectTransform>();
                        brt.anchorMin = brt.anchorMax = new Vector2(1f, 1f);
                        brt.pivot = new Vector2(1f, 1f);
                        brt.anchoredPosition = new Vector2(-4f, 4f);
                        brt.sizeDelta = new Vector2(56f, 40f);
                        var img = badgeGo.GetComponent<Image>();
                        img.sprite = fightBadgeSprite;
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                    }
                    badgeGo.SetActive(false);
                    activeBarBadges[fb.FormationId] = badgeGo;
                }
            }
        }

        GameObject ToastContainer => (toastText != null && toastText.transform.parent != null && toastText.transform.parent.name == "ToastBanner")
            ? toastText.transform.parent.gameObject
            : toastText != null ? toastText.gameObject : null;

        void HideLegacyToastBanner()
        {
            var container = ToastContainer;
            if (container != null && container.activeSelf)
                container.SetActive(false);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (powerAnimElapsed < PowerAnimDuration)
            {
                powerAnimElapsed = Mathf.Min(PowerAnimDuration, powerAnimElapsed + Time.unscaledDeltaTime);
                int cur = Mathf.RoundToInt(Mathf.Lerp(powerAnimStart, powerTarget, powerAnimElapsed / PowerAnimDuration));
                if (cur != powerDisplayed)
                {
                    powerDisplayed = cur;
                    RenderBitmapNumber(powerDigitImages, powerDigitSprites, cur, PowerDigitsStartX, PowerDigitsStartY, 0f, 34f);
                }
            }
            powerEft?.Tick(Time.unscaledDeltaTime);

            if (gridCells == null) return;
            bool guideTargets = isDragging || !string.IsNullOrEmpty(selectedCandidateInstanceId) || selectedSlotOrder >= 0;
            if (!guideTargets) return;
            var save = GameFlowManager.Instance?.ActiveSave;
            if (save == null) return;
            string viewFid = CurrentViewingFormationId(save);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            var softGlow = Color.Lerp(Color.white, new Color(1f, 0.94f, 0.68f, 1f), 0.35f + 0.40f * pulse);
            var hoverGlow = new Color(1f, 0.96f, 0.58f, 1f);
            foreach (var cell in gridCells)
            {
                if (cell?.TileBg == null) continue;
                int order = FindSlotOrderForScreenPos(viewFid, cell.Row, cell.ScreenCol);
                if (order < 0) continue;
                if (isDragging && order == dragHoverOrder)
                    cell.TileBg.color = hoverGlow;
                else if (isDragging && dragFromGrid && order == dragSourceOrder)
                    cell.TileBg.color = new Color(0.78f, 0.82f, 0.88f, 1f);
                else if (!isDragging && selectedSlotOrder == order)
                    cell.TileBg.color = Color.white;
                else
                    cell.TileBg.color = softGlow;
            }
        }

        void OnDisable()
        {
            CancelDrag();
            powerEft?.Stop();
            hoverTooltip?.Hide();
        }

        public void Open() => Open(false);

        public void Open(bool initialBossTactics)
        {
            if (panelRoot == null) return;
            EnsureBound();
            ApplyClassicDropdownLayout();
            HideLegacyToastBanner();
            CancelDrag();
            hasPowerBaseline = false;
            powerEft?.Stop();
            hoverTooltip?.Hide();
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            bossTacticsMode = initialBossTactics;
            viewingFormationId = flow.ActiveSave?.GetActiveFormationId(bossTacticsMode) ?? "P";
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            candidateTab = bossTacticsMode ? 1 : 0;
            currentPage = 0;
            panelRoot.SetActive(true);
            EnsureV1Rules();
            EnsureV1Info();
            Refresh();
        }

        void EnsureV1Rules()
        {
            if (v1Rules != null) return;
            var data = GameFlowManager.Instance?.CultivationV1;
            if (data != null) v1Rules = RuleSetFactory.CreateCultivationV1(data);
        }

        void EnsureV1Info()
        {
            if (v1Info != null || panelRoot == null) return;
            var layer = panelRoot.transform.Find("03_Modern_Optional");
            var parent = layer != null ? layer : panelRoot.transform;
            var go = new GameObject("V1_TeamScore", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(361f, -1002f);
            rt.sizeDelta = new Vector2(730f, 44f);
            var label = go.GetComponent<TextMeshProUGUI>();
            label.font = toastText != null ? toastText.font
                : (formationButtons != null && formationButtons.Length > 0 ? formationButtons[0]?.TitleText?.font : null);
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color32(75, 38, 6, 255);
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = 17f;
            label.lineSpacing = 4f;
            label.text = "";
            v1Info = label;
            v1InfoGo = go;
        }

        TeamV1 PreviewTeam(PlayerSaveProfile save, string fid)
        {
            EnsureV1Rules();
            var flow = GameFlowManager.Instance;
            if (v1Rules == null || save == null || flow?.FullUnitCatalog == null) return null;
            try { return BattleSaveBridge.BuildPreviewTeamV1(save, flow.FullUnitCatalog, v1Rules, fid, bossTacticsMode); }
            catch (Exception e) { Debug.LogWarning($"[Tactics] v1 preview failed: {e.Message}"); return null; }
        }

        string V1BonusText(string fid) => v1Rules != null ? BattleSaveBridge.FormationBonusText(v1Rules, fid) : null;

        void OnDestroy()
        {
            powerEft?.Dispose();
            if (v1InfoGo != null) Destroy(v1InfoGo);
            if (dragGhostGo != null) Destroy(dragGhostGo);
        }

        public void Close()
        {
            CloseSilent();
            OnClosed?.Invoke();
        }

        void CloseSilent()
        {
            CancelDrag();
            powerEft?.Stop();
            hoverTooltip?.Hide();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        void EnsureDragGhost()
        {
            if (dragGhostGo != null || panelRoot == null) return;
            dragGhostGo = new GameObject("DragPetGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            dragGhostGo.transform.SetParent(panelRoot.transform, false);
            dragGhostRt = dragGhostGo.GetComponent<RectTransform>();
            dragGhostRt.sizeDelta = new Vector2(114f, 114f);
            dragGhostImg = dragGhostGo.GetComponent<Image>();
            dragGhostImg.preserveAspect = true;
            dragGhostImg.raycastTarget = false;
            dragGhostImg.color = new Color(1f, 1f, 1f, 0.88f);
            dragGhostGo.SetActive(false);
        }

        void BeginCandidateDrag(int localIdx, PointerEventData e)
        {
            int idx = currentPage * CandidatesPerPage + localIdx;
            if (idx < 0 || idx >= bagCandidates.Count) return;
            var pet = bagCandidates[idx];
            if (pet == null) return;
            StartDragVisual(pet, fromGrid: false, sourceOrder: -1, e);
        }

        void BeginGridDrag(int row, int screenCol, PointerEventData e)
        {
            var save = GameFlowManager.Instance?.ActiveSave;
            if (save == null) return;
            string viewFid = CurrentViewingFormationId(save);
            int order = FindSlotOrderForScreenPos(viewFid, row, screenCol);
            if (order < 0) return;
            var pet = save.FindPet(save.GetFormationSlots(viewFid, bossTacticsMode)[order]);
            if (pet == null || !PlayerSaveProfile.IsActiveBagZone(pet.StorageZone)) return;
            StartDragVisual(pet, fromGrid: true, sourceOrder: order, e);
        }

        void StartDragVisual(OwnedPetInstance pet, bool fromGrid, int sourceOrder, PointerEventData e)
        {
            EnsureDragGhost();
            if (dragGhostGo == null) return;
            var av = assetCache != null
                ? (pet.CurrentHp <= 0 ? assetCache.GetGrayAvatar(pet.UnitId) : assetCache.GetAvatar(pet.UnitId))
                : null;
            if (av == null) return;
            isDragging = true;
            dragFromGrid = fromGrid;
            dragSourceOrder = sourceOrder;
            dragPetInstanceId = pet.InstanceId;
            dragHoverOrder = -1;
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            dragGhostImg.sprite = av;
            dragGhostRt.SetAsLastSibling();
            dragGhostGo.SetActive(true);
            Refresh();
            UpdateDrag(e);
        }

        void UpdateDrag(PointerEventData e)
        {
            if (!isDragging || dragGhostRt == null || panelRoot == null) return;
            var rootRt = panelRoot.transform as RectTransform;
            if (rootRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(rootRt, e.position, e.pressEventCamera, out var localPt))
                dragGhostRt.localPosition = new Vector3(localPt.x, localPt.y, 0f);

            int nextHover = HitTestActiveGridOrder(e);
            if (nextHover != dragHoverOrder)
            {
                dragHoverOrder = nextHover;
                UpdateDragSelectionBorders();
            }
        }

        void EndDrag(PointerEventData e)
        {
            if (!isDragging) return;
            suppressClickFrame = Time.frameCount;
            bool fromGrid = dragFromGrid;
            int sourceOrder = dragSourceOrder;
            string petId = dragPetInstanceId;
            int targetOrder = HitTestActiveGridOrder(e);
            CancelDrag();

            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;
            string viewFid = CurrentViewingFormationId(save);

            if (targetOrder >= 0)
            {
                if (fromGrid)
                {
                    if (sourceOrder >= 0 && targetOrder != sourceOrder)
                    {
                        save.SwapFormationSlots(sourceOrder, targetOrder, viewFid, bossTacticsMode);
                        flow.SaveActive();
                    }
                }
                else if (!string.IsNullOrEmpty(petId))
                {
                    if (save.DeployPetToSlot(petId, targetOrder, viewFid, bossTacticsMode))
                        flow.SaveActive();
                }
            }
            else if (fromGrid && sourceOrder >= 0)
            {
                // Dragging a deployed pet outside the 3x3 grid undeploys it cleanly (official Flash behavior).
                if (save.UndeploySlot(sourceOrder, viewFid, bossTacticsMode))
                    flow.SaveActive();
            }

            Refresh();
        }

        void CancelDrag()
        {
            isDragging = false;
            dragFromGrid = false;
            dragSourceOrder = -1;
            dragPetInstanceId = null;
            dragHoverOrder = -1;
            if (dragGhostGo != null) dragGhostGo.SetActive(false);
        }

        int HitTestActiveGridOrder(PointerEventData e)
        {
            var save = GameFlowManager.Instance?.ActiveSave;
            if (save == null || gridCells == null) return -1;
            string viewFid = CurrentViewingFormationId(save);
            foreach (var cell in gridCells)
            {
                if (cell?.Button == null) continue;
                int order = FindSlotOrderForScreenPos(viewFid, cell.Row, cell.ScreenCol);
                if (order < 0) continue;
                var rt = cell.Button.GetComponent<RectTransform>();
                if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, e.position, e.pressEventCamera))
                    return order;
            }
            return -1;
        }

        void UpdateDragSelectionBorders()
        {
            var save = GameFlowManager.Instance?.ActiveSave;
            if (save == null || gridCells == null) return;
            string viewFid = CurrentViewingFormationId(save);
            foreach (var cell in gridCells)
            {
                if (cell?.SelectionBorder == null) continue;
                int order = FindSlotOrderForScreenPos(viewFid, cell.Row, cell.ScreenCol);
                cell.SelectionBorder.enabled = order >= 0 && order == dragHoverOrder;
            }
        }

        void ChangePage(int delta)
        {
            int maxPages = Math.Max(1, (bagCandidates.Count + CandidatesPerPage - 1) / CandidatesPerPage);
            currentPage = Mathf.Clamp(currentPage + delta, 0, maxPages - 1);
            selectedCandidateInstanceId = null;
            Refresh();
        }

        string CurrentViewingFormationId(PlayerSaveProfile save)
        {
            if (string.IsNullOrWhiteSpace(viewingFormationId))
                viewingFormationId = save?.GetActiveFormationId(bossTacticsMode) ?? "P";
            return viewingFormationId;
        }

        string GetFormationDisplayName(string fid)
        {
            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                    if (fb != null && string.Equals(fb.FormationId, fid, StringComparison.Ordinal))
                        return fb.DisplayName;
            }
            return PetAssetCache.GetFormationName(fid);
        }

        void OnSelectFormation(FormationOptionRefs fb)
        {
            if (fb == null || string.IsNullOrEmpty(fb.FormationId)) return;
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;
            // Ensure all 10 standard formations are unlocked; clicking a bar only switches the viewed/edited formation.
            save.UnlockFormation(fb.FormationId);
            viewingFormationId = fb.FormationId;
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            Refresh();
        }

        void OnSetActiveFormationClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;
            string fid = CurrentViewingFormationId(save);
            save.UnlockFormation(fid);
            if (save.SetFormation(fid, bossTacticsMode))
            {
                flow.SaveActive();
                Refresh();
            }
        }

        int FindSlotOrderForScreenPos(string formationId, int row, int screenCol)
        {
            var rules = PetAssetCache.ClassicRules;
            if (!rules.Formations.TryGetValue(formationId, out var form))
                form = rules.Formations["P"];
            int depth = 2 - screenCol; // right column (2) = depth 0 (front)
            int cellId = Aoqi.Core.Grid.Cell(row, depth);
            for (int order = 0; order < form.Cells.Count; order++)
            {
                if (form.Cells[order] == cellId)
                    return order;
            }
            return -1;
        }

        void OnGridCellClicked(int row, int screenCol)
        {
            if (isDragging || suppressClickFrame == Time.frameCount) return;
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;

            string viewFid = CurrentViewingFormationId(save);
            int order = FindSlotOrderForScreenPos(viewFid, row, screenCol);
            if (order < 0) return;

            var slots = save.GetFormationSlots(viewFid, bossTacticsMode);
            string occupant = slots[order];

            // Case 1: User already picked a candidate pet on the right -> place/replace/swap into this grid cell!
            if (!string.IsNullOrEmpty(selectedCandidateInstanceId))
            {
                var chosenPet = save.FindPet(selectedCandidateInstanceId);
                if (chosenPet == null || !PlayerSaveProfile.IsActiveBagZone(chosenPet.StorageZone))
                {
                    selectedCandidateInstanceId = null;
                    Refresh();
                    return;
                }

                // Clicking the exact same cell where this chosen pet already stands -> undeploy it cleanly
                if (string.Equals(occupant, selectedCandidateInstanceId, StringComparison.Ordinal))
                {
                    save.UndeploySlot(order, viewFid, bossTacticsMode);
                    flow.SaveActive();
                    selectedCandidateInstanceId = null;
                    selectedSlotOrder = -1;
                    Refresh();
                    return;
                }

                if (save.DeployPetToSlot(selectedCandidateInstanceId, order, viewFid, bossTacticsMode))
                {
                    flow.SaveActive();
                    selectedCandidateInstanceId = null;
                    selectedSlotOrder = -1;
                    Refresh();
                }
                return;
            }

            // Case 2: User already selected another active grid cell -> swap them!
            if (selectedSlotOrder >= 0 && selectedSlotOrder != order)
            {
                string prevOccupant = slots[selectedSlotOrder];
                if (!string.IsNullOrEmpty(prevOccupant) || !string.IsNullOrEmpty(occupant))
                {
                    save.SwapFormationSlots(selectedSlotOrder, order, viewFid, bossTacticsMode);
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    Refresh();
                    return;
                }
            }

            // Case 3: Clicking the already-selected occupied grid cell again -> undeploy it
            if (selectedSlotOrder == order)
            {
                if (!string.IsNullOrEmpty(occupant))
                {
                    save.UndeploySlot(order, viewFid, bossTacticsMode);
                    flow.SaveActive();
                }
                selectedSlotOrder = -1;
                Refresh();
                return;
            }

            // Case 4: Select this grid cell
            selectedSlotOrder = order;
            selectedCandidateInstanceId = null;
            Refresh();
        }

        void OnCandidateClicked(int localIdx)
        {
            if (isDragging || suppressClickFrame == Time.frameCount) return;
            int idx = currentPage * CandidatesPerPage + localIdx;
            if (idx < 0 || idx >= bagCandidates.Count)
            {
                // Empty slot (e.g. VIP 1/2 placeholder on bottom row of Arena tab)
                if (candidateTab == 0 && currentPage == 0 && localIdx >= 12)
                    ShowNotice("背包基础容量为 12 只，底行 4 格为官方 VIP 扩展槽位占位。");
                return;
            }

            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            string viewFid = CurrentViewingFormationId(save);
            var slots = save.GetFormationSlots(viewFid, bossTacticsMode);
            var pet = bagCandidates[idx];

            // If user ALREADY picked a grid cell first -> place this pet directly into that chosen grid cell!
            if (selectedSlotOrder >= 0)
            {
                int targetSlot = selectedSlotOrder;
                string existingId = slots[targetSlot];
                if (string.Equals(existingId, pet.InstanceId, StringComparison.Ordinal))
                {
                    save.UndeploySlot(targetSlot, viewFid, bossTacticsMode);
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    selectedCandidateInstanceId = null;
                    Refresh();
                    return;
                }

                if (save.DeployPetToSlot(pet.InstanceId, targetSlot, viewFid, bossTacticsMode))
                {
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    selectedCandidateInstanceId = null;
                    Refresh();
                }
                return;
            }

            // Standard click-to-select -> click-to-place workflow:
            if (string.Equals(selectedCandidateInstanceId, pet.InstanceId, StringComparison.Ordinal))
            {
                selectedCandidateInstanceId = null;
                Refresh();
                return;
            }

            selectedCandidateInstanceId = pet.InstanceId;
            selectedSlotOrder = -1;
            Refresh();
        }

        void OnSortCandidatesClicked()
        {
            candidateSortMode = (candidateSortMode + 1) % 3;
            currentPage = 0;
            selectedCandidateInstanceId = null;
            Refresh();
        }

        void OnAutoDeployClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            bool bossMode = candidateTab == 1;
            var bag = bossMode ? save.GetBossBagPets() : save.GetBagPets();
            if (bag.Count == 0)
            {
                ShowNotice(bossMode
                    ? "BOSS克星专属背包为空，请先获取或从精灵仓库放入 BOSS克星 精灵！"
                    : "精灵背包为空，请先从精灵仓库放入精灵！");
                return;
            }

            string viewFid = CurrentViewingFormationId(save);
            save.ClearFormationSlots(viewFid, bossTacticsMode);

            var ranked = bag
                .OrderByDescending(p => p.CurrentHp > 0 ? 1 : 0)
                .ThenByDescending(PetAssetCache.ComputeCombatPower)
                .Take(PlayerSaveProfile.FormationSlotCount)
                .ToList();

            for (int i = 0; i < ranked.Count; i++)
                save.DeployPetToSlot(ranked[i].InstanceId, i, viewFid, bossTacticsMode);

            flow.SaveActive();
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            Refresh();
        }

        public void Refresh()
        {
            HideLegacyToastBanner();
            UpdateTopTacticsTabVisuals();
            UpdateCandidateTabVisuals();
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            string activeFid = save.GetActiveFormationId(bossTacticsMode);
            string viewFid = CurrentViewingFormationId(save);
            var viewSlots = save.GetFormationSlots(viewFid, bossTacticsMode);

            // 1. v1 team scoring (personal power + hero increment + formation level bonus) rendered as official bitmap digits;
            //    falls back to the classic sums when the formation is not v1-eligible.
            var team = PreviewTeam(save, viewFid);
            lastPreviewTeam = team;
            int totalPower, totalSpeed;
            if (team != null)
            {
                totalPower = team.Power;
                totalSpeed = team.Members.Sum(m => m.Panel[7]);
            }
            else
            {
                totalPower = 0;
                totalSpeed = 0;
                foreach (var (_, pet) in save.GetDeployedPets(viewFid, bossTacticsMode))
                {
                    totalPower += PetAssetCache.ComputeCombatPower(pet);
                    totalSpeed += PetAssetCache.ComputeSpeed(pet);
                }
                totalPower = PetStatCalculatorV1.ApplyFormationLevelPower(totalPower, save.GetFormationLevel(viewFid));
            }
            UpdateFightPowerDisplay(totalPower);
            RenderBitmapNumber(speedDigitImages, speedDigitSprites, totalSpeed, SpeedDigitsStartX, SpeedDigitsStartY, -5f, 35f);
            if (v1Info != null)
            {
                if (team != null)
                {
                    int personal = team.Members.Sum(m => m.Power);
                    int hero = team.Members.Sum(m => m.HeroIncrement);
                    int formBonus = team.FormationPowerBonus;
                    string leaderName = team.Leader != null ? PetAssetCache.GetPetName(save.FindPet(team.Leader)) : "无";
                    string heroName = "未激活";
                    if (team.HeroId != 0 && team.Leader != null)
                    {
                        int captainId = team.Members.First(m => m.InstanceId == team.Leader).PetId;
                        var catalog = GameFlowManager.Instance?.FullUnitCatalog;
                        var def = catalog != null && catalog.ContainsKey(captainId) ? catalog[captainId].HeroSkill : null;
                        heroName = def?.Name ?? ("英雄技" + team.HeroId);
                    }
                    v1Info.text = $"个人战力和 {personal} + 英雄技增量 {hero} + 阵型({team.FormationLevel}级) {formBonus} = <b>阵容总战力 {totalPower}</b>\n<color=#6B3A0E>队长：{leaderName}   ·   英雄技：{heroName}</color>";
                    v1InfoGo.SetActive(true);
                }
                else
                {
                    v1Info.text = "";
                    v1InfoGo.SetActive(false);
                }
            }

            // 1b. Update explicit "设为出战" / "当前出战" official trapezoid tab button state
            bool viewingIsActive = string.Equals(viewFid, activeFid, StringComparison.Ordinal);
            if (setActiveFormationButton != null)
            {
                setActiveFormationButton.interactable = !viewingIsActive;
                bool hasBakedArt = setActiveOnSprite != null && setActiveCurSprite != null;
                if (setActiveFormationBg != null)
                {
                    if (hasBakedArt)
                    {
                        setActiveFormationBg.sprite = viewingIsActive ? setActiveCurSprite : setActiveOnSprite;
                        setActiveFormationBg.color = Color.white;
                    }
                    else
                    {
                        setActiveFormationBg.color = viewingIsActive ? new Color(0.76f, 0.84f, 0.90f, 0.92f) : Color.white;
                    }
                }
                if (setActiveFormationText != null)
                {
                    setActiveFormationText.gameObject.SetActive(!hasBakedArt);
                    if (!hasBakedArt)
                        setActiveFormationText.text = viewingIsActive ? "当前出战" : "设为出战";
                }
            }

            // 2. Left 10 Official Formation Bars (highlight viewed formation, show "出战" badge on ActiveFormationId)
            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb == null) continue;
                    bool isCur = string.Equals(fb.FormationId, viewFid, StringComparison.Ordinal);
                    bool isBattleActive = string.Equals(fb.FormationId, activeFid, StringComparison.Ordinal);
                    if (fb.BgImage != null)
                    {
                        if (barOnSprite != null && barOffSprite != null)
                        {
                            fb.BgImage.sprite = isCur ? barOnSprite : barOffSprite;
                            fb.BgImage.color = Color.white;
                        }
                    }
                    if (fb.TitleText != null)
                    {
                        fb.TitleText.text = fb.DisplayName;
                        fb.TitleText.color = isCur ? Color.white : new Color(0x4D / 255f, 0x3C / 255f, 0x3C / 255f, 1f);
                        var rt = fb.TitleText.rectTransform;
                        rt.anchoredPosition = isCur ? new Vector2(88f, -6f) : new Vector2(88f, -18f);
                        rt.sizeDelta = new Vector2(174f, isCur ? 30f : 34f);
                    }
                    if (fb.SubtitleText != null)
                    {
                        fb.SubtitleText.enableWordWrapping = false;
                        fb.SubtitleText.text = V1BonusText(fb.FormationId) ?? fb.BonusText;
                    }
                    if (fb.SubtitleRoot != null)
                    {
                        fb.SubtitleRoot.SetActive(isCur);
                    }
                    if (!string.IsNullOrEmpty(fb.FormationId) && activeBarBadges.TryGetValue(fb.FormationId, out var badgeGo) && badgeGo != null)
                    {
                        badgeGo.SetActive(isBattleActive);
                    }
                }
            }

            // 3. Center 3x3 right-facing tactical grid (shows viewed formation's saved slots)
            if (gridCells != null)
            {
                for (int gi = 0; gi < gridCells.Length; gi++)
                {
                    var cell = gridCells[gi];
                    if (cell == null) continue;
                    int order = FindSlotOrderForScreenPos(viewFid, cell.Row, cell.ScreenCol);
                    bool active = order >= 0;

                    if (cell.Button != null) cell.Button.interactable = active;
                    if (cell.TileBg != null)
                    {
                        cell.TileBg.sprite = active ? tileActiveSprite : tileBlockedSprite;
                        cell.TileBg.color = Color.white;
                    }

                    if (!active)
                    {
                        if (cell.OrderNumberImage != null) cell.OrderNumberImage.enabled = false;
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(false);
                        if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = false;
                        continue;
                    }

                    string occupantId = viewSlots[order];
                    var pet = save.FindPet(occupantId);
                    bool hasPet = pet != null && PlayerSaveProfile.IsActiveBagZone(pet.StorageZone);

                    if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = (selectedSlotOrder == order);

                    if (hasPet)
                    {
                        if (cell.OrderNumberImage != null) cell.OrderNumberImage.enabled = false;
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(true);
                        if (cell.AvatarImage != null)
                        {
                            var av = assetCache != null
                                ? (pet.CurrentHp <= 0 ? assetCache.GetGrayAvatar(pet.UnitId) : assetCache.GetAvatar(pet.UnitId))
                                : null;
                            cell.AvatarImage.sprite = av;
                            cell.AvatarImage.enabled = av != null;
                            cell.AvatarImage.color = Color.white;
                        }
                        if (cell.ElementIconImage != null)
                        {
                            var elSp = GetElementSprite(pet.UnitId);
                            cell.ElementIconImage.sprite = elSp;
                            cell.ElementIconImage.enabled = elSp != null;
                            if (cell.AttrRingImage != null) cell.AttrRingImage.enabled = elSp != null;
                        }
                        if (cell.LevelText != null)
                        {
                            cell.LevelText.text = pet.CurrentHp <= 0 ? $"lv{pet.Level}(伤)" : $"lv{pet.Level}";
                        }
                        var ribbon = gridBossRibbons != null && gi < gridBossRibbons.Length ? gridBossRibbons[gi] : null;
                        if (ribbon != null)
                        {
                            bool showRibbon = bossRibbonSprite != null && IsBossKillerPet(pet.UnitId);
                            if (showRibbon) ribbon.sprite = bossRibbonSprite;
                            ribbon.gameObject.SetActive(showRibbon);
                            if (showRibbon) ribbon.transform.SetAsLastSibling();
                        }
                    }
                    else
                    {
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(false);
                        if (cell.OrderNumberImage != null && orderSprites != null && order < orderSprites.Length && orderSprites[order] != null)
                        {
                            cell.OrderNumberImage.sprite = orderSprites[order];
                            cell.OrderNumberImage.enabled = true;
                        }
                        else if (cell.OrderNumberImage != null)
                        {
                            cell.OrderNumberImage.enabled = false;
                        }
                    }
                }
            }

            // 4. Right 4x4 candidate list (Arena Bag vs dedicated BOSS克星 Bag)
            bool bossMode = candidateTab == 1;
            bagCandidates.Clear();
            bagCandidates.AddRange(bossMode ? save.GetBossBagPets() : save.GetBagPets());
            if (candidateSortMode == 1)
                bagCandidates.Sort((a, b) => PetAssetCache.ComputeCombatPower(b).CompareTo(PetAssetCache.ComputeCombatPower(a)));
            else if (candidateSortMode == 2)
                bagCandidates.Sort((a, b) => b.Level.CompareTo(a.Level));

            int totalPages = Math.Max(1, (bagCandidates.Count + CandidatesPerPage - 1) / CandidatesPerPage);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            if (pageText != null) pageText.text = $"{currentPage + 1}/{totalPages}";

            if (candidateSlots != null)
            {
                for (int i = 0; i < candidateSlots.Length; i++)
                {
                    var s = candidateSlots[i];
                    if (s == null) continue;
                    int idx = currentPage * CandidatesPerPage + i;
                    bool hasPet = idx < bagCandidates.Count;
                    if (hasPet)
                    {
                        var pet = bagCandidates[idx];
                        if (s.AvatarImage != null)
                        {
                            var av = assetCache != null
                                ? (pet.CurrentHp <= 0 ? assetCache.GetGrayAvatar(pet.UnitId) : assetCache.GetAvatar(pet.UnitId))
                                : null;
                            s.AvatarImage.sprite = av;
                            s.AvatarImage.enabled = av != null;
                            s.AvatarImage.color = Color.white;
                        }
                        if (s.ElementIconImage != null)
                        {
                            var elSp = GetElementSprite(pet.UnitId);
                            s.ElementIconImage.sprite = elSp;
                            s.ElementIconImage.enabled = elSp != null;
                            if (s.AttrRingImage != null) s.AttrRingImage.enabled = elSp != null;
                        }
                        if (s.LevelText != null) s.LevelText.text = $"lv{pet.Level}";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(save.IsPetDeployed(pet.InstanceId, viewFid, bossTacticsMode));
                        if (s.SelectionBorder != null)
                            s.SelectionBorder.enabled = string.Equals(selectedCandidateInstanceId, pet.InstanceId, StringComparison.Ordinal);
                        if (s.VipPlaceholderObject != null) s.VipPlaceholderObject.SetActive(false);
                        if (s.Button != null) s.Button.interactable = true;
                    }
                    else
                    {
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.AttrRingImage != null) s.AttrRingImage.enabled = false;
                        if (s.ElementIconImage != null) s.ElementIconImage.enabled = false;
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(false);
                        if (s.SelectionBorder != null) s.SelectionBorder.enabled = false;
                        bool showVipPlaceholder = !bossMode && currentPage == 0 && i >= 12 && s.VipPlaceholderObject != null;
                        if (s.VipPlaceholderObject != null) s.VipPlaceholderObject.SetActive(showVipPlaceholder);
                        if (s.Button != null) s.Button.interactable = showVipPlaceholder;
                    }
                }
            }
        }

        Sprite GetElementSprite(int unitId)
        {
            if (elementIconSprites == null || elementIconSprites.Length == 0) return null;
            var tpl = PetAssetCache.GetTemplate(unitId);
            if (tpl == null) return null;
            int idx = (int)tpl.Element;
            return idx >= 0 && idx < elementIconSprites.Length ? elementIconSprites[idx] : null;
        }

        void UpdateFightPowerDisplay(int totalPower)
        {
            int clamped = Math.Max(0, totalPower);
            if (!hasPowerBaseline)
            {
                hasPowerBaseline = true;
                powerTarget = powerAnimStart = powerDisplayed = clamped;
                powerAnimElapsed = PowerAnimDuration;
                RenderBitmapNumber(powerDigitImages, powerDigitSprites, clamped, PowerDigitsStartX, PowerDigitsStartY, 0f, 34f);
                return;
            }
            if (clamped != powerTarget)
            {
                bool isUp = clamped > powerTarget;
                powerAnimStart = powerDisplayed;
                powerTarget = clamped;
                powerAnimElapsed = 0f;
                if (panelRoot != null && assetCache != null)
                {
                    powerEft ??= new FightPowerEffectPlayer(assetCache);
                    int maxSlots = powerDigitImages != null && powerDigitImages.Length > 0 ? powerDigitImages.Length : 6;
                    float width = MeasureProportionalNumberWidth(powerDigitSprites, clamped, maxSlots, 0f, 34f);
                    float anchorX = PowerDigitsStartX + width;
                    float anchorY = PowerDigitsStartY + DigitSlotHeight * 0.5f;
                    powerEft.Play(isUp, panelRoot.GetComponent<RectTransform>(), anchorX, anchorY);
                }
                return;
            }
            if (powerAnimElapsed >= PowerAnimDuration)
                RenderBitmapNumber(powerDigitImages, powerDigitSprites, powerTarget, PowerDigitsStartX, PowerDigitsStartY, 0f, 34f);
        }

        static float MeasureProportionalNumberWidth(Sprite[] digits0To9, int value, int maxSlots, float spacing, float fallbackStepX)
        {
            string s = Math.Max(0, value).ToString();
            if (s.Length > maxSlots) s = s.Substring(s.Length - maxSlots);
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                int d = s[i] - '0';
                float dw = (digits0To9 != null && d >= 0 && d < digits0To9.Length && digits0To9[d] != null)
                    ? digits0To9[d].rect.width
                    : fallbackStepX;
                w += dw + (i > 0 ? spacing : 0f);
            }
            return w;
        }

        static void RenderBitmapNumber(Image[] slots, Sprite[] digits0To9, int value,
            float startX, float startY, float spacing, float fallbackStepX)
        {
            if (slots == null || slots.Length == 0 || digits0To9 == null || digits0To9.Length < 10) return;
            string s = Math.Max(0, value).ToString();
            // Left-align value cleanly with proportional kerning so narrow '1' leaves no awkward gaps.
            if (s.Length > slots.Length)
                s = s.Substring(s.Length - slots.Length);
            float cursorX = startX;
            for (int i = 0; i < slots.Length; i++)
            {
                var img = slots[i];
                if (img == null) continue;
                if (i < s.Length)
                {
                    int d = s[i] - '0';
                    var sp = d >= 0 && d <= 9 ? digits0To9[d] : null;
                    if (sp != null)
                    {
                        img.sprite = sp;
                        img.enabled = true;
                        float dw = sp.rect.width > 0f ? sp.rect.width : fallbackStepX;
                        float dh = sp.rect.height > 0f ? sp.rect.height : DigitSlotHeight;
                        var rt = img.rectTransform;
                        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                        rt.anchoredPosition = new Vector2(cursorX, -(startY + (DigitSlotHeight - dh) * 0.5f));
                        rt.sizeDelta = new Vector2(dw, dh);
                        cursorX += dw + spacing;
                    }
                    else
                    {
                        img.enabled = false;
                    }
                }
                else
                {
                    img.enabled = false;
                }
            }
        }

        void ShowNotice(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            classicPopup ??= FindObjectOfType<OfficialClassicPopupController>(true);
            if (classicPopup != null)
                classicPopup.ShowConfirm(msg, singleButton: true);
        }
    }
}
