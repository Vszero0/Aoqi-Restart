using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class KingRoadPanelController : MonoBehaviour
    {
        const string LayoutFile = "kingroad-1to1-layout.json";
        readonly Dictionary<string, Sprite> sprites = new();
        readonly Dictionary<string, GameObject> screens = new();
        readonly List<Action> refresh = new();
        PetAssetCache cache;
        TMP_FontAsset font;
        MainHudController hud;
        GameFlowManager flow;
        KingRoadLayout layout;
        RectTransform panelRoot;
        TextMeshProUGUI toast;
        string screen;
        int page, selected, difficulty;

        public event Action OnClosed;
        public event Action OnOpenTacticsRequested;
        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
        KingRoadGuarder Guard => layout.Guarders[selected];

        void Awake() => EnsureBound();

        internal void Bind(PetAssetCache assets, TMP_FontAsset cnFont, MainHudController owner, GameFlowManager session)
        {
            cache = assets;
            font = cnFont;
            hud = owner;
            flow = session;
        }

        void EnsureBound()
        {
            if (panelRoot != null || cache == null) return;
            string path = Application.isEditor
                ? Path.Combine(Application.dataPath, "_Project", "Configs", LayoutFile)
                : Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "kingroad", LayoutFile);
            layout = JsonConvert.DeserializeObject<KingRoadLayout>(File.ReadAllText(path));
            panelRoot = Full(transform, "KingRoad");
            panelRoot.gameObject.SetActive(false);
            var frame = Full(panelRoot, "01_Frame_Static");
            var core = Full(panelRoot, "02_Core_Classic");
            var optional = Full(panelRoot, "03_Modern_Optional");
            Block(frame);
            foreach (string key in new[] { "map", "future", "fight", "shop", "confirm", "tips" })
            {
                var group = Full(core, key);
                screens.Add(key, group.gameObject);
                bool popup = key == "tips" || key == "confirm";
                if (popup) Block(group);
                foreach (var n in layout.Nodes)
                {
                    if (n.Screen != key) continue;
                    var parent = group;
                    if (n.Layer == 0 && !popup)
                    {
                        parent = Full(frame, key);
                        refresh.Add(() => parent.gameObject.SetActive(Visible(key)));
                    }
                    else if (n.Layer == 2)
                    {
                        parent = Full(optional, n.Label);
                        refresh.Add(() =>
                        {
                            if (parent != null) parent.gameObject.SetActive(screen == key);
                        });
                    }
                    BuildNode(parent, n);
                }
            }
            var notice = CollectionAssetStore.Node(core, "Notice", 582, 486, 756, 148);
            var image = notice.gameObject.AddComponent<Image>();
            image.sprite = SpriteFor("box.png");
            image.raycastTarget = false;
            toast = Label(notice, 32);
            notice.gameObject.SetActive(false);
        }

        static RectTransform Full(Transform parent, string name) =>
            CollectionAssetStore.Node(parent, name, 0, 0, 1920, 1120);

        static void Block(RectTransform root)
        {
            var shade = root.gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, .57f);
        }

        Sprite SpriteFor(string path)
        {
            if (!sprites.TryGetValue(path, out var sprite))
                sprites[path] = sprite = cache.LoadExternalSprite("ui/kingroad/" + path);
            return sprite;
        }

        TextMeshProUGUI Label(RectTransform parent, int size, KingRoadNode node = null)
        {
            float height = node?.PlateHeight > 0 ? node.PlateHeight : parent.sizeDelta.y;
            var rect = CollectionAssetStore.Node(parent, "Label", 0, parent.sizeDelta.y - height, parent.sizeDelta.x, height);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            bool dark = node?.DarkInk == true;
            bool counter = dark && node.Label == "$balance";
            RuntimeChineseFont.ApplyCrispStyle(text, withOutline: counter,
                outlineColor: new Color32(255, 232, 163, 255), outlineWidth: .1f,
                withShadow: false, sharpness: .45f);
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.enableWordWrapping = node?.Label == "$tip";
            text.alignment = TextAlignmentOptions.Center;
            text.color = dark ? new Color32(74, 28, 0, 255) : new Color32(255, 241, 184, 255);
            text.raycastTarget = false;
            return text;
        }

        void BuildNode(RectTransform parent, KingRoadNode n)
        {
            bool card = n.PlateHeight > 0;
            string nodeName = card ? $"GuarderCard_{n.Index}" : n.Action ?? n.Png ?? n.Label;
            var rect = CollectionAssetStore.Node(parent, nodeName, n.X, n.Y, n.W, n.H);
            if (n.Png != null || n.Action != null)
            {
                // The calibrated Flash bitmap includes both portrait and plate.
                var art = card ? CollectionAssetStore.Node(rect, "PortraitAndPlate", 0, 0, n.W, n.H) : rect;
                var image = art.gameObject.AddComponent<Image>();
                image.raycastTarget = n.Action != null;
                if (n.Png == null) image.color = Color.clear;
                else if (n.Png.StartsWith("$"))
                {
                    image.preserveAspect = true;
                    refresh.Add(() => image.sprite = SpriteFor(n.Png switch
                    {
                        "$face" => Guard.Face,
                        "$egg" => Guard.Egg,
                        _ => Guard.Portrait
                    }));
                }
                else
                {
                    image.sprite = SpriteFor(n.Png);
                    image.preserveAspect = n.Png.StartsWith("guarders/") || n.Png.StartsWith("eggs/");
                }
                if (n.Action != null)
                {
                    var button = rect.gameObject.AddComponent<Button>();
                    button.targetGraphic = image;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    button.onClick.AddListener(() => Click(n));
                    if (n.Png != null)
                        OfficialUiHoverManager.AttachJuicyButton(button, 1.06f, .96f, 2, null,
                            centerPivot: true, brightOnHover: !n.DarkInk, preserveAspect: image.preserveAspect);
                }
            }
            if (n.Label == null) return;
            var label = Label(rect, n.Size, n);
            if (n.Label.StartsWith("$") || n.Action == "difficulty")
                refresh.Add(() => label.text = Display(n));
            else label.text = n.Label;
        }

        string Display(KingRoadNode n) => n.Label switch
        {
            "$page" => $"普通挑战    ·    第 {page} / 3 页",
            "$balance" => (flow.ActiveSave?.GetItemCount("kingroad_medal") ?? 0).ToString(),
            "$name" => Guard.Name,
            "$eggName" => Guard.Name + "蛋",
            "$drop" => $"概率掉蛋 · {Guard.Name}蛋",
            "$place" => Guard.Place,
            "$tip" => Guard.FormationDesc,
            "$power" => Guard.Power.ToString(),
            "$cost" => $"× {Guard.Cost}",
            "$reward" => $"× {Guard.Reward}",
            _ => n.Index == difficulty ? "◆ " + n.Label : n.Label
        };

        string Map => page == 1 ? "map" : "future";
        bool Visible(string key) => key == screen || (screen == "tips" && key == Map)
            || (screen == "confirm" && key == "shop");

        void Show(string key)
        {
            HideToast();
            screen = key;
            foreach (var pair in screens) pair.Value.SetActive(Visible(pair.Key));
            foreach (var update in refresh) update();
        }

        public void Open()
        {
            EnsureBound();
            page = 1;
            selected = difficulty = 0;
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Show(Map);
        }

        public void Close()
        {
            if (!IsOpen) return;
            panelRoot.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (screen == Map) Close();
            else Show(screen == "confirm" ? "shop" : Map);
            return true;
        }

        void Click(KingRoadNode n)
        {
            switch (n.Action)
            {
                case "close": TryHandleEscape(); break;
                case "prev": page = page == 1 ? 3 : page - 1; Show(Map); break;
                case "next": page = page % 3 + 1; Show(Map); break;
                case "tips": case "shop": Show(n.Action); break;
                case "fight": selected = n.Index; difficulty = 0; Show("fight"); break;
                case "buy": selected = n.Index; Show("confirm"); break;
                case "difficulty":
                    difficulty = n.Index;
                    Show("fight");
                    if (difficulty != 0) Notify("该难度暂未开放，当前为普通难度预览");
                    break;
                case "challenge": Notify(difficulty == 0 ? "破阵战斗接入中，敬请期待" : "该难度暂未开放"); break;
                case "later": Notify("暂未开放"); break;
                case "tactics":
                    // MainHud closes all active overlays before opening tactics.
                    panelRoot.gameObject.SetActive(false);
                    hud.OnTacticsClosed += ReturnFromTactics;
                    OnOpenTacticsRequested?.Invoke();
                    if (!hud.IsTacticsOpen) ReturnFromTactics();
                    break;
            }
        }

        void ReturnFromTactics()
        {
            hud.OnTacticsClosed -= ReturnFromTactics;
            panelRoot.gameObject.SetActive(true);
            Show("fight");
            hud.RefreshMovementLock();
        }

        void OnDestroy()
        {
            if (hud != null) hud.OnTacticsClosed -= ReturnFromTactics;
        }

        void Notify(string message)
        {
            CancelInvoke(nameof(HideToast));
            toast.text = message;
            toast.transform.parent.gameObject.SetActive(true);
            Invoke(nameof(HideToast), 2f);
        }

        void HideToast() => toast.transform.parent.gameObject.SetActive(false);
    }
}
