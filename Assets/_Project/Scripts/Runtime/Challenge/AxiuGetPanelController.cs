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
        Sprite pill;
        TextMeshProUGUI toast;
        protected RectTransform core;
        protected PetAssetCache cache;
        protected GameFlowManager flow;
        protected MainHudController hud;
        protected FiveKingChainConfig cfg;
        protected JObject layout;
        protected JToken Nodes => layout["nodes"];
        protected PlayerSaveProfile Save => flow.ActiveSave;
        protected abstract string PanelId { get; }
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        internal void Bind(PetAssetCache assets, TMP_FontAsset cnFont, MainHudController owner,
            GameFlowManager session, FiveKingChainConfig config, Sprite button)
        {
            cache = assets;
            font = cnFont;
            hud = owner;
            flow = session;
            cfg = config;
            pill = button;
        }

        static string ReadConfig(string file, string folder)
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", file);
            if (!Application.isEditor || !File.Exists(path))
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
            layout = JObject.Parse(ReadConfig(PanelId + "-1to1-layout.json", "ui/challenges/" + PanelId));
            root = Full(transform, PanelId);
            root.gameObject.SetActive(false);
            var frame = Full(root, "01_Frame_Static");
            core = Full(root, "02_Core_Classic");
            optional = Full(root, "03_Modern_Optional");
            frame.gameObject.AddComponent<Image>().color = Color.black;
            Art(frame, "bg_main");
            Art(core, "btn_close", Close);
            Build(optional);
            var notice = CollectionAssetStore.Node(core, "Notice", 350, 104, 1220, 72);
            notice.gameObject.AddComponent<Image>().color = new Color(.05f, .09f, .18f, .94f);
            toast = Label(notice, "", 31);
            HideToast();
        }

        protected abstract void Build(RectTransform modern);
        protected abstract void Refresh();
        internal void RefreshIfOpen() { if (IsOpen) Refresh(); }

        public void Open()
        {
            EnsureBound();
            Dismiss();
            HideToast();
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            Refresh();
            hud.RefreshMovementLock();
        }

        public void Close()
        {
            if (!IsOpen) return;
            Dismiss();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public bool TryHandleEscape()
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
                sprites[png] = sprite = cache.LoadExternalSprite((string)layout["assetPrefix"] + png);
            return sprite;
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

        protected Image Art(Transform parent, string key, Action click = null) =>
            Picture(Box(parent, key, Nodes[key]), SpriteFor((string)Nodes[key]["png"]), click);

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

        protected GameObject Pill(Transform parent, string caption, Action click,
            int x = 28, int y = 24, int w = 320, int h = 54)
        {
            var rect = CollectionAssetStore.Node(parent, caption, x, y, w, h);
            Picture(rect, pill, click).type = Image.Type.Sliced;
            Label(rect, caption, 27, true);
            return rect.gameObject;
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
        }

        protected RectTransform Modal(string background = null, bool black = false)
        {
            Dismiss();
            if (optional != null) optional.gameObject.SetActive(false);
            popup = Full(core, background ?? "Message");
            popup.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, black ? 1 : .65f);
            if (background != null) Art(popup, background);
            return popup;
        }

        protected void Message(string text, string caption, Action next = null)
        {
            var modal = Modal();
            var card = CollectionAssetStore.Node(modal, "Card", 570, 420, 780, 280);
            card.gameObject.AddComponent<Image>().color = new Color32(32, 42, 74, 255);
            Label(CollectionAssetStore.Node(card, "Body", 28, 24, 724, 142), text, 34);
            if (next != null) Pill(card, "稍后再说", Dismiss, 60, 188, 260, 62);
            Pill(card, caption, next ?? Dismiss, next == null ? 220 : 380, 188, 340, 62);
        }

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
        Image pk, cleared, claim;

        protected override void Build(RectTransform modern)
        {
            Art(core, "btn_story", () => Art(Modal("bg_story_comic", true), "btn_story_close", Dismiss));
            pk = Art(core, "btn_pk", Hint);
            cleared = Art(core, "mc_has_pk");
            claim = Art(core, "btn_claim", Claim);
            Pill(modern, "前往修尔的考验 →", Switch);
        }

        void Switch() => OnSwitchToXiuErTest?.Invoke();

        protected override void Refresh()
        {
            bool won = HasClearedAxiuPk(Save, cfg);
            pk.gameObject.SetActive(!won);
            cleared.gameObject.SetActive(won);
            claim.color = won ? Color.white : new Color(.55f, .55f, .55f, 1);
        }

        void Hint()
        {
            var hint = Modal("bg_hint");
            Art(hint, "btn_hint_close", Dismiss);
            Art(hint, "btn_hint_go", () =>
            {
                var node = cfg.AxiuGet;
                Launch(flow.CreateTrialDuelRequest(node.NodeId, node.Title, Save.CurrentMapId,
                    node.FormationA, node.FormationB, Slots(node.TrialTeamA, x => x.UnitId),
                    Slots(node.TrialTeamA, x => x.Level), Slots(node.EnemyTeamB, x => x.UnitId),
                    Slots(node.EnemyTeamB, x => x.Level)));
            });
        }

        void Claim()
        {
            if (HasClaimedAxiu(Save, cfg)) { Switch(); return; }
            if (!HasClearedAxiuPk(Save, cfg)) { Hint(); return; }
            if (!TryClaimAxiu(Save, cfg, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var error)) { Notice(error); return; }
            flow.SaveActive();
            Message($"恭喜获得 Lv.{pet.Level} 阿修！\n通过{cfg.RequiredTrialClears}个考验即可获得修尔之心。", "前往修尔的考验", Switch);
        }

        public void ResumeAfterBattle(bool victory)
        {
            Open();
            Notice(victory ? "战胜了星·不死星！现在可以点击【领取阿修】啦！" : "挑战未成功，点击右侧再次与星·不死星切磋！");
        }
    }
}
