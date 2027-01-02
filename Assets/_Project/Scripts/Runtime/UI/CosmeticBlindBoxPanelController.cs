using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>ClothesBlindBox album with independent shuffled boxes and prize catalogue.</summary>
    public sealed class CosmeticBlindBoxPanelController : MonoBehaviour
    {
        const string AssetPrefix = "ui/cosmetic_blindbox/";
        static readonly Color Ink = new Color32(72, 54, 136, 255);
        static readonly Color Blue = new Color32(37, 102, 195, 255);
        static readonly Color Pink = new Color32(218, 73, 121, 255);

        sealed class Cell
        {
            public Image Frame, Stamp, Heart;
            public BlindBoxPreview Preview;
            public BlindBoxPoolEntry Entry;
            public TMP_Text Caption, Tag;
        }

        readonly Cell[] boxes = new Cell[CosmeticBlindBoxService.PoolCapacity];
        readonly Cell[] prizes = new Cell[CosmeticBlindBoxService.PoolCapacity];
        RectTransform root, coreLayer, confirmation, drawControls, restoreRoot;
        Image freeBadge, lockButton;
        DiamondUi diamonds;
        DiamondUi.Wallet wallet;
        DiamondUi.Price singleCost, allCost, spend, owned, after;
        RectTransform category, acquired;
        long quotedBalance;
        Button singleButton;
        Sprite disabledSingle;
        readonly Dictionary<string, Sprite> artwork = new();
        Sprite sealedBox, chosen, opened, slot, highlight;
        TMP_Text countdown, remaining, hint, caption, subtitle, prizeRole;
        TMP_Text question, emptyText, toast;
        BlindBoxPreview preview;
        CosmeticBlindBoxRevealOverlay reveal;
        PetAssetCache cache;
        PaperdollAssetStore store;
        WorldPlayerController player;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        Action onOpenDiamondTask, onChanged;
        string displayedDate, previewEntryKey;
        PlayerSaveProfile displayedSave;
        int selected = -1, quotedCount, quotedCost;
        float toastUntil, nextTick;

        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        PlayerSaveProfile Save => flow?.ActiveSave;
        PaperdollCatalog Catalog => store?.Catalog;

        internal void Bind(RectTransform stageRoot, PetAssetCache assets, PaperdollAssetStore paperdollStore,
            WorldPlayerController playerCtrl, TMP_FontAsset font, GameFlowManager gameFlow,
            Action openDiamondTaskCallback, Action changedCallback, DiamondUi currencyUi,
            Action<IReadOnlyList<BlindBoxDrawOutcome>> showReceipt)
        {
            diamonds = currencyUi;
            cache = assets;
            store = paperdollStore;
            player = playerCtrl;
            cnFont = font;
            flow = gameFlow;
            onOpenDiamondTask = openDiamondTaskCallback;
            onChanged = changedCallback;
            EnsureBound(stageRoot, showReceipt);
        }

        void EnsureBound(RectTransform stageRoot, Action<IReadOnlyList<BlindBoxDrawOutcome>> showReceipt)
        {
            if (root || !stageRoot || cache == null) return;
            root = Node(stageRoot, "CosmeticBlindBoxPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            var frame = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            Art(frame, "Album", Load("album"), 0, 0, 1920, 1120).raycastTarget = true;
            sealedBox = Load("sealed");
            chosen = Load("chosen");
            opened = Load("opened");
            slot = Load("slot");
            highlight = Load("highlight");

            Click(Art(coreLayer, "Close", Load("close"), 1791, 44, 96, 96), Close);
            var muted = new Color32(105, 83, 138, 255);
            Label(coreLayer, "距离刷新", 774, 57, 148, 68, 31, muted, bold: false);
            countdown = Label(coreLayer, "", 924, 57, 239, 68, 43, Ink);
            ActionButton(coreLayer, "tasks", 1495, 41, 274, () => { Close(); onOpenDiamondTask?.Invoke(); });

            var badge = diamonds.Plate(coreLayer, 194, 197, 328, 54);
            prizeRole = Label(badge, "", 9, 0, 310, 54, 31, Color.white);
            preview = new BlindBoxPreview(store, coreLayer, new Rect(48, 259, 620, 518));
            caption = Label(coreLayer, "", 65, 794, 586, 69, 50, Ink);
            category = diamonds.Plate(coreLayer, 0, 867, 184, 46, new Color32(236, 226, 255, 255));
            subtitle = Label(category, "", 10, 0, 164, 46, 27, muted);
            acquired = diamonds.Plate(coreLayer, 0, 867, 143, 46, new Color32(207, 249, 245, 255));
            Label(acquired, "已获得", 6, 0, 131, 46, 26, new Color32(21, 102, 112, 255));
            lockButton = ActionButton(coreLayer, "keep", 69, 930, 284, ToggleLock);
            restoreRoot = ActionButton(coreLayer, "restore", 363, 930, 284, () => ShowPreview(null)).rectTransform;
            BuildAlbum();
            BuildDrawControls();
            BuildConfirmation();
            reveal = gameObject.AddComponent<CosmeticBlindBoxRevealOverlay>();
            reveal.Bind(root, store, cnFont, Load, diamonds, HandleEquipFromReveal, showReceipt, () =>
            {
                Refresh();
                onChanged?.Invoke();
            });
            // Keep the balance visible while the reveal settles the purchase.
            wallet = diamonds.CreateWallet(root, 1204, 57);
        }

        void BuildAlbum()
        {
            Label(coreLayer, "今日剩余", 785, 218, 173, 65, 35, Ink);
            remaining = Label(coreLayer, "", 955, 218, 132, 65, 39, Pink);
            hint = Label(coreLayer, "", 1107, 218, 293, 65, 28, Ink);
            Label(coreLayer, "今日奖品", 1495, 235, 323, 56, 35, Ink);
            Label(coreLayer, "点击奖品预览，可保留 1 件至明日", 1459, 951, 398, 58, 22, Ink);
            var stamp = Load("won");
            var heart = Load("heart");
            for (int i = 0; i < boxes.Length; i++)
            {
                var box = boxes[i] = new Cell();
                box.Frame = Art(coreLayer, $"Box_{i}", sealedBox, 776 + i % 4 * 160, 299 + i / 4 * 169, 162, 174);
                box.Preview = new BlindBoxPreview(store, box.Frame.transform, new Rect(17, 20, 128, 128));
                Click(box.Frame, () => SelectBox(box.Entry));

                var prize = prizes[i] = new Cell();
                prize.Frame = Art(coreLayer, $"Prize_{i}", slot, 1455 + i % 3 * 136, 294 + i / 3 * 163, 136, 156);
                var rt = prize.Frame.rectTransform;
                prize.Preview = new BlindBoxPreview(store, rt, new Rect(11, 10, 114, 107));
                prize.Caption = Label(rt, "", 5, 119, 126, 32, 22, Color.white);
                var tag = diamonds.Plate(rt, 55, 4, 80, 34);
                prize.Tag = Label(tag, "", 5, 0, 70, 34, 22, Color.white);
                prize.Stamp = Art(rt, "Won", stamp, 15, 48, 108, 70);
                prize.Heart = Art(rt, "Keep", heart, 0, 0, 48, 44);
                Click(prize.Frame, () => { if (Current()) ShowPreview(prize.Entry); });
            }
        }

        void BuildDrawControls()
        {
            drawControls = Node(coreLayer, "Draw", 0, 0, 1920, 1120);
            const float width = 314;
            singleButton = ActionButton(drawControls, "single", 777, 851, width, OpenOne).GetComponent<Button>();
            disabledSingle = cache.LoadExternalGrayscaleSprite(AssetPrefix + "classic/btn_single.png");
            ActionButton(drawControls, "all", 1101, 851, width, AskOpenAll);
            freeBadge = Art(drawControls, "FirstFree", cache.LoadExternalSprite(AssetPrefix + "badge_free.png"),
                1001, 807, 95, 90, true);
            singleCost = new DiamondUi.Price(diamonds, drawControls, 934, 961, 217, 52);
            allCost = new DiamondUi.Price(diamonds, drawControls, 1258, 961, 217, 52);
            emptyText = Label(coreLayer, "", 818, 881, 572, 90, 32, Ink);
            toast = Label(coreLayer, "", 763, 133, 1000, 43, 27, Ink);
        }

        void BuildConfirmation()
        {
            confirmation = Node(coreLayer, "ConfirmAll", 0, 0, 1920, 1120);
            confirmation.gameObject.AddComponent<Image>().color = new Color32(12, 14, 52, 135);
            Art(confirmation, "Frame", Load("confirm"), 491, 226, 938, 673);
            Label(confirmation, "全部拆开", 742, 318, 436, 72, 46, new Color32(255, 240, 131, 255), Blue);
            question = Label(confirmation, "", 648, 388, 624, 55, 32, Color.white, Blue, bold: false);
            Label(confirmation, "本次消耗", 687, 456, 232, 72, 37, Color.white, Blue);
            spend = new DiamondUi.Price(diamonds, confirmation, 1079, 456, 296, 72);
            Label(confirmation, "当前拥有", 687, 545, 232, 55, 30, Color.white, Blue, bold: false);
            owned = new DiamondUi.Price(diamonds, confirmation, 1079, 545, 296, 55);
            Label(confirmation, "消耗后剩余", 687, 611, 232, 55, 30, Color.white, Blue, bold: false);
            after = new DiamondUi.Price(diamonds, confirmation, 1079, 611, 296, 55);
            ActionButton(confirmation, "ok", 669, 687, 282, ConfirmAll);
            ActionButton(confirmation, "back", 969, 687, 282, Cancel);
            Cancel();
        }

        public void Open()
        {
            if (!root || Save == null || Catalog == null) return;
            displayedDate = null;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            wallet.Set(Save.GetCurrency(CurrencyIds.Diamond), true);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (reveal.IsActive) reveal.Close();
            Cancel();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (reveal.IsActive) return reveal.TryHandleEscape();
            if (confirmation.gameObject.activeSelf) Cancel();
            else Close();
            return true;
        }

        void Update()
        {
            if (!IsOpen || Save == null) return;
            if (Time.unscaledTime >= toastUntil && toast.gameObject.activeSelf) toast.gameObject.SetActive(false);
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + .25f;
            if (Current()) UpdateClock();
        }

        void UpdateClock()
        {
            var left = CosmeticBlindBoxService.TimeUntilMidnight();
            countdown.text = $"<mspace=0.6em>{left.Hours:D2}:{left.Minutes:D2}:{left.Seconds:D2}</mspace>";
        }

        // Reject stale input, including a purchase quoted for yesterday's pool.
        bool Current()
        {
            if (!IsOpen || Save == null || reveal.IsActive) return false;
            if (Save == displayedSave && displayedDate == CosmeticBlindBoxService.LocalDateKey(DateTime.Now)) return true;
            Refresh();
            Notify("今日奖池已刷新");
            return false;
        }

        public void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        public void Refresh()
        {
            if (!root || Save == null || Catalog == null) return;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog);
            var entries = data.PoolEntries;
            if (displayedSave != Save || displayedDate != data.PoolDate)
            {
                Cancel();
                toast.gameObject.SetActive(false);
                displayedSave = Save;
                displayedDate = data.PoolDate;
                selected = -1;
                previewEntryKey = (entries.FirstOrDefault(e => !e.Opened) ?? entries.FirstOrDefault())?.EntryKey;
                flow.SaveActive();
            }

            int left = CosmeticBlindBoxService.RemainingUnopenedCount(data);
            wallet.Set(Save.GetCurrency(CurrencyIds.Diamond));
            remaining.text = $"{left} / {entries.Count}";
            UpdateClock();
            if (!entries.Exists(e => !e.Opened && e.BoxIndex == selected)) selected = -1;
            for (int i = 0; i < boxes.Length; i++)
            {
                var box = boxes[i];
                var entry = entries.Find(e => e.BoxIndex == i);
                box.Entry = entry;
                box.Frame.gameObject.SetActive(entry != null);
                if (entry != null)
                {
                    box.Preview.Show(entry.Opened ? entry : null);
                }

                var prize = prizes[i];
                prize.Frame.gameObject.SetActive(i < entries.Count);
                prize.Entry = i < entries.Count ? entries[i] : null;
                if (prize.Entry == null) continue;
                prize.Preview.Show(prize.Entry);
                prize.Caption.text = BlindBoxPreview.NameOf(Catalog, prize.Entry);
                bool featured = prize.Entry.Role is BlindBoxRole.Grand or BlindBoxRole.Featured;
                prize.Tag.transform.parent.gameObject.SetActive(featured);
                prize.Tag.text = prize.Entry.Role == BlindBoxRole.Grand ? "大奖" : "精选";
                prize.Tag.color = TierColor(prize.Entry.Rarity);
                prize.Stamp.enabled = prize.Entry.Opened;
                prize.Heart.enabled = data.LockedEntryKey == prize.Entry.EntryKey;
            }
            ShowPreview(entries.Find(e => e.EntryKey == previewEntryKey));
            drawControls.gameObject.SetActive(left > 0);
            emptyText.gameObject.SetActive(left == 0);
            emptyText.text = left == 0 && CosmeticBlindBoxService.IsCollectionComplete(Save, Catalog) ? "本版本外观已全部收集" : "今日盲盒已全部拆开，明天再来吧！";
            RefreshSelection();
            freeBadge.enabled = !data.FreeDrawUsed;
            singleCost.Set(CosmeticBlindBoxService.NextSingleDrawCost(data), "今日首次免费");
            allCost.Set(CosmeticBlindBoxService.DrawAllCost(data), "免费");
        }

        static Color TierColor(BlindBoxRarity rarity) => rarity switch
        {
            BlindBoxRarity.Legendary => new Color32(255, 230, 87, 255),
            BlindBoxRarity.Epic => new Color32(255, 182, 102, 255),
            BlindBoxRarity.Rare => new Color32(233, 183, 255, 255),
            _ => new Color32(156, 225, 255, 255)
        };

        void ShowPreview(BlindBoxPoolEntry entry)
        {
            previewEntryKey = entry?.EntryKey;
            preview.Show(entry, Save);
            prizeRole.transform.parent.gameObject.SetActive(entry != null);
            if (entry != null)
            {
                prizeRole.text = $"{CosmeticBlindBoxService.RoleName(entry.Role)}  ·  {CosmeticBlindBoxService.RarityName(entry.Rarity)}";
                prizeRole.color = TierColor(entry.Rarity);
            }
            bool canKeep = entry != null && !entry.Opened;
            caption.text = entry != null ? BlindBoxPreview.NameOf(Catalog, entry) : Save.PlayerName;
            caption.color = entry?.Rarity switch
            {
                BlindBoxRarity.Legendary => Color.white,
                BlindBoxRarity.Epic => new Color32(176, 69, 13, 255),
                BlindBoxRarity.Rare => new Color32(122, 43, 180, 255),
                _ => Ink
            };
            caption.enableVertexGradient = entry?.Rarity == BlindBoxRarity.Legendary;
            var gold = new Color32(215, 124, 12, 255);
            var amber = new Color32(123, 51, 7, 255);
            caption.colorGradient = new VertexGradient(gold, gold, amber, amber);
            subtitle.text = entry == null ? "当前穿搭" : entry.Subtitle;
            bool won = entry?.Opened == true;
            float width = entry?.Kind == BlindBoxRewardKind.Suit ? 318 : 184;
            float x = 358 - (width + (won ? 157 : 0)) / 2;
            category.sizeDelta = new Vector2(width, 46);
            subtitle.rectTransform.sizeDelta = new Vector2(width - 20, 46);
            category.anchoredPosition = new Vector2(x, -867);
            acquired.anchoredPosition = new Vector2(x + width + 14, -867);
            acquired.gameObject.SetActive(won);
            lockButton.gameObject.SetActive(canKeep);
            lockButton.sprite = Load(canKeep && Save.CosmeticBlindBox.LockedEntryKey == previewEntryKey ? "btn_release" : "btn_keep");
            restoreRoot.gameObject.SetActive(entry != null);
            restoreRoot.anchoredPosition = new Vector2(canKeep ? 363 : 216, -930);
            foreach (var prize in prizes)
                prize.Frame.sprite = entry != null && entry == prize.Entry ? highlight : slot;
        }

        void ToggleLock()
        {
            if (!Current()) return;
            if (!CosmeticBlindBoxService.TryToggleLock(Save, Catalog, previewEntryKey, out bool keep, out string error))
            {
                Notify(error);
                return;
            }
            flow.SaveActive();
            Refresh();
            Notify(keep ? "已保留至明日，选另一件可替换" : "已取消保留");
        }

        void SelectBox(BlindBoxPoolEntry entry)
        {
            if (!Current() || entry == null) return;
            if (entry.Opened) { ShowPreview(entry); return; }
            selected = selected == entry.BoxIndex ? -1 : entry.BoxIndex;
            RefreshSelection();
        }

        void RefreshSelection()
        {
            foreach (var box in boxes)
                if (box.Entry != null)
                    box.Frame.sprite = box.Entry.Opened ? opened : box.Entry.BoxIndex == selected ? chosen : sealedBox;
            bool ready = selected >= 0;
            singleButton.interactable = ready;
            singleButton.image.raycastTarget = ready;
            singleButton.image.sprite = ready ? Load("btn_single") : disabledSingle;
            singleButton.GetComponent<UiHoverJuicyButton>().enabled = ready;
            hint.text = !drawControls.gameObject.activeSelf ? "已全部获得" : ready ? "再点一次取消选择" : "请先选择一个盲盒";
        }

        void OpenOne()
        {
            if (!Current() || selected < 0) return;
            var quote = CosmeticBlindBoxService.QuoteBox(Save, selected);
            if (quote == null) { Refresh(); return; }
            if (quote.DiamondCost > Save.GetCurrency(CurrencyIds.Diamond))
            {
                wallet.Insufficient();
                Notify($"拆开需要 {quote.DiamondCost} 钻石，点击「钻石任务」可赚取钻石");
                return;
            }
            var origin = new Vector2(857 + selected % 4 * 160, 386 + selected / 4 * 169);
            toast.gameObject.SetActive(false);
            reveal.AwaitOpen(origin, quote.DiamondCost, () => ConfirmOne(quote));
        }

        BlindBoxDrawOutcome ConfirmOne(BlindBoxDrawQuote quote)
        {
            if (!CosmeticBlindBoxService.TryOpenBox(Save, Catalog, quote, out var outcome, out string error))
            {
                reveal.Close();
                if (Save != null && quote.DiamondCost > Save.GetCurrency(CurrencyIds.Diamond)) wallet.Insufficient();
                Notify(error);
                return null;
            }
            selected = -1;
            flow.SaveActive();
            return outcome;
        }

        void AskOpenAll()
        {
            if (!Current()) return;
            var data = Save.CosmeticBlindBox;
            quotedCount = CosmeticBlindBoxService.RemainingUnopenedCount(data);
            quotedCost = CosmeticBlindBoxService.DrawAllCost(data);
            if (quotedCount == 0) { Refresh(); return; }
            quotedBalance = Save.GetCurrency(CurrencyIds.Diamond);
            if (quotedCost > quotedBalance)
            {
                wallet.Insufficient();
                Notify($"全部拆开需要 {quotedCost} 钻石，点击「钻石任务」可赚取钻石");
                return;
            }
            question.text = $"将拆开剩余 <b><color=#FFF086>{quotedCount}</color></b> 个盲盒";
            spend.Set(quotedCost, "免费");
            owned.Set(quotedBalance);
            after.Set(quotedBalance - quotedCost);
            confirmation.gameObject.SetActive(true);
        }

        void Cancel() => confirmation.gameObject.SetActive(false);

        void ConfirmAll()
        {
            if (!confirmation.gameObject.activeSelf || !Current()) return;
            Cancel();
            var now = DateTime.Now;
            var data = CosmeticBlindBoxService.EnsureDailyPool(Save, Catalog, now);
            if (displayedDate != data.PoolDate || quotedCount != CosmeticBlindBoxService.RemainingUnopenedCount(data)
                || quotedCost != CosmeticBlindBoxService.DrawAllCost(data) || quotedBalance != Save.GetCurrency(CurrencyIds.Diamond))
            {
                Refresh();
                Notify("奖池或钻石余额已变动，请重新确认");
                return;
            }
            if (!CosmeticBlindBoxService.TryOpenAllRemaining(Save, Catalog, out var outcomes, out _, out string error, now))
            {
                Notify(error);
                return;
            }
            selected = -1;
            toast.gameObject.SetActive(false);
            flow.SaveActive();
            reveal.PlayReveal(outcomes, new Vector2(1098, 555));
        }

        bool HandleEquipFromReveal(BlindBoxPoolEntry entry)
        {
            if (Save == null || Catalog == null) return false;
            bool ok = CosmeticBlindBoxService.TryEquipOutcome(Save, Catalog, entry, id => store.Skin(id));
            if (ok)
            {
                flow.SaveActive();
                if (entry.Kind is BlindBoxRewardKind.LoadingPoster or BlindBoxRewardKind.BattleBackground)
                    PreBattleLoadoutService.NotifyEquipped();
                else player?.RefreshAppearanceFromSave();
                onChanged?.Invoke();
            }
            return ok;
        }

        void Notify(string message)
        {
            toast.text = message;
            toastUntil = Time.unscaledTime + 3f;
            toast.gameObject.SetActive(true);
        }

        Sprite Load(string name)
        {
            if (!artwork.TryGetValue(name, out var sprite))
                artwork[name] = sprite = cache.LoadExternalSprite(AssetPrefix + "classic/" + name + ".png",
                    keepReadable: name is "base" or "lid");
            return sprite;
        }

        // Outlined lettering is baked at 2x with the same Flash button for every action.
        Image ActionButton(Transform parent, string key, float x, float y, float width, Action callback)
        {
            var image = Art(parent, key, Load("btn_" + key), x, y, width, width * 116f / 314f);
            Click(image, callback);
            return image;
        }

        static Image Art(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, bool fit = false)
        {
            var image = Node(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = fit;
            image.raycastTarget = false;
            return image;
        }

        TMP_Text Label(Transform parent, string text, float x, float y, float w, float h,
            float size, Color color, Color? outline = null, bool bold = true)
        {
            var label = Node(parent, "Text", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = cnFont;
            RuntimeChineseFont.ApplyCrispStyle(label, useBoldFace: bold, withOutline: outline.HasValue,
                outlineColor: outline, outlineWidth: .08f, withShadow: false);
            label.text = text;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = size;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * .6f;
            label.raycastTarget = false;
            return label;
        }

        static void Click(Image image, Action action)
        {
            var button = image.gameObject.AddComponent<Button>();
            image.raycastTarget = true;
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => action());
            OfficialUiHoverManager.AttachJuicyButton(button, 1.04f, .96f, 0f, null,
                centerPivot: false, brightOnHover: true, preserveAspect: image.preserveAspect);
        }
    }
}
