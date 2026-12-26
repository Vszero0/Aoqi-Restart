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
            encounter = wild.Habitats.Find(h => h.Id == request.WildHabitatId)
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
            selected = catalog.Balls.Find(b => Save.GetItemCount(b.ItemId) > 0) ?? catalog.Balls[0];
            Canvas.ForceUpdateCanvases();
            LateUpdate();
            Choose();
        }

        void LateUpdate()
        {
            if (!anchor || !Camera.main) return;
            var screen = Camera.main.WorldToScreenPoint(home);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var point);
            anchor.anchoredPosition = point + new Vector2(960, -560);
            if (strip) strip.anchoredPosition = new Vector2(0, -anchor.anchoredPosition.y > 810 ? 780 : 0);
        }

        void Choose(string notice = "")
        {
            if (strip)
            {
                strip.gameObject.SetActive(false);
                Destroy(strip.gameObject);
            }
            strip = Node(core, "BallSelection", 0, 0, 1920, 1120);
            var rates = CollectionService.ComputeCaptureBreakdown(encounter, performance, selected, save: Save);
            store.Tip(strip, "", 80, 824, 610, 246);
            int y = 839;
            foreach (var line in rates.Lines)
            {
                bool ballLine = line.Label.StartsWith("精灵球加成", StringComparison.Ordinal);
                string name = ballLine ? "精灵球加成" : line.Label;
                string value = (ballLine || name == "序章必中保底") && rates.IsGuaranteed ? "必定成功" :
                    !line.Triggered && !ballLine ? "未触发" :
                    (y == 839 ? "" : "+") + line.DeltaPct + "%";
                store.Label(strip, $"{name}    {value}", 90, y, 590, 43, 25,
                    line.Triggered || ballLine ? Color.white : Hex(0xaccbe5));
                y += 43;
            }

            int x = 712;
            foreach (var ball in catalog.Balls)
            {
                var card = store.PlaceSlicedSpriteAt(strip, "catch_card", x, 824, 168, 246);
                store.BindClick(card, () => { selected = ball; Choose(notice); });
                store.PlaceSpriteAt(card.transform, ball.IconKey, 30, 21, 108, 108);
                store.Label(card.transform, ball.Name, 0, 136, 168, 44, 22, Hex(0x123561), bold: true);
                store.Label(card.transform, "×" + Save.GetItemCount(ball.ItemId), 0, 178, 168, 44, 26,
                    ball == selected ? Hex(0xb84600) : Hex(0x123561), bold: true);
                x += 180;
            }

            store.Tip(strip, $"最终捕捉成功率：{rates.FinalChancePct}%", 1440, 824, 406, 78, 32, gold: true);
            var throwBtn = store.PlaceSpriteAt(strip, "catch_btn_pickall", 1480, 910, 326, 82, false, true);
            if (throwBtn != null)
            {
                store.BindClick(throwBtn, Throw);
                store.Label(throwBtn.transform, "投掷 " + selected.Name, 16, 0, 294, 82, 25, Hex(0x3a1c06), bold: true);
            }
            else
            {
                store.Tip(strip, "投掷 " + selected.Name, 1440, 914, 406, 74, 27, Throw, true);
            }
            store.Tip(strip, "放弃捕捉（直接结算）", 1440, 1002, 406, 68, 24, AbandonToSettlement);
            if (notice.Length > 0) store.Tip(strip, notice, 80, 752, 610, 60, 24, gold: true);
        }

        void Throw()
        {
            if (busy || leaving) return;
            attempt = CollectionService.TryCaptureWildPet(Save, encounter, performance, selected,
                unchecked(seed += 0x9e3779b9u), pityShardsRequired: wild.PityShardsRequired,
                deferPickup: true, wildLevel: request.WildLevel);
            if (!attempt.BallConsumed) { Choose(attempt.Message); return; }
            busy = true;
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
            else Choose($"捕捉失败  +2 好感印记（{attempt.PityShardsAfter}/{attempt.PityShardsRequired}）");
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
