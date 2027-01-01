using System;
using System.Collections.Generic;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class OfficialClassicPopupController : MonoBehaviour
    {
        readonly Dictionary<string, Sprite> sprites = new();
        PetAssetCache cache;
        TMP_FontAsset font;
        GameFlowManager flow;
        MainHudController hud;
        RectTransform root, core, content;
        OfficialCelebrationFxLayer fx;
        JToken layout, popup;
        Image chevron, expBarImage;
        Material expLabelMaterial;
        PetGrowthView growth;
        Sprite[] frames;
        const float ExpBarDuration = .5f;
        float frameStart, expBarAnimStart, expBarStart, expBarTarget;
        Action dismiss;

        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        public void Bind(PetAssetCache cache, TMP_FontAsset font, GameFlowManager flow, MainHudController hud)
        {
            this.cache = cache;
            this.font = font;
            this.flow = flow;
            this.hud = hud;
        }

        void Awake() => EnsureBound();

        void OnDestroy()
        {
            if (expLabelMaterial != null) Destroy(expLabelMaterial);
        }

        void EnsureBound()
        {
            if (root != null || cache == null) return;
            layout = JObject.Parse(FiveKingPanel.ReadConfig("classic-popups-1to1-layout.json", "ui/classic_popups"));
            root = Node(transform, "OfficialClassicPopup", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            var back = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            back.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .64f);
            core = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            OfficialUiHoverManager.CenterPivotWithoutMoving(core);
            var front = Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            fx = root.gameObject.AddComponent<OfficialCelebrationFxLayer>();
            fx.Mount(back, front, Vector2.one * 1630, new Vector2(1140, 890));
        }

        Sprite Load(string path)
        {
            if (!sprites.TryGetValue(path, out var sprite))
                sprites[path] = sprite = cache.LoadExternalSprite(path);
            return sprite;
        }

        Sprite Art(string png) => Load((string)layout["assetPrefix"] + png);

        RectTransform Box(string name, JToken rect) =>
            Node(content, name, (float)rect["x"], (float)rect["y"], (float)rect["w"], (float)rect["h"]);

        Image Picture(string key, Sprite sprite = null)
        {
            var rect = popup[key];
            var image = Box(key, rect).gameObject.AddComponent<Image>();
            image.sprite = sprite ?? Art((string)rect["png"]);
            image.preserveAspect = sprite != null;
            image.raycastTarget = false;
            return image;
        }

        TextMeshProUGUI Label(string key, string text, string color, TextAlignmentOptions align = TextAlignmentOptions.Center,
            JToken rect = null)
        {
            var box = Box(key, rect ?? popup[key]);
            var label = box.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            RuntimeChineseFont.ApplyCrispStyle(label, withOutline: false, withShadow: false, sharpness: .45f);
            ColorUtility.TryParseHtmlString(color, out var tint);
            label.color = tint;
            label.alignment = align;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = Mathf.Min(34, box.sizeDelta.y * .8f);
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        Button ButtonArt(string key, Action callback, bool center = false, bool closeOnClick = true)
        {
            var image = Picture(key);
            if (center)
            {
                var bg = popup["bg"];
                var rt = image.rectTransform;
                float x = (float)bg["x"] + ((float)bg["w"] - rt.sizeDelta.x) / 2;
                rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
            }
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => { if (closeOnClick) Finish(callback); else callback?.Invoke(); });
            OfficialUiHoverManager.AttachJuicyButton(button, 1.06f, .96f, 2, null, true, true, false);
            return button;
        }

        void OpenPanel(string key, Action cancel, bool celebrate)
        {
            EnsureBound();
            ClearContent();
            popup = layout["popups"][key];
            content = Node(core, key, 0, 0, 1920, 1120);
            dismiss = cancel;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            fx.PlayIntro(core, celebrate);
            hud.RefreshMovementLock();
        }

        void Begin(string key, Action ok, Action cancel, bool celebrate, bool singleButton = false)
        {
            OpenPanel(key, cancel, celebrate);
            Picture("bg");
            ButtonArt("btnOk", ok, singleButton);
            if (popup["btnClose"] != null) ButtonArt("btnClose", cancel);
        }

        void ClearContent()
        {
            dismiss = null;
            growth = null;
            chevron = null;
            expBarImage = null;
            if (content == null) return;
            content.gameObject.SetActive(false);
            Destroy(content.gameObject);
            content = null;
        }

        public void Close()
        {
            if (!IsOpen) return;
            ClearContent();
            fx.StopFx();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void Finish(Action callback)
        {
            Close();
            callback?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (growth == null || growth.CanConfirm) Finish(dismiss);
            return true;
        }

        void Update()
        {
            if (chevron != null)
                chevron.sprite = frames[(int)((Time.unscaledTime - frameStart) * 16) % frames.Length];
            if (expBarImage == null) return;
            float t = Mathf.Clamp01((Time.unscaledTime - expBarAnimStart) / ExpBarDuration);
            float remaining = 1f - t;
            expBarImage.fillAmount = Mathf.Lerp(expBarStart, expBarTarget, 1f - remaining * remaining * remaining);
            if (t >= 1f) expBarImage = null;
        }

        static float ExpBarFill(long value, long total)
        {
            // Keep Flash's 1001-frame mapping at the endpoints only.
            int index = (int)(value * 1001L / total);
            return Math.Max(0, index - 1) / 1000f;
        }

        void Acquisition(Sprite icon, string title, string subtitle)
        {
            Picture("iconRect", icon);
            Label("titleTextRect", title, "#B4320C");
            Label("subTextRect", subtitle, "#4A2208");
            if (frames == null)
            {
                var files = (JArray)layout["chevronFrames"];
                frames = new Sprite[files.Count];
                for (int i = 0; i < frames.Length; i++) frames[i] = Art((string)files[i]);
            }
            frameStart = Time.unscaledTime;
            chevron = Picture("chevronRect", frames[0]);
        }

        public void ShowGetPet(int unitId, int level, string storageText, Action onClosed = null)
        {
            Begin("pet_get", onClosed, onClosed, true);
            Acquisition(cache.GetAvatar(unitId), $"1只 Lv.{level} {flow.FullUnitCatalog[unitId].Name}", storageText);
        }

        public void ShowGetPetEgg(string eggName, Sprite eggIcon = null, string storageText = null,
            string tipText = null, Action onClosed = null)
        {
            Begin("pet_egg", onClosed, onClosed, true);
            Acquisition(eggIcon ?? Load("ui/kingroad/eggs/egg_10.png"),
                $"1颗【{eggName}】{storageText ?? "已放入储存卡"}", tipText ?? "可以在精灵医院的孵蛋器孵化哦！");
        }

        public void ShowPetEvolution(int beforeUnitId, int evolvedUnitId, int level, int[] beforeStats8,
            int[] afterStats8, Action onClosed = null)
        {
            OpenPanel("pet_evolve", onClosed, true);
            growth = content.gameObject.AddComponent<PetGrowthView>();
            growth.Bind(cache, layout, () => Finish(onClosed), PetGrowthView.Mode.Evolution);
            growth.Play(beforeUnitId, evolvedUnitId, flow.FullUnitCatalog[evolvedUnitId].Name,
                level, beforeStats8, afterStats8);
        }

        public void ShowPetLevelUp(int unitId, int level, int[] beforeStats8, int[] afterStats8,
            int newPower, int powerDelta, Action onClosed = null)
        {
            OpenPanel("pet_levelup", onClosed, true);
            growth = content.gameObject.AddComponent<PetGrowthView>();
            growth.Bind(cache, layout, () => Finish(onClosed), PetGrowthView.Mode.LevelUp);
            growth.Play(unitId, unitId, flow.FullUnitCatalog[unitId].Name, level, beforeStats8, afterStats8, powerDelta);
            var area = popup["bpAreaRect"];
            var digitFiles = (JArray)popup["bpDigits"];
            string text = Math.Max(0, newPower).ToString();
            float areaX = (float)area["x"], areaY = (float)area["y"], areaW = (float)area["w"], areaH = (float)area["h"];
            float spacing = -4f, totalW = 0f;
            var glyphs = new Sprite[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                glyphs[i] = Art((string)digitFiles[text[i] - '0']);
                if (glyphs[i] != null) totalW += glyphs[i].rect.width;
            }
            totalW += spacing * Math.Max(0, text.Length - 1);
            float scale = totalW > areaW ? areaW / Mathf.Max(1f, totalW) : 1f;
            float x = areaX;
            for (int i = 0; i < glyphs.Length; i++)
            {
                var sp = glyphs[i];
                if (sp == null) continue;
                float w = sp.rect.width * scale, h = sp.rect.height * scale;
                var img = Node(content, $"BpDigit{i}", x, areaY + (areaH - h) * 0.5f, w, h).gameObject.AddComponent<Image>();
                img.sprite = sp;
                img.raycastTarget = false;
                x += w + spacing * scale;
            }
        }

        public void ShowGainExp(int unitId, int level, long expGained, long nextLevelNeed,
            long currentExp, Action onClosed = null)
        {
            Begin("pet_gainexp", onClosed, onClosed, false);
            Picture("iconRect", cache.GetAvatar(unitId));
            void Field(string key, string text, bool amount = false)
            {
                var label = Box(key, popup[key]).gameObject.AddComponent<TextMeshProUGUI>();
                label.font = RuntimeChineseFont.GetSongFont();
                label.raycastTarget = false;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 16;
                label.fontSizeMax = 28;
                label.alignment = amount ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
                label.color = amount ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 51, 255);
                if (!amount)
                {
                    label.margin = new Vector4(4, 0, 0, 0); // Flash text field inset at 2x
                    if (expLabelMaterial == null)
                        expLabelMaterial = RuntimeChineseFont.CreateSoftHalo(label, new Color32(255, 204, 0, 255), .65f, .34f);
                    label.fontSharedMaterial = expLabelMaterial;
                }
                label.text = text;
            }
            Field("petNameRect", flow.FullUnitCatalog[unitId].Name);
            Field("petLevelRect", $"lv {level}");
            Field("gainExpRect", expGained.ToString(), true);
            Field("nextExpRect", nextLevelNeed.ToString(), true);
            var bar = Picture("expBarFill");
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;
            // A level crossing starts at zero. At the cap there is no next interval, so fill the whole bar.
            bool capped = nextLevelNeed == 0;
            long total = currentExp + nextLevelNeed;
            expBarStart = capped ? 0f : ExpBarFill(Math.Max(0L, currentExp - expGained), total);
            expBarTarget = capped ? 1f : ExpBarFill(currentExp, total);
            bar.fillAmount = expBarStart;
            expBarAnimStart = Time.unscaledTime;
            expBarImage = expBarStart == expBarTarget ? null : bar;
        }

        public void ShowUseQuantity(string title, Sprite itemIcon, string itemName, int ownedCount, int maxUseful,
            Func<int, string> previewBuilder, Action<int> onConfirm, Action onCancel = null)
        {
            int limit = Math.Max(1, Math.Min(ownedCount, maxUseful));
            int quantity = 1;
            Begin("use_qty", () => onConfirm?.Invoke(quantity), onCancel, false);
            Picture("iconRect", itemIcon);
            Label("titleRect", title, "#5B2B08");
            Label("nameRect", itemName, "#FFF3A0");
            Label("ownRect", ownedCount.ToString(), "#FFFFFF");
            var countLbl = Label("countRect", "1", "#FFFFFF");
            var previewLbl = Label("previewRect", "", "#7A3408");
            Button decBtn = null, incBtn = null;
            void RefreshQty()
            {
                countLbl.text = quantity.ToString();
                if (previewLbl != null) previewLbl.text = previewBuilder?.Invoke(quantity) ?? "";
                if (decBtn != null) decBtn.interactable = quantity > 1;
                if (incBtn != null) incBtn.interactable = quantity < limit;
            }
            decBtn = ButtonArt("btnDec", () => { if (quantity > 1) { quantity--; RefreshQty(); } }, closeOnClick: false);
            incBtn = ButtonArt("btnInc", () => { if (quantity < limit) { quantity++; RefreshQty(); } }, closeOnClick: false);
            ButtonArt("btnCancel", onCancel);
            RefreshQty();
        }

        public void ShowHatchResult(int unitId, string talentTier, string storageText, Action onClosed = null)
        {
            Begin("pet_hatch", onClosed, onClosed, true);
            Picture("portraitRect", cache.GetAvatar(unitId));
            Label("petNameRect", flow.FullUnitCatalog[unitId].Name, "#502A0C", TextAlignmentOptions.Left);
            Label("talentRect", talentTier, "#C8460A", TextAlignmentOptions.Left);
            Label("placeRect", storageText, "#502A0C");
        }

        public void ShowNotEnoughGold(Action onEarnGold = null, Action onClosed = null)
        {
            Begin("no_gold", onClosed, onClosed, false);
            ButtonArt("btnEarn", onEarnGold);
        }

        public void ShowConfirm(string message, Action onConfirm = null, Action onCancel = null, bool singleButton = false)
        {
            Begin("confirm", onConfirm, onCancel, false, singleButton);
            if (!singleButton) ButtonArt("btnCancel", onCancel);
            Label("infoRect", message, "#4A2208");
        }
    }
}
