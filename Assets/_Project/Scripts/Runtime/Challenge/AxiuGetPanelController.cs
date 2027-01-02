using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Data.ChallengeCoreService;

namespace Aoqi.Runtime.UI
{
    public abstract class FiveKingPanel : MonoBehaviour
    {
        readonly Dictionary<string, Sprite> sprites = new();
        RectTransform root, optional, popup;
        TMP_FontAsset font;
        TextMeshProUGUI toast;
        protected RectTransform core;
        protected PetAssetCache cache;
        protected GameFlowManager flow;
        protected MainHudController hud;
        protected OfficialClassicPopupController classicPopup;
        protected FiveKingChainConfig cfg;
        protected JObject layout;
        protected JToken Nodes => layout["nodes"];
        protected PlayerSaveProfile Save => flow.ActiveSave;
        protected abstract string PanelId { get; }
        protected virtual string AssetFolder => "ui/challenges/" + PanelId;
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        internal void Bind(PetAssetCache assets, TMP_FontAsset cnFont, MainHudController owner,
            GameFlowManager session, FiveKingChainConfig config, OfficialClassicPopupController classicPopup)
        {
            cache = assets;
            font = cnFont;
            hud = owner;
            flow = session;
            cfg = config;
            this.classicPopup = classicPopup;
        }

        internal static string ReadConfig(string file, string folder)
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", file);
            // Desktop builds also ship _Project/Configs under Application.dataPath.
            if (!File.Exists(path))
            {
                string pack = GameFlowManager.ResolveExternalBasePackDir();
                path = Path.Combine(pack, folder, Path.GetFileName(file));
                if (!File.Exists(path)) path = Path.Combine(pack, "configs", file);
                if (!File.Exists(path)) path = Path.Combine(pack, "data", file);
            }
            return File.ReadAllText(path);
        }

        internal static FiveKingChainConfig LoadChain() =>
            ParseFiveKingChain(ReadConfig("challenges/xiuer-chain.json", "challenges"));

