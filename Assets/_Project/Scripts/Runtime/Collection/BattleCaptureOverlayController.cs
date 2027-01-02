using System;
using System.Collections;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.Collection
{
    public sealed class BattleCaptureOverlayController : MonoBehaviour
    {
        static CollectionLayoutFile layout;
        static CollectionBoundSprite[] sprites;
        static PetCollectionCatalog catalog;
        static WildEncounterCatalog wild;

        internal static void Configure(CollectionLayoutFile file, CollectionBoundSprite[] bound,
            PetCollectionCatalog collection, WildEncounterCatalog encounters)
        {
            layout = file;
            sprites = Array.FindAll(bound ?? Array.Empty<CollectionBoundSprite>(), item =>
                item.Key != null && (item.Key.StartsWith("catch_", StringComparison.Ordinal)
                || item.Key.StartsWith("ball_", StringComparison.Ordinal) || item.Key == "official_tip_box"));
            catalog = collection;
            wild = encounters;
        }

        const float StripWidth = 1664, StripHeight = 332, Margin = 20;
        const float StripBottomY = StageHeight - StripHeight - Margin;
        Image selectionFrame;
        Sprite idleCard, selectedCard;
        (Button button, Image icon, Text name, Text count)[] cards;
        (Text name, Text value)[] bonuses;
        Button throwButton;
        Text prompt, chance, throwLabel;

        CollectionAssetStore store;
        BattleTransitionRequest request;
        BattleCaptureSummary performance;
        WildEncounterEntry encounter;
        CaptureBallDef selected;
        CaptureAttemptResult attempt;
        RectTransform root, core, strip, anchor;
        Action<float> onTargetFade;
        Action onAbandonToSettlement;
        Vector2 home;
        uint seed;
        bool busy, picked, leaving;
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        static Color Gold => Hex(0xffdf78);

        internal static void Show(BattleTransitionRequest request, BattleCaptureSummary summary, Vector2 feet,
            Action<float> onTargetFade = null, Action onAbandonToSettlement = null)
        {
            var go = new GameObject("BattleCapture", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1120);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var overlay = go.AddComponent<BattleCaptureOverlayController>();
            overlay.onTargetFade = onTargetFade;
            overlay.onAbandonToSettlement = onAbandonToSettlement;
            overlay.Open(request, summary, feet);
        }

        void Open(BattleTransitionRequest transition, BattleCaptureSummary summary, Vector2 feet)
        {
            if (layout == null || catalog == null || wild == null)
            {
                string cfgDir = Path.Combine(Application.dataPath, "_Project", "Configs");
                layout ??= JsonConvert.DeserializeObject<CollectionLayoutFile>(File.ReadAllText(Path.Combine(cfgDir, "pet-collection-v1-layout.json")));
                catalog ??= CollectionService.ParseCatalog(File.ReadAllText(Path.Combine(cfgDir, "pet-collection-catalog.json")));
                wild ??= CollectionService.ParseWildHabitats(File.ReadAllText(Path.Combine(cfgDir, "wild-encounters.json")));
            }
            request = transition;
            performance = summary;
            home = feet;
            seed = request.Seed;
            encounter = request.ChallengeId == TrainerTrial.CaptureBattle
                ? TrainerTrial.Spark : wild.Habitats.Find(h => h.Id == request.WildHabitatId)
                .Encounters.Find(e => e.Id == request.WildEncounterId);
            store = new CollectionAssetStore(layout, gameObject.AddComponent<PetAssetCache>(), sprites);
            root = Node(transform, "FlashStage_1920x1120", 0, 0, 1920, 1120);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            var frame = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            store.PlaceBox(frame, "InputShield", 0, 0, 1920, 1120, Color.clear, true);
            core = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            anchor = Node(core, "Target", 0, 0, 0, 0);
            if (onTargetFade == null)
            {
                var portrait = store.PlacePortraitFit(anchor, encounter.UnitId, 0, 0, 238, 198, true);
                portrait.rectTransform.pivot = new Vector2(.5f, 0f);
                portrait.rectTransform.anchoredPosition = Vector2.zero;
                portrait.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                onTargetFade = alpha => portrait.color = new Color(1, 1, 1, alpha);
            }
            string equipped = request.ChallengeId == TrainerTrial.CaptureBattle ? TrainerTrial.Equipped(Save) : null;
            selected = catalog.Balls.Find(b => b.ItemId == equipped)
                ?? catalog.Balls.Find(b => Save.GetItemCount(b.ItemId) > 0);
            BuildSelection(frame);
            Canvas.ForceUpdateCanvases();
            Choose();
        }

        void LateUpdate()
        {
            if (!anchor) return;
            var camera = Camera.main;
            if (camera)
            {
                var screen = camera.WorldToScreenPoint(home);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var point);
                anchor.anchoredPosition = point + new Vector2(960, -560);
            }
            if (!strip || !strip.gameObject.activeSelf) return;
            float y = -anchor.anchoredPosition.y > StripBottomY - Margin ? Margin : StripBottomY;
            selectionFrame.rectTransform.anchoredPosition = strip.anchoredPosition =
                new Vector2((StageWidth - StripWidth) / 2, -y);
        }

        void BuildSelection(RectTransform frame)
        {
            const string folder = "ui/collection/capture/";
            selectionFrame = store.PlaceExternalSpriteAt(frame, "CatchPanel", folder + "frame.png",
                0, 0, StripWidth, StripHeight);
            Color ink = Hex(0x743300);
            if (!selectionFrame)
            {
                // Older external packs still have the bundled Flash tip and pickup sprites.
                selectionFrame = store.PlaceSlicedSpriteAt(frame, "official_tip_box", 0, 0, StripWidth, StripHeight);
                ink = Gold;
            }
            strip = Node(core, "BallSelection", 0, 0, StripWidth, StripHeight);
            string target = request.WildLevel > 0 ? $"{encounter.Name}  Lv.{request.WildLevel}" : encounter.Name;
            Caption(strip, target, 42, 17, 370, 50, 31, ink);
            prompt = Caption(strip, "", 450, 17, 764, 50, 30, ink);
            Caption(strip, "捕捉成功率", 1262, 17, 340, 50, 30, ink);
            chance = Caption(strip, "", 1262, 86, 340, 72, 54, Gold);

            idleCard = store.LoadExternalMapBg(folder + "idle.png");
            selectedCard = store.LoadExternalMapBg(folder + "selected.png");
            if (idleCard && selectedCard) store.Register("capture_idle", idleCard);
            else idleCard = selectedCard = null;
            cards = new (Button, Image, Text, Text)[catalog.Balls.Count];
            for (int i = 0; i < cards.Length; i++)
            {
                var ball = catalog.Balls[i];
                int x = 448 + i * 196;
                var card = idleCard
                    ? store.PlaceSpriteAt(strip, "capture_idle", x, 89, 180, 216)
                    : store.PlaceSlicedSpriteAt(strip, "catch_card", x, 89, 180, 216);
                card.name = ball.ItemId;
                var button = store.BindClick(card, () =>
                {
                    if (selected == ball) return;
                    selected = ball;
                    Choose();
                });
                var icon = store.PlaceSpriteAt(card.transform, ball.IconKey, 34, 12, 112, 104);
                var name = Caption(card.transform, ball.Name, 4, 115, 172, 38, 23, Color.white);
                var count = Caption(card.transform, "", 8, 162, 164, 46, 30, Gold);
                cards[i] = (button, icon, name, count);
            }

            var orange = store.LoadExternalMapBg("ui/battle/settlement/settlement_btn_plate.png");
            store.RegisterSliced("capture_blue", store.GetSprite("catch_btn_pickall"), new Vector4(35, 0, 35, 0));
            store.RegisterSliced("capture_throw", orange, new Vector4(80, 0, 80, 0));
            var action = store.PlaceSlicedSpriteAt(strip, orange ? "capture_throw" : "capture_blue", 1276, 156, 312, 86);
            action.pixelsPerUnitMultiplier = action.sprite.rect.height / 86;
            throwButton = store.BindClick(action, Throw);
            throwLabel = Caption(action.transform, "", 16, 0, 280, 84, 30, Hex(0xfff4cf),
                outline: orange ? Hex(0x8a2305) : Hex(0x153861));
            var abandon = store.PlaceSlicedSpriteAt(strip, "capture_blue", 1306, 246, 252, 60);
            abandon.pixelsPerUnitMultiplier = abandon.sprite.rect.height / 60;
            store.BindClick(abandon, AbandonToSettlement);
            Caption(abandon.transform, "放弃捕捉并结算", 8, 0, 236, 60, 24, Hex(0x153861));
        }

        Text Caption(Transform parent, string text, float x, float y, float w, float h, int size,
            Color color, TextAnchor align = TextAnchor.MiddleCenter, Color? outline = null)
        {
            var label = store.Label(parent, text, x, y, w, h, size, color, align, true, outline);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = size;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        void Choose(string notice = "")
        {
            // Never spend a different ball automatically when the previous stack runs out.
            if (selected != null && Save.GetItemCount(selected.ItemId) <= 0) selected = null;
            bool any = false;
            for (int i = 0; i < cards.Length; i++)
            {
                var ball = catalog.Balls[i];
                var card = cards[i];
                int count = Save.GetItemCount(ball.ItemId);
                bool active = ball == selected;
                any |= count > 0;
                card.button.interactable = count > 0;
                card.icon.color = count > 0 ? Color.white : Hex(0x828282);
                if (idleCard) card.button.image.sprite = active ? selectedCard : idleCard;
                else card.button.image.color = active ? Color.white : Hex(0xa5bed4);
                bool light = active || !idleCard;
                card.name.color = light ? Hex(0x153861) : count > 0 ? Color.white : Hex(0xa4adba);
                card.count.color = light ? Hex(0x743300) : count > 0 ? Gold : Hex(0xa4adba);
                card.count.text = "×" + count;
            }

            prompt.text = notice.Length > 0 ? notice : any ? "选择精灵球" : "精灵球已用完";
            throwButton.interactable = selected != null;
            throwLabel.text = selected != null ? "投掷 " + selected.Name : any ? "请重新选球" : "精灵球不足";
            var rates = CollectionService.ComputeCaptureBreakdown(encounter, performance, selected ?? catalog.Balls[0], save: Save);
            chance.text = selected != null ? $"{rates.FinalChancePct}%" : "—";
            ShowBonuses(rates);
            selectionFrame.gameObject.SetActive(true);
            strip.gameObject.SetActive(true);
            LateUpdate();
        }

        void ShowBonuses(CaptureRateBreakdown rates)
        {
            bonuses ??= new (Text, Text)[rates.Lines.Count];
            for (int i = 0; i < rates.Lines.Count; i++)
            {
                var line = rates.Lines[i];
                bool ball = line.Label.StartsWith("精灵球加成", StringComparison.Ordinal);
                bool guaranteed = rates.IsGuaranteed && (ball || line.Label == "序章必中保底");
                bool muted = !line.Triggered && !ball;
                int y = 93 + i * 42;
                ref var row = ref bonuses[i];
                row.name ??= Caption(strip, "", 60, y, 245, 42, 26, Color.white, TextAnchor.MiddleLeft);
                row.value ??= Caption(strip, "", 307, y, 104, 42, 26, Gold, TextAnchor.MiddleRight);
                row.name.text = ball ? "精灵球加成" : line.Label;
                row.name.color = muted ? Hex(0xa5b5cc) : Color.white;
                row.value.color = muted ? Hex(0xa5b5cc) : i == 0 || ball || guaranteed ? Gold : Hex(0x87f6aa);
                row.value.text = ball && selected == null ? "—" : guaranteed ? "必定成功" : muted ? "未触发" :
                    (i == 0 ? "" : "+") + line.DeltaPct + "%";
            }
        }

        void Throw()
        {
            if (busy || leaving || selected == null) return;
            attempt = CollectionService.TryCaptureWildPet(Save, encounter, performance, selected,
                unchecked(seed += 0x9e3779b9u), pityShardsRequired: wild.PityShardsRequired,
                deferPickup: true, wildLevel: request.WildLevel);
            if (!attempt.BallConsumed) { Choose(attempt.Message); return; }
            busy = true;
            selectionFrame.gameObject.SetActive(false);
            strip.gameObject.SetActive(false);
            Flow.SaveActive();
            StartCoroutine(Play());
        }

        IEnumerator Play()
        {
            string key = attempt.Success ? "succ" : "fail";
            Clip clip;
            try
            {
                clip = store.LoadClip("catch_fx", key);
            }
            catch (Exception error)
            {
                // An incomplete external pack must never strand a paid throw.
                Debug.LogException(error);
                busy = false;
                if (attempt.Success)
                {
                    onTargetFade(0f);
                    PickupModal();
                }
                else Choose(attempt.Message);
                yield break;
            }
            var movie = store.Movie(anchor, clip, 0, 0);
            const int AbsorbFrame = 28;
            // Exclude synchronous PNG decoding from the 24 fps timeline.
            double start = Time.realtimeSinceStartupAsDouble;
            double Frames() => (Time.realtimeSinceStartupAsDouble - start) * 24;
            for (float frame = 0; frame < clip.Count; frame = (float)Frames())
            {
                movie.sprite = clip.Frames[Mathf.Min((int)frame, clip.Count - 1)];
                if (attempt.Success && frame >= AbsorbFrame - 1)
                    onTargetFade(Mathf.Clamp01(1 - (frame - (AbsorbFrame - 1)) / 5f));
                yield return null;
            }
            Destroy(movie.gameObject);
            if (attempt.Success) onTargetFade(0f);
            var entry = store.Entry($"catch_{key}_tips");
            var banner = store.PlaceSpriteAt(core, entry.Key, 960 - entry.W / 2f, 560 - entry.H / 2f, entry.W, entry.H);
            start = Time.realtimeSinceStartupAsDouble;
            for (float t = 0; t < 29; t = (float)Frames())
            {
                float a = t < 3 ? Mathf.Lerp(.1f, 1, t / 3) : t < 19 ? 1 : Mathf.Lerp(1, 0, (t - 19) / 10);
                banner.color = new Color(1, 1, 1, a);
                yield return null;
            }
            Destroy(banner.gameObject);
            busy = false;
            if (attempt.Success) PickupModal();
            else Choose(attempt.Message);
        }

        void PickupModal()
        {
            var modal = Node(core, "CatchPickupModal", 0, 0, 1920, 1120);
            store.PlaceBox(modal, "Dim", 0, 0, 1920, 1120, new Color(0, 0, 0, .5f), true);
            var bg = store.Entry("catch_pickup_bg");
            var panel = Node(modal, "CatchPanelRes", 960 - bg.W / 2f - bg.X, 560 - bg.H / 2f - bg.Y, bg.W, bg.H);
            store.PlaceSprite(panel, bg.Key);

            RectTransform At(Transform parent, string key)
            {
                var r = layout.Pickup[key];
                return Node(parent, key, r.X, r.Y, 0, 0);
            }
            var card = At(panel, "card0");
            store.PlaceSprite(card, "catch_pickup_card_on");
            for (int i = 1; i < 5; i++) store.PlaceSprite(At(panel, "card" + i), "catch_pickup_card_empty");
            var avatar = Node(At(card, "ic"), "Avatar", -42, -52, 84, 84).gameObject.AddComponent<Image>();
            avatar.sprite = store.GetPetAvatar(attempt.UnitId);
            avatar.preserveAspect = true;
            avatar.raycastTarget = false;
            store.PlaceSpriteAt(At(card, "stargod"), "catch_stargod", -34, -34, 68, 68);
            void Field(string key, string text, Color color, int maxSize = 24, float yOffset = 0f, float padX = 8f)
            {
                var r = layout.Pickup[key];
                var label = store.Label(card, text, r.X + r.DX + padX, r.Y + r.DY + yOffset, Mathf.Max(20f, r.W - padX * 2f), r.H, maxSize, color,
                    bold: true, outlineColor: Hex(0x163557));
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 14;
                label.resizeTextMaxSize = maxSize;
                label.verticalOverflow = VerticalWrapMode.Truncate;
            }
            Field("petname", attempt.PetName, Color.white, 24);
            Field("lv", $"lv.{attempt.Level}", Color.white, 21, yOffset: 3f);
            Field("gift", attempt.TalentTier, Gold, 22, padX: 12f);
            var pick = At(card, "pick");
            var button = store.PlaceSprite(pick, "catch_btn_pick");
            void Pick()
            {
                if (picked || leaving) return;
                picked = CollectionService.PickupWildPet(Save, attempt, id => Flow.ResolvePetMaxHp(id, attempt.Level));
                if (!picked) return;
                Flow.SaveActive();
                button.gameObject.SetActive(false);
                store.PlaceSprite(pick, "catch_btn_picked");
            }
            store.BindClick(button, Pick);
            store.BindClick(store.PlaceSprite(At(panel, "pickall"), "catch_btn_pickall_official"),
                () => { Pick(); if (picked) Leave(); });
            store.BindClick(store.PlaceSprite(At(panel, "close"), "catch_btn_close"), Leave);
            store.BindClick(store.PlaceSprite(At(panel, "help"), "catch_btn_help"), () =>
            {
                var help = store.PlaceBox(modal, "Help", 0, 0, 1920, 1120, new Color(0, 0, 0, .55f), true);
                var entry = store.Entry("catch_help_panel");
                store.PlaceSpriteAt(help.transform, entry.Key, 960 - entry.W / 2f, 560 - entry.H / 2f, entry.W, entry.H);
                store.BindClick(help, () => Destroy(help.gameObject), false);
            });
        }

        void AbandonToSettlement()
        {
            if (leaving || busy) return;
            leaving = true;
            var cb = onAbandonToSettlement;
            onAbandonToSettlement = null;
            Destroy(gameObject);
            if (cb != null) cb.Invoke();
            else Flow.ReturnToWorldMap(request.ReturnMapId);
        }

        void Leave()
        {
            if (leaving || busy) return;
            leaving = true;
            Flow.ReturnToWorldMap(request.ReturnMapId);
        }

        void OnDestroy() => store?.Dispose();
    }
}
