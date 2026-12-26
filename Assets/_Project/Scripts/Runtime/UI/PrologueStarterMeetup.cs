using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Plan A emotional-bonding sequence for Beat 1:
    /// All three classic starters jump live onto the Pet Center floor using their real 2x MSAA
    /// actions_atlas clips (idle / normal / super / hurt), perform a short personality skit,
    /// let the player click/poke each starter with banter from the other two, and celebrate
    /// the final choice while the unchosen two join LeFei as Beat 2 / Beat 3 rivals.
    /// </summary>
    public sealed class PrologueStarterMeetup : MonoBehaviour
    {
        [Serializable]
        public sealed class MeetupScriptConfig
        {
            [JsonProperty("skitLines")] public List<SkitBeat> SkitLines = new();
            [JsonProperty("pokeReactions")] public Dictionary<string, PokeReaction> PokeReactions = new();
            [JsonProperty("celebrateChosen")] public Dictionary<string, string> CelebrateChosen = new();
            [JsonProperty("celebrateRivalPractice")] public string CelebrateRivalPractice = "那我们就先跟着乐飞特训啦——待会儿切磋可别放水！";
            [JsonProperty("celebrateRivalCounter")] public string CelebrateRivalCounter = "哼，等会儿我也要亲自检验你们的默契！";
        }

        [Serializable]
        public sealed class SkitBeat
        {
            [JsonProperty("unitId")] public int UnitId;
            [JsonProperty("clip")] public string Clip = "normal";
            [JsonProperty("line")] public string Line = "";
            [JsonProperty("hurtUnitId")] public int HurtUnitId;
            [JsonProperty("hurtLine")] public string HurtLine = "";
            [JsonProperty("duration")] public float Duration = 2.4f;
        }

        [Serializable]
        public sealed class PokeReaction
        {
            [JsonProperty("lines")] public List<string> Lines = new();
            [JsonProperty("banter")] public Dictionary<string, string> Banter = new();
        }

        sealed class StageClip
        {
            public float Fps;
            public Sprite[] Frames;
            public Vector2[] Pivots;
        }

        sealed class StarterActor
        {
            public int UnitId;
            public string Name;
            public Color32 Accent;
            public RectTransform Root;
            public RectTransform SpriteRt;
            public Image SpriteImg;
            public Image ShadowImg;
            public Image RingImg;
            public RectTransform BubbleRt;
            public Image BubbleBg;
            public TextMeshProUGUI BubbleText;
            public GameObject BadgeGo;
            public TextMeshProUGUI BadgeText;
            public Image BadgeBg;
            public Dictionary<string, StageClip> Clips = new();
            public Vector2 HomePos;
            public Vector2 TargetPos;
            public Vector2 CurrentPos;
            public float Scale = 1.0f;
            public bool FacingRight;
            public string CurrentClip = "idle";
            public bool LoopClip = true;
            public float ClipTime;
            public float BubbleTimer;
            public float HopTimer;
            public bool Hovered;
            public int PokeCount;
            public Action OnOneShotDone;
        }

        readonly List<StarterActor> actors = new();
        readonly List<UnityEngine.Object> owned = new();
        RectTransform rootRt;
        TextMeshProUGUI topHintLbl;
        Button decideBtn;
        RectTransform decideBtnRt;
        Image skipSkitCatcher;
        TMP_FontAsset uiFont;
        TMP_FontAsset badgeFont;
        PetAssetCache assetCache;
        MeetupScriptConfig config;
        Action<int> onOpenCardPicker;
        Action onCelebrationDone;

        Sprite bubbleSprite;
        Sprite shadowSprite;
        Sprite badgeSprite;
        Sprite ringSprite;
        int lastInteractedId = ClassicStarterIds.XiaoBao;
        bool inSkit;
        bool skitSkipRequested;
        bool inInteractive;
        bool inCelebration;
        bool celebrationSkipRequested;
        float elapsed;
        Coroutine activePokeRoutine;

        public int LastInteractedId => lastInteractedId;

        public void Launch(
            RectTransform parentOverlay,
            PetAssetCache cache,
            TMP_FontAsset regularFont,
            MeetupScriptConfig cfg,
            Action<int> onRequestOpenPicker)
        {
            CleanupVisuals();
            assetCache = cache;
            uiFont = regularFont ?? RuntimeChineseFont.GetUiFont();
            badgeFont = RuntimeChineseFont.GetMapBadgeFont() ?? uiFont;
            config = cfg ?? BuildDefaultConfig();
            onOpenCardPicker = onRequestOpenPicker;
            lastInteractedId = ClassicStarterIds.XiaoBao;

            rootRt = CollectionAssetStore.Node(parentOverlay, "PrologueStarterMeetupStage", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            rootRt.SetAsLastSibling();

            bubbleSprite = MakeRoundedSprite(420, 120, 22f, 3f,
                new Color32(252, 250, 240, 248), new Color32(52, 74, 114, 245));
            badgeSprite = MakeRoundedSprite(88, 30, 14f, 2f,
                new Color32(255, 214, 84, 245), new Color32(138, 72, 12, 240));
            shadowSprite = MakeEllipseShadowSprite(120, 34);
            ringSprite = assetCache?.LoadExternalSprite("prologue/create_role/pedestal_ring.png");

            BuildStageActors();
            BuildChromeUi();
            StartCoroutine(RunIntroSkit());
        }

        public void SetInteractiveVisible(bool visible)
        {
            if (rootRt != null) rootRt.gameObject.SetActive(visible);
        }

        public void PlayChoiceCelebration(int chosenUnitId, Action onFinished)
        {
            onCelebrationDone = onFinished;
            if (rootRt == null)
            {
                onFinished?.Invoke();
                return;
            }
            rootRt.gameObject.SetActive(true);
            rootRt.SetAsLastSibling();
            StopAllCoroutines();
            inSkit = false;
            inInteractive = false;
            inCelebration = true;
            celebrationSkipRequested = false;
            if (decideBtn != null) decideBtn.transform.parent.gameObject.SetActive(false);
            if (topHintLbl != null) topHintLbl.transform.parent.gameObject.SetActive(false);
            foreach (var a in actors)
                if (a.BadgeGo != null) a.BadgeGo.SetActive(false);

            StartCoroutine(RunCelebrationSequence(chosenUnitId));
        }

        void BuildStageActors()
        {
            // Open Pet Center floor at crisp 1:1 native scale, clear of background incubator & pony NPC
            var specs = new (int id, string name, Vector2 pos, Color32 accent)[]
            {
                (ClassicStarterIds.XiaoBao, "小爆", new Vector2(1035f, -775f), new Color32(255, 124, 58, 255)),
                (ClassicStarterIds.XiaoKu,  "小酷", new Vector2(1205f, -670f), new Color32(72, 214, 122, 255)),
                (ClassicStarterIds.XiaoLan, "小蓝", new Vector2(1345f, -810f), new Color32(66, 186, 255, 255)),
            };

            foreach (var sp in specs)
            {
                var actor = new StarterActor
                {
                    UnitId = sp.id,
                    Name = sp.name,
                    Accent = sp.accent,
                    HomePos = sp.pos,
                    TargetPos = sp.pos,
                    CurrentPos = sp.pos + new Vector2(0f, 180f),
                    FacingRight = false,
                };
                LoadActorAtlas(actor);

                var node = new GameObject($"MeetupActor_{sp.id}", typeof(RectTransform));
                node.transform.SetParent(rootRt, false);
                var rt = (RectTransform)node.transform;
                rt.anchorMin = rt.anchorMax = Vector2.up;
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(180f, 180f);
                rt.anchoredPosition = actor.CurrentPos;
                actor.Root = rt;

                // Ground contact shadow proportioned to 1:1 sprite
                var shGo = new GameObject("Shadow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                shGo.transform.SetParent(rt, false);
                var shRt = (RectTransform)shGo.transform;
                shRt.anchorMin = shRt.anchorMax = new Vector2(0.5f, 0f);
                shRt.pivot = new Vector2(0.5f, 0.5f);
                shRt.anchoredPosition = new Vector2(0f, 4f);
                shRt.sizeDelta = new Vector2(104f, 30f);
                actor.ShadowImg = shGo.GetComponent<Image>();
                actor.ShadowImg.sprite = shadowSprite;
                actor.ShadowImg.color = new Color(0f, 0f, 0f, 0.42f);
                actor.ShadowImg.raycastTarget = false;

                // Selection / hover luminous ring
                var rgGo = new GameObject("Ring", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                rgGo.transform.SetParent(rt, false);
                var rgRt = (RectTransform)rgGo.transform;
                rgRt.anchorMin = rgRt.anchorMax = new Vector2(0.5f, 0f);
                rgRt.pivot = new Vector2(0.5f, 0.5f);
                rgRt.anchoredPosition = new Vector2(0f, 6f);
                rgRt.sizeDelta = new Vector2(154f, 46f);
                actor.RingImg = rgGo.GetComponent<Image>();
                actor.RingImg.sprite = ringSprite != null ? ringSprite : shadowSprite;
                actor.RingImg.preserveAspect = true;
                actor.RingImg.color = new Color(sp.accent.r / 255f, sp.accent.g / 255f, sp.accent.b / 255f, 0.25f);
                actor.RingImg.raycastTarget = false;

                // Animated 1:1 native-resolution pet sprite (zero upscaling blur!)
                var sprGo = new GameObject("Sprite", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                sprGo.transform.SetParent(rt, false);
                actor.SpriteRt = (RectTransform)sprGo.transform;
                actor.SpriteRt.anchorMin = actor.SpriteRt.anchorMax = new Vector2(0.5f, 0f);
                actor.SpriteRt.anchoredPosition = Vector2.zero;
                actor.SpriteImg = sprGo.GetComponent<Image>();
                actor.SpriteImg.raycastTarget = false;

                // Invisible generous clickable hit box over the starter
                var hitGo = new GameObject("HitBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                hitGo.transform.SetParent(rt, false);
                var hitRt = (RectTransform)hitGo.transform;
                hitRt.anchorMin = hitRt.anchorMax = new Vector2(0.5f, 0f);
                hitRt.pivot = new Vector2(0.5f, 0f);
                hitRt.anchoredPosition = new Vector2(0f, -8f);
                hitRt.sizeDelta = new Vector2(144f, 160f);
                var hitImg = hitGo.GetComponent<Image>();
                hitImg.color = new Color(1f, 1f, 1f, 0f);
                var hitBtn = hitGo.GetComponent<Button>();
                hitBtn.targetGraphic = hitImg;
                hitBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                var captured = actor;
                hitBtn.onClick.AddListener(() => OnActorClicked(captured));

                var trig = hitGo.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => captured.Hovered = true);
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => captured.Hovered = false);
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);

                // Clean compact name pill below feet — native Bold SSD font + crisp dark outline
                var namePillGo = new GameObject("NamePill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                namePillGo.transform.SetParent(rt, false);
                var npRt = (RectTransform)namePillGo.transform;
                npRt.anchorMin = npRt.anchorMax = new Vector2(0.5f, 0f);
                npRt.pivot = new Vector2(0.5f, 1f);
                npRt.anchoredPosition = new Vector2(0f, -8f);
                npRt.sizeDelta = new Vector2(108f, 36f);
                var npImg = namePillGo.GetComponent<Image>();
                npImg.sprite = MakeRoundedSprite(108, 36, 16f, 2.2f, new Color32(12, 24, 52, 236), sp.accent);
                npImg.raycastTarget = false;
                var npLbl = CreateLabel(npRt, "Lbl", uiFont, 24f, FontStyles.Normal, Color.white, sp.name);
                npLbl.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(npLbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.03f, 0.06f, 0.16f, 0.98f), outlineWidth: 0.16f, withShadow: true);

                // Small uncluttered "点我" badge shown ONLY before first greeting & hidden while bubbles play
                var bdGo = new GameObject("PokeBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                bdGo.transform.SetParent(rt, false);
                var bdRt = (RectTransform)bdGo.transform;
                bdRt.anchorMin = bdRt.anchorMax = new Vector2(0.5f, 0f);
                bdRt.pivot = new Vector2(0.5f, 0f);
                bdRt.anchoredPosition = new Vector2(0f, 146f);
                bdRt.sizeDelta = new Vector2(96f, 34f);
                actor.BadgeBg = bdGo.GetComponent<Image>();
                actor.BadgeBg.sprite = badgeSprite;
                actor.BadgeBg.raycastTarget = false;
                actor.BadgeText = CreateLabel(bdRt, "Lbl", uiFont, 20f, FontStyles.Normal, new Color32(64, 28, 4, 255), "点我");
                actor.BadgeText.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(actor.BadgeText, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.36f);
                actor.BadgeGo = bdGo;
                bdGo.SetActive(false);

                // Crisp single-at-a-time comic speech bubble above head
                var bGo = new GameObject("Bubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                bGo.transform.SetParent(rt, false);
                actor.BubbleRt = (RectTransform)bGo.transform;
                actor.BubbleRt.anchorMin = actor.BubbleRt.anchorMax = new Vector2(0.5f, 0f);
                actor.BubbleRt.pivot = new Vector2(0.5f, 0f);
                actor.BubbleRt.anchoredPosition = new Vector2(0f, 152f);
                actor.BubbleRt.sizeDelta = new Vector2(360f, 76f);
                actor.BubbleBg = bGo.GetComponent<Image>();
                actor.BubbleBg.sprite = bubbleSprite;
                actor.BubbleBg.raycastTarget = false;

                actor.BubbleText = CreateLabel(actor.BubbleRt, "Txt", uiFont, 23f, FontStyles.Normal, new Color32(22, 34, 62, 255), "");
                actor.BubbleText.enableWordWrapping = true;
                actor.BubbleText.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(actor.BubbleText, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.36f);
                var btRt = actor.BubbleText.rectTransform;
                btRt.offsetMin = new Vector2(20f, 10f);
                btRt.offsetMax = new Vector2(-20f, -10f);
                bGo.SetActive(false);

                ApplyActorFrame(actor);
                actors.Add(actor);
            }
        }

        void BuildChromeUi()
        {
            // Click-to-skip catcher active only during opening skit & celebration
            var catchRt = CollectionAssetStore.Node(rootRt, "SkitSkipCatcher", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            catchRt.SetAsFirstSibling();
            skipSkitCatcher = catchRt.gameObject.AddComponent<Image>();
            skipSkitCatcher.color = new Color(0f, 0f, 0f, 0f);
            var catchBtn = catchRt.gameObject.AddComponent<Button>();
            catchBtn.targetGraphic = skipSkitCatcher;
            catchBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            catchBtn.onClick.AddListener(() =>
            {
                if (inSkit) skitSkipRequested = true;
                if (inCelebration) celebrationSkipRequested = true;
            });

            // Clean, compact single-line top status capsule (native Bold SSD + crisp outline, never wraps!)
            var topBar = CollectionAssetStore.Node(rootRt, "TopGuide", 570, 22, 780, 68);
            var topImg = topBar.gameObject.AddComponent<Image>();
            topImg.sprite = MakeRoundedSprite(780, 68, 30f, 3f,
                new Color32(10, 24, 54, 238), new Color32(255, 218, 118, 240));
            topImg.raycastTarget = false;
            topHintLbl = CreateLabel(topBar, "Lbl", uiFont, 28f, FontStyles.Normal, new Color32(255, 248, 218, 255),
                "三只伙伴正在向你打招呼…（点击跳过）");
            topHintLbl.alignment = TextAlignmentOptions.Center;
            topHintLbl.enableWordWrapping = false;
            RuntimeChineseFont.ApplyCrispStyle(topHintLbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.06f, 0.16f, 0.98f), outlineWidth: 0.15f, withShadow: true);

            // Prominent, generous bottom CTA dock (razor-sharp native Bold SSD text!)
            var dock = CollectionAssetStore.Node(rootRt, "BottomMeetupDock", 495, 950, 930, 132);
            var dockImg = dock.gameObject.AddComponent<Image>();
            dockImg.sprite = MakeRoundedSprite(930, 132, 36f, 3.5f,
                new Color32(10, 24, 56, 242), new Color32(255, 216, 114, 248));
            dockImg.raycastTarget = false;

            var subTitle = CreateLabel(dock, "SubTitle", uiFont, 27f, FontStyles.Normal, Color.white,
                "点击小爆、小酷、小蓝和它们打招呼");
            subTitle.alignment = TextAlignmentOptions.MidlineLeft;
            subTitle.enableWordWrapping = false;
            subTitle.rectTransform.offsetMin = new Vector2(42f, 58f);
            subTitle.rectTransform.offsetMax = new Vector2(-370f, -14f);
            RuntimeChineseFont.ApplyCrispStyle(subTitle, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.06f, 0.16f, 0.98f), outlineWidth: 0.14f, withShadow: true);

            var subDesc = CreateLabel(dock, "SubDesc", uiFont, 22f, FontStyles.Normal, new Color32(182, 220, 255, 255),
                "想好了随时点右侧按钮正式挑选伙伴");
            subDesc.alignment = TextAlignmentOptions.MidlineLeft;
            subDesc.enableWordWrapping = false;
            subDesc.rectTransform.offsetMin = new Vector2(42f, 16f);
            subDesc.rectTransform.offsetMax = new Vector2(-370f, -66f);
            RuntimeChineseFont.ApplyCrispStyle(subDesc, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.06f, 0.16f, 0.92f), outlineWidth: 0.12f, withShadow: false);

            decideBtnRt = CollectionAssetStore.Node(dock, "DecideBtn", 0, 0, 326, 86);
            decideBtnRt.pivot = new Vector2(0.5f, 0.5f);
            decideBtnRt.anchoredPosition = new Vector2(734f, -66f);
            var dImg = decideBtnRt.gameObject.AddComponent<Image>();
            dImg.sprite = MakeRoundedSprite(326, 86, 28f, 3.5f,
                new Color32(236, 124, 22, 255), new Color32(255, 236, 148, 255));
            decideBtn = decideBtnRt.gameObject.AddComponent<Button>();
            decideBtn.targetGraphic = dImg;
            decideBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            var dLbl = CreateLabel(decideBtnRt, "Lbl", badgeFont, 36f, FontStyles.Normal, Color.white, "正式挑选伙伴");
            dLbl.alignment = TextAlignmentOptions.Center;
            dLbl.enableVertexGradient = true;
            dLbl.colorGradient = new VertexGradient(Color.white, Color.white, new Color(1f, 0.94f, 0.68f, 1f), new Color(1f, 0.94f, 0.68f, 1f));
            RuntimeChineseFont.ApplyCrispStyle(dLbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.28f, 0.08f, 0.02f, 0.98f), outlineWidth: 0.18f, withShadow: true);
            OfficialUiHoverManager.AttachJuicyButton(decideBtn, 1.07f, 0.95f, 1.5f, null, centerPivot: true, brightOnHover: true, preserveAspect: false);
            decideBtn.onClick.AddListener(() => onOpenCardPicker?.Invoke(lastInteractedId));

            dock.gameObject.SetActive(false);
        }

        IEnumerator RunIntroSkit()
        {
            inSkit = true;
            skitSkipRequested = false;

            // Staggered bouncy drop-in onto Pet Center floor
            for (int i = 0; i < actors.Count; i++)
            {
                actors[i].CurrentPos = actors[i].HomePos + new Vector2(0f, 190f);
                actors[i].TargetPos = actors[i].HomePos;
                actors[i].HopTimer = 0.34f;
                yield return WaitSkippable(0.14f);
            }
            yield return WaitSkippable(0.45f);

            var beats = config?.SkitLines;
            if (beats != null)
            {
                foreach (var b in beats)
                {
                    if (skitSkipRequested) break;
                    HideAllBubbles();
                    var main = FindActor(b.UnitId);
                    var victim = b.HurtUnitId > 0 ? FindActor(b.HurtUnitId) : null;

                    if (main != null)
                    {
                        main.FacingRight = victim != null && victim.HomePos.x > main.HomePos.x;
                        main.TargetPos = main.HomePos + new Vector2(-22f, -8f);
                        main.HopTimer = 0.28f;
                        PlayClip(main, string.IsNullOrEmpty(b.Clip) ? "normal" : b.Clip, loop: false);
                        ShowSingleBubble(main, b.Line, 2.2f);
                    }

                    if (victim != null)
                    {
                        yield return WaitSkippable(0.65f);
                        if (skitSkipRequested) break;
                        victim.FacingRight = main != null && main.HomePos.x > victim.HomePos.x;
                        PlayClip(victim, "hurt", loop: false);
                        yield return WaitSkippable(1.15f);
                        if (skitSkipRequested) break;
                        // Clean sequential handoff: hide attacker bubble + brief pause before victim replies!
                        HideAllBubbles();
                        yield return WaitSkippable(0.28f);
                        if (skitSkipRequested) break;
                        if (!string.IsNullOrEmpty(b.HurtLine))
                        {
                            ShowSingleBubble(victim, b.HurtLine, 1.85f);
                            yield return WaitSkippable(1.85f);
                        }
                    }
                    else
                    {
                        yield return WaitSkippable(Mathf.Max(1.6f, b.Duration));
                    }

                    HideAllBubbles();
                    if (main != null)
                    {
                        main.TargetPos = main.HomePos;
                        main.FacingRight = false;
                    }
                    if (victim != null) victim.FacingRight = false;
                    yield return WaitSkippable(0.32f);
                }
            }

            EnterInteractivePhase();
        }

        void EnterInteractivePhase()
        {
            inSkit = false;
            inInteractive = true;
            if (skipSkitCatcher != null) skipSkitCatcher.raycastTarget = false;
            HideAllBubbles();

            foreach (var a in actors)
            {
                a.TargetPos = a.HomePos;
                a.FacingRight = false;
                PlayClip(a, "idle", loop: true);
            }

            RefreshBadgesVisible(true);
            if (decideBtn != null) decideBtn.transform.parent.gameObject.SetActive(true);
            RefreshInteractiveHint();
        }

        void OnActorClicked(StarterActor clicked)
        {
            if (inSkit)
            {
                skitSkipRequested = true;
                return;
            }
            if (!inInteractive || clicked == null) return;

            if (activePokeRoutine != null)
            {
                StopCoroutine(activePokeRoutine);
                activePokeRoutine = null;
            }

            lastInteractedId = clicked.UnitId;
            clicked.PokeCount++;
            RefreshInteractiveHint();
            activePokeRoutine = StartCoroutine(RunPokeConversation(clicked));
        }

        IEnumerator RunPokeConversation(StarterActor clicked)
        {
            // Hide all floating badges & old bubbles so the active interaction has zero clutter!
            HideAllBubbles();
            RefreshBadgesVisible(false);

            foreach (var a in actors)
            {
                a.FacingRight = false;
                a.TargetPos = a == clicked ? a.HomePos + new Vector2(-36f, -12f) : a.HomePos;
            }

            clicked.HopTimer = 0.32f;
            string clip = (clicked.PokeCount % 2 == 1) ? "normal" : "super";
            PlayClip(clicked, clip, loop: false);

            string key = clicked.UnitId.ToString();
            PokeReaction react = null;
            config?.PokeReactions?.TryGetValue(key, out react);
            string mainLine = react != null && react.Lines != null && react.Lines.Count > 0
                ? react.Lines[(clicked.PokeCount - 1) % react.Lines.Count]
                : $"我是{clicked.Name}，请多多指教！";

            // Beat 1: Only the clicked starter speaks (generous comfortable reading window)
            ShowSingleBubble(clicked, mainLine, 2.3f);
            yield return new WaitForSecondsRealtime(2.05f);

            // Clean buffer pause before ONE companion chimes in (no chaotic 3-bubble stack!)
            HideAllBubbles();
            yield return new WaitForSecondsRealtime(0.32f);

            if (inInteractive && react?.Banter != null)
            {
                var others = new List<StarterActor>();
                foreach (var o in actors)
                    if (o != clicked && react.Banter.ContainsKey(o.UnitId.ToString()))
                        others.Add(o);

                if (others.Count > 0)
                {
                    var speaker = others[(clicked.PokeCount - 1) % others.Count];
                    string banterLine = react.Banter[speaker.UnitId.ToString()];
                    if (!string.IsNullOrEmpty(banterLine))
                    {
                        speaker.HopTimer = 0.22f;
                        ShowSingleBubble(speaker, banterLine, 1.9f);
                        yield return new WaitForSecondsRealtime(1.85f);
                    }
                }
            }

            HideAllBubbles();
            yield return new WaitForSecondsRealtime(0.18f);
            if (inInteractive) RefreshBadgesVisible(true);
            activePokeRoutine = null;
        }

        IEnumerator RunCelebrationSequence(int chosenUnitId)
        {
            if (skipSkitCatcher != null) skipSkitCatcher.raycastTarget = true;
            HideAllBubbles();

            var chosen = FindActor(chosenUnitId);
            var (practiceId, counterId) = BattleSaveBridge.GetPrologueMatchup(chosenUnitId);
            var practiceActor = FindActor(practiceId);
            var counterActor = FindActor(counterId);

            // Chosen starter rushes happily to the player's side and celebrates with its real super clip!
            if (chosen != null)
            {
                chosen.FacingRight = false;
                chosen.TargetPos = new Vector2(1010f, -758f);
                chosen.HopTimer = 0.40f;
                PlayClip(chosen, "super", loop: false);
                string chosenLine = "太好啦！从今天起，我们就是最好的搭档！";
                if (config?.CelebrateChosen != null && config.CelebrateChosen.TryGetValue(chosenUnitId.ToString(), out var cfgLine) && !string.IsNullOrEmpty(cfgLine))
                    chosenLine = cfgLine;
                ShowSingleBubble(chosen, chosenLine, 2.2f);
            }

            // Unchosen two hop over toward LeFei's side as friendly rivals for Beat 2 & Beat 3!
            if (practiceActor != null)
            {
                practiceActor.FacingRight = true;
                practiceActor.TargetPos = new Vector2(735f, -665f);
                practiceActor.HopTimer = 0.34f;
                PlayClip(practiceActor, "idle", loop: true);
            }
            if (counterActor != null)
            {
                counterActor.FacingRight = true;
                counterActor.TargetPos = new Vector2(842f, -618f);
                counterActor.HopTimer = 0.34f;
                PlayClip(counterActor, "idle", loop: true);
            }

            yield return WaitCelebration(1.85f);
            HideAllBubbles();
            yield return WaitCelebration(0.28f);

            if (!celebrationSkipRequested && practiceActor != null)
            {
                PlayClip(practiceActor, "normal", loop: false);
                ShowSingleBubble(practiceActor, config?.CelebrateRivalPractice ?? "那我们就先跟着乐飞特训啦——待会儿切磋可别放水！", 2.0f);
                yield return WaitCelebration(1.85f);
                HideAllBubbles();
                yield return WaitCelebration(0.25f);
            }

            if (!celebrationSkipRequested && counterActor != null)
            {
                ShowSingleBubble(counterActor, config?.CelebrateRivalCounter ?? "哼，等会儿我也要亲自检验你们的默契！", 1.85f);
                yield return WaitCelebration(1.70f);
                HideAllBubbles();
            }

            // Gentle fade out into Beat 2
            var cg = rootRt.gameObject.GetComponent<CanvasGroup>();
            if (cg == null) cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
            {
                cg.alpha = 1f - Mathf.Clamp01(t / 0.35f);
                yield return null;
            }

            inCelebration = false;
            var cb = onCelebrationDone;
            onCelebrationDone = null;
            CleanupVisuals();
            cb?.Invoke();
        }

        IEnumerator WaitSkippable(float sec)
        {
            float t = 0f;
            while (t < sec && !skitSkipRequested)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        IEnumerator WaitCelebration(float sec)
        {
            float t = 0f;
            while (t < sec && !celebrationSkipRequested)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        void RefreshInteractiveHint()
        {
            if (topHintLbl == null) return;
            int greeted = 0;
            foreach (var a in actors) if (a.PokeCount > 0) greeted++;
            topHintLbl.text = greeted < 3
                ? $"点击三只精灵打招呼（已认识 {greeted} / 3）"
                : "三只伙伴都认识完啦！快去正式挑选吧（3 / 3）";
        }

        void RefreshBadgesVisible(bool show)
        {
            foreach (var a in actors)
            {
                if (a.BadgeGo == null) continue;
                // Only show the small "点我" prompt on starters not yet greeted (zero clutter!)
                a.BadgeGo.SetActive(show && a.PokeCount == 0);
            }
        }

        void Update()
        {
            if (rootRt == null || !rootRt.gameObject.activeInHierarchy) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            // Gentle breathing pulse on CTA button once player has greeted >= 1 starter
            if (inInteractive && decideBtnRt != null)
            {
                bool anyGreeted = false;
                foreach (var a in actors) if (a.PokeCount > 0) anyGreeted = true;
                float pulse = anyGreeted ? (1f + 0.045f * Mathf.Sin(elapsed * 4.2f)) : 1f;
                decideBtnRt.localScale = Vector3.Lerp(decideBtnRt.localScale, Vector3.one * pulse, Mathf.Clamp01(dt * 10f));
            }

            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                a.CurrentPos = Vector2.Lerp(a.CurrentPos, a.TargetPos, Mathf.Clamp01(dt * 8.5f));
                float hopY = 0f;
                if (a.HopTimer > 0f)
                {
                    a.HopTimer = Mathf.Max(0f, a.HopTimer - dt);
                    hopY = Mathf.Sin((1f - a.HopTimer / 0.34f) * Mathf.PI) * 34f;
                }
                a.Root.anchoredPosition = a.CurrentPos + new Vector2(0f, hopY);

                // Ground ring highlight on hover or last-interacted
                if (a.RingImg != null)
                {
                    bool lit = inInteractive && (a.Hovered || a.UnitId == lastInteractedId && a.PokeCount > 0);
                    float targetA = lit ? (0.72f + 0.18f * Mathf.Sin(elapsed * 4.5f + i)) : 0.24f;
                    var rc = a.RingImg.color;
                    rc.a = Mathf.Lerp(rc.a, targetA, Mathf.Clamp01(dt * 10f));
                    a.RingImg.color = rc;
                }

                // Float poke badge gently
                if (a.BadgeGo != null && a.BadgeGo.activeSelf)
                {
                    var brt = (RectTransform)a.BadgeGo.transform;
                    brt.anchoredPosition = new Vector2(0f, 148f + Mathf.Sin(elapsed * 3.4f + i * 1.4f) * 5f);
                }

                // Bubble timer
                if (a.BubbleTimer > 0f)
                {
                    a.BubbleTimer -= dt;
                    if (a.BubbleTimer <= 0f) HideBubble(a);
                }

                // Advance real 2x MSAA actions_atlas clip
                if (a.Clips.TryGetValue(a.CurrentClip, out var clip) && clip.Frames.Length > 0)
                {
                    a.ClipTime += dt * clip.Fps;
                    int idx = Mathf.FloorToInt(a.ClipTime);
                    if (idx >= clip.Frames.Length)
                    {
                        if (a.LoopClip)
                        {
                            a.ClipTime %= clip.Frames.Length;
                        }
                        else
                        {
                            a.CurrentClip = "idle";
                            a.LoopClip = true;
                            a.ClipTime = 0f;
                            var cb = a.OnOneShotDone;
                            a.OnOneShotDone = null;
                            cb?.Invoke();
                        }
                    }
                    ApplyActorFrame(a);
                }
            }
        }

        void PlayClip(StarterActor a, string clipName, bool loop)
        {
            if (a == null) return;
            if (!a.Clips.ContainsKey(clipName)) clipName = "idle";
            a.CurrentClip = clipName;
            a.LoopClip = loop;
            a.ClipTime = 0f;
            ApplyActorFrame(a);
        }

        void ApplyActorFrame(StarterActor a)
        {
            if (a.SpriteImg == null || !a.Clips.TryGetValue(a.CurrentClip, out var clip) || clip.Frames.Length == 0)
                return;
            int idx = Mathf.Clamp(Mathf.FloorToInt(a.ClipTime), 0, clip.Frames.Length - 1);
            var sp = clip.Frames[idx];
            var pv = clip.Pivots[idx];
            a.SpriteImg.sprite = sp;
            a.SpriteRt.pivot = pv;
            a.SpriteRt.sizeDelta = sp.rect.size * a.Scale;
            float sx = a.FacingRight ? 1f : -1f;
            float hoverBoost = a.Hovered && inInteractive ? 1.06f : 1f;
            a.SpriteRt.localScale = new Vector3(sx * hoverBoost, hoverBoost, 1f);
        }

        void HideAllBubbles()
        {
            foreach (var a in actors) HideBubble(a);
        }

        void ShowSingleBubble(StarterActor a, string text, float duration)
        {
            HideAllBubbles();
            if (a == null || a.BubbleRt == null || string.IsNullOrEmpty(text)) return;
            a.BubbleText.text = text;
            int len = text.Length;
            float w = Mathf.Clamp(len * 22f + 60f, 200f, 380f);
            float h = len > 15 ? 92f : 62f;
            a.BubbleRt.sizeDelta = new Vector2(w, h);
            a.BubbleRt.anchoredPosition = new Vector2(0f, 152f);
            a.BubbleRt.gameObject.SetActive(true);
            a.BubbleRt.SetAsLastSibling();
            a.Root.SetAsLastSibling();
            a.BubbleTimer = duration;
        }

        static void HideBubble(StarterActor a)
        {
            if (a?.BubbleRt != null) a.BubbleRt.gameObject.SetActive(false);
            if (a != null) a.BubbleTimer = 0f;
        }

        StarterActor FindActor(int unitId)
        {
            foreach (var a in actors)
                if (a.UnitId == unitId) return a;
            return null;
        }

        void LoadActorAtlas(StarterActor actor)
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string unitDir = Path.Combine(baseDir, "units", actor.UnitId.ToString());
            string jsonPath = Path.Combine(unitDir, "actions_atlas.json");
            if (!File.Exists(jsonPath)) return;

            var data = AtlasReader.ParseAtlas(File.ReadAllText(jsonPath));
            string imgPath = Path.Combine(unitDir, data.Image);
            if (!File.Exists(imgPath)) return;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(imgPath), false))
            {
                Destroy(tex);
                return;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply(false, true);
            owned.Add(tex);

            foreach (var pair in data.Clips)
            {
                int count = pair.Value.Frames.Count;
                var frames = new Sprite[count];
                var pivots = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    var f = pair.Value.Frames[i];
                    var pv = new Vector2(f.PivotX, f.PivotY);
                    var sp = Sprite.Create(tex, new Rect(f.X, f.Y, f.W, f.H), pv, 100f);
                    owned.Add(sp);
                    frames[i] = sp;
                    pivots[i] = pv;
                }
                float rawFps = pair.Value.Timing.Fps > 0 ? pair.Value.Timing.Fps : 18f;
                // Calm natural breathing speed for idle (~8.5fps instead of frantic 18fps!)
                float clipFps = string.Equals(pair.Key, "idle", StringComparison.OrdinalIgnoreCase)
                    ? Mathf.Clamp(rawFps * 0.45f, 7.5f, 9.0f)
                    : Mathf.Clamp(rawFps * 0.85f, 11f, 15.5f);
                actor.Clips[pair.Key] = new StageClip
                {
                    Fps = clipFps,
                    Frames = frames,
                    Pivots = pivots
                };
            }
        }

        static TextMeshProUGUI CreateLabel(RectTransform parent, string name, TMP_FontAsset font, float size,
            FontStyles style, Color color, string text)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var lbl = go.GetComponent<TextMeshProUGUI>();
            if (font != null) lbl.font = font;
            lbl.fontSize = size;
            lbl.fontStyle = style;
            lbl.color = color;
            lbl.text = text;
            lbl.raycastTarget = false;
            return lbl;
        }

        Sprite MakeRoundedSprite(int w, int h, float radius, float border, Color32 fill, Color32 borderCol)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[w * h];
            float halfW = w * 0.5f, halfH = h * 0.5f;
            float rx = halfW - radius, ry = halfH - radius;
            Color32 clear = new Color32(0, 0, 0, 0);

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y + 0.5f - halfH) - ry;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - halfW) - rx;
                    float dist = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f))
                        + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
                    int idx = y * w + x;
                    if (dist > 0.7f) pixels[idx] = clear;
                    else if (dist > -border)
                    {
                        float aa = Mathf.Clamp01(0.7f - dist);
                        pixels[idx] = new Color32(borderCol.r, borderCol.g, borderCol.b, (byte)(borderCol.a * aa));
                    }
                    else pixels[idx] = fill;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            owned.Add(tex);
            owned.Add(sp);
            return sp;
        }

        Sprite MakeEllipseShadowSprite(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[w * h];
            float cx = w * 0.5f, cy = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f - cy) / cy;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f - cx) / cx;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            owned.Add(tex);
            owned.Add(sp);
            return sp;
        }

        public static MeetupScriptConfig BuildDefaultConfig() => new()
        {
            SkitLines = new List<SkitBeat>
            {
                new()
                {
                    UnitId = ClassicStarterIds.XiaoBao, Clip = "normal",
                    Line = "哇！新奥奇！看我帅不帅——热爪出击！",
                    HurtUnitId = ClassicStarterIds.XiaoKu,
                    HurtLine = "喂！差点烧到我新理的叶子了！",
                    Duration = 2.5f
                },
                new()
                {
                    UnitId = ClassicStarterIds.XiaoKu, Clip = "normal",
                    Line = "真是毛毛躁躁的…先冷静一下！",
                    HurtUnitId = ClassicStarterIds.XiaoBao,
                    HurtLine = "哎哟！失手了失手了嘛…",
                    Duration = 2.3f
                },
                new()
                {
                    UnitId = ClassicStarterIds.XiaoLan, Clip = "normal",
                    Line = "咻咻～别吵啦！新奥奇别怕，我最靠谱啦！",
                    Duration = 2.3f
                }
            },
            PokeReactions = new Dictionary<string, PokeReaction>
            {
                ["1"] = new()
                {
                    Lines = new List<string>
                    {
                        "嘿嘿！选我的话，以后谁敢欺负你我第一个冲！",
                        "再戳我尾巴就要喷火啦——好吧，给你看我的超杀！"
                    },
                    Banter = new Dictionary<string, string>
                    {
                        ["4"] = "（小声）学院屋顶迟早被他点着…",
                        ["7"] = "我也能保护你哦！"
                    }
                },
                ["4"] = new()
                {
                    Lines = new List<string>
                    {
                        "哼…眼光还算不错。既然你主动过来，我就勉强罩着你吧。",
                        "别、别一直盯着我看！要看就看我的绝招！"
                    },
                    Banter = new Dictionary<string, string>
                    {
                        ["1"] = "喂！这家伙明明尾巴都在摇了！",
                        ["7"] = "小酷又嘴硬啦～"
                    }
                },
                ["7"] = new()
                {
                    Lines = new List<string>
                    {
                        "咻咻～跟你在一起一定超好玩！水弹随时待命！",
                        "嘿嘿好痒呀～再来欣赏一次我的水花特技吧！"
                    },
                    Banter = new Dictionary<string, string>
                    {
                        ["1"] = "别光看水泡呀，火球更帅好不好！",
                        ["4"] = "…确实比某只火龙省心。"
                    }
                }
            },
            CelebrateChosen = new Dictionary<string, string>
            {
                ["1"] = "太棒啦！燃起来了！从今天起我们就是最强搭档！",
                ["4"] = "哼，既然你选了我，就绝对不会让你失望的！",
                ["7"] = "耶！就知道你会选我～我们一起去冒险吧！"
            }
        };

        public void CleanupVisuals()
        {
            StopAllCoroutines();
            inSkit = false;
            inInteractive = false;
            inCelebration = false;
            actors.Clear();
            if (rootRt != null)
            {
                Destroy(rootRt.gameObject);
                rootRt = null;
            }
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Destroy(owned[i]);
            owned.Clear();
        }

        void OnDestroy() => CleanupVisuals();
    }
}