        protected void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (root != null || cache == null) return;
            layout = JObject.Parse(ReadConfig(PanelId + "-1to1-layout.json", AssetFolder));
            var panel = Full(transform, PanelId);
            panel.gameObject.SetActive(false);
            try
            {
                var frame = Full(panel, "01_Frame_Static");
                core = Full(panel, "02_Core_Classic");
                optional = Full(panel, "03_Modern_Optional");
                frame.gameObject.AddComponent<Image>().color = Color.black;
                BuildFrame(frame);
                Build(optional);
                var notice = CollectionAssetStore.Node(core, "Notice", 350, 104, 1220, 72);
                notice.gameObject.AddComponent<Image>().color = new Color(.05f, .09f, .18f, .94f);
                toast = Label(notice, "", 31);
                HideToast();
                root = panel;
            }
            catch
            {
                // A failed first open must not leave a half-built panel for the next click.
                Destroy(panel.gameObject);
                throw;
            }
        }

        protected virtual void BuildFrame(RectTransform frame)
        {
            Art(frame, "bg_main");
            Art(core, "btn_close", Close);
        }

        protected abstract void Build(RectTransform modern);
        protected abstract void Refresh();
        protected virtual void OnOpened() { }
        protected virtual void OnDismissed() { }
        public void RefreshIfOpen() { if (IsOpen) Refresh(); }

        public void Open()
        {
            EnsureBound();
            Dismiss();
            HideToast();
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            Refresh();
            hud.RefreshMovementLock();
            OnOpened();
        }

        public virtual void Close()
        {
            if (!IsOpen) return;
            Dismiss();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public virtual bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (popup != null) Dismiss();
            else Close();
            return true;
        }

        protected static RectTransform Full(Transform parent, string name) =>
            CollectionAssetStore.Node(parent, name, 0, 0, 1920, 1120);

        protected static RectTransform Box(Transform parent, string name, JToken r) =>
            CollectionAssetStore.Node(parent, name, (float)r["x"], (float)r["y"], (float)r["w"], (float)r["h"]);

        protected Sprite SpriteFor(string png)
        {
            if (!sprites.TryGetValue(png, out var sprite))
                sprites[png] = sprite = cache.LoadExternalSprite(Path.Combine((string)layout["assetPrefix"], png));
            return sprite;
        }

        // Full-screen overlays must catch clicks even when they have no click handler.
        protected RectTransform Overlay(string name, Color tint)
        {
            var layer = Full(core, name);
            layer.gameObject.AddComponent<Image>().color = tint;
            return layer;
        }

        protected static Image Picture(RectTransform rect, Sprite sprite, Action click = null)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = click != null;
            if (click != null)
            {
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(click.Invoke);
            }
            return image;
        }

        protected Image Art(Transform parent, string key, Action click = null)
        {
            var image = Picture(Box(parent, key, Nodes[key]), SpriteFor((string)Nodes[key]["png"]), click);
            if (click != null)
                OfficialUiHoverManager.AttachJuicyButton(image.GetComponent<Button>(), 1.06f, .96f, 1.5f, null,
                    centerPivot: true, brightOnHover: true, preserveAspect: false);
            return image;
        }

        protected TextMeshProUGUI Label(RectTransform rect, string value, float size, bool dark = false)
        {
            var child = CollectionAssetStore.Node(rect, "Label", 0, 0, rect.sizeDelta.x, rect.sizeDelta.y);
            var label = child.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            RuntimeChineseFont.ApplyCrispStyle(label, withOutline: !dark, withShadow: false, sharpness: .45f);
            label.color = dark ? new Color32(72, 34, 12, 255) : new Color32(255, 245, 205, 255);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .65f;
            label.fontSizeMax = size;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }

        protected void Notice(string message)
        {
            toast.text = message;
            toast.transform.parent.SetAsLastSibling();
            toast.transform.parent.gameObject.SetActive(true);
            CancelInvoke(nameof(HideToast));
            Invoke(nameof(HideToast), 3.5f);
        }

        void HideToast() => toast.transform.parent.gameObject.SetActive(false);

        protected void Dismiss()
        {
            if (popup == null) return;
            popup.gameObject.SetActive(false);
            Destroy(popup.gameObject);
            popup = null;
            if (optional != null) optional.gameObject.SetActive(true);
            OnDismissed();
        }

        protected RectTransform Modal(string background = null, bool black = false)
        {
            Dismiss();
            if (optional != null) optional.gameObject.SetActive(false);
            popup = Overlay(background ?? "Message", new Color(0, 0, 0, black ? 1 : .65f));
            if (background != null) Art(popup, background);
            return popup;
        }

        protected void Message(string text, Action next = null) =>
            classicPopup.ShowConfirm(text, next, null, singleButton: next == null);

        protected static T[] Slots<T>(ChallengeUnitSlotDef[] team, Func<ChallengeUnitSlotDef, T> select)
        {
            var values = new T[PlayerSaveProfile.FormationSlotCount];
            foreach (var member in team) values[member.Slot - 1] = select(member);
            return values;
        }

        protected void Launch(BattleTransitionRequest request)
        {
            request.ReturnSceneName = GameFlowManager.WorldSceneName;
            request.ReturnToPanel = PanelId;
            request.ChallengeTopicId = cfg.TopicId;
            flow.LaunchBattleScene(request);
        }
    }

    public sealed class AxiuGetPanelController : FiveKingPanel
    {
        protected override string PanelId => "axiuget";
        public event Action OnSwitchToXiuErTest;
        public event Action OnGoToBusixing;
        Image pk, cleared, claim;

        protected override void Build(RectTransform modern)
        {
            Art(core, "btn_story", () => Art(Modal("bg_story_comic", true), "btn_story_close", Dismiss));
            pk = Art(core, "btn_pk", () =>
            {
                if (HasOwnedBusixing(Save)) OpenComic2();
                else OpenHintPanel();
            });
            cleared = Art(core, "mc_has_pk");
            claim = Art(core, "btn_claim", Claim);
        }

        void Switch() => OnSwitchToXiuErTest?.Invoke();

        protected override void Refresh()
        {
            bool won = HasClearedAxiuPk(Save, cfg);
            pk.gameObject.SetActive(!won);
            cleared.gameObject.SetActive(won);
            claim.color = won ? Color.white : new Color(.55f, .55f, .55f, 1);
        }

        void OpenHintPanel()
        {
            var hint = Modal("bg_hint");
            Art(hint, "btn_hint_close", Dismiss);
            Art(hint, "btn_hint_go", () =>
            {
                Close();
                OnGoToBusixing?.Invoke();
            });
        }

        void OpenComic2(int page = 0)
        {
            var comic = Modal($"comic2_p{page + 1}", true);
            comic.gameObject.AddComponent<RectMask2D>();
            if (page > 0) Art(comic, "comic2_btn_prev", () => OpenComic2(page - 1));
            if (page < 2) Art(comic, "comic2_btn_next", () => OpenComic2(page + 1));
            else Art(comic, "comic2_btn_close", () =>
            {
                if (!TryCompleteAxiuPkComic(Save, cfg, out var error)) { Message(error); return; }
                flow.SaveActive();
                Dismiss();
                Refresh();
                Message("阿修已与星·不死星切磋完毕，现在可以领取阿修啦！");
            });
        }

        void Claim()
        {
            if (HasClaimedAxiu(Save, cfg)) { Message("你已经获得阿修了哦！"); return; }
            if (!HasClearedAxiuPk(Save, cfg))
            {
                if (!HasOwnedBusixing(Save)) OpenHintPanel();
                else Message("让阿修与星·不死星PK过后，才可领取哦！");
                return;
            }
            if (!TryClaimAxiu(Save, cfg, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var error)) { Message(error); return; }
            flow.SaveActive();
            string storageText = pet.StorageZone == PetStorageZone.Warehouse ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
            classicPopup.ShowGetPet(pet.UnitId, pet.Level, storageText, ShowNextTask);
        }

        void ShowNextTask()
        {
            Art(Modal("bg_next_task"), "btn_next_task_ok", () => { Dismiss(); Switch(); });
        }
    }
}
