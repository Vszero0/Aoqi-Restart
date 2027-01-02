using System;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // Presentation only. Balances have already been committed by the owning service.
    internal sealed class CurrencyEffects : MonoBehaviour
    {
        const float DiamondEnter = .2f;
        const float DiamondHold = 1.5f;
        const float DiamondExit = .35f;

        readonly Sprite[] digits = new Sprite[10];
        readonly Lane diamonds = new(), gold = new();
        PlayerSaveProfile observed;
        long lastGold, lastDiamonds;
        Action finished;
        TextMeshProUGUI creditLabel;

        sealed class Lane
        {
            public RectTransform Root;
            public CanvasGroup Fade;
            public Image Icon;
            public TextMeshProUGUI Sign;
            public readonly Image[] Digits = new Image[19];
            public long Amount;
            public float Elapsed;
        }

        internal void Bind(RectTransform stage, PetAssetCache cache, TMP_FontAsset font, PlayerSaveProfile save)
        {
            for (int i = 0; i < digits.Length; i++)
                digits[i] = cache.LoadExternalSprite($"ui/diamond_task/classic/money_{i}.png")
                    ?? cache.LoadExternalSprite($"ui/diamond_task/classic/orange_{i}.png");
            Setup(diamonds, "Diamonds", "ui/diamond_task/diamond_icon.png");
            Setup(gold, "Gold", "ui/reward_modal/icon_gold.png");
            creditLabel = Node(diamonds.Root, "Reason", -250, -93, 500, 52).gameObject.AddComponent<TextMeshProUGUI>();
            creditLabel.font = font;
            creditLabel.fontSize = 32;
            creditLabel.alignment = TextAlignmentOptions.Center;
            RuntimeChineseFont.ApplyCrispStyle(creditLabel, withOutline: true, outlineColor: new Color32(24, 57, 111, 255));
            Observe(save);
            enabled = false;

            void Setup(Lane lane, string name, string path)
            {
                lane.Root = Node(stage, name + "Effect", 960, 405, 0, 0);
                lane.Fade = lane.Root.gameObject.AddComponent<CanvasGroup>();
                lane.Fade.blocksRaycasts = false;
                lane.Icon = Node(lane.Root, "Icon", 0, 0, 77, 77).gameObject.AddComponent<Image>();
                lane.Icon.preserveAspect = true;
                lane.Icon.sprite = cache.LoadExternalSprite(path);
                lane.Sign = Node(lane.Root, "Sign", 0, 0, 42, 60).gameObject.AddComponent<TextMeshProUGUI>();
                lane.Sign.font = font;
                lane.Sign.fontSize = 52;
                lane.Sign.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(lane.Sign, withOutline: true, outlineColor: new Color32(99, 37, 17, 255));
                lane.Root.gameObject.SetActive(false);
            }
        }

        internal void Observe(PlayerSaveProfile save)
        {
            if (save == null) return;
            long g = save.GetCurrency(CurrencyIds.Gold), d = save.GetCurrency(CurrencyIds.Diamond);
            if (ReferenceEquals(save, observed))
            {
                if (g < lastGold) Play(CurrencyIds.Gold, g - lastGold);
                if (d < lastDiamonds) Play(CurrencyIds.Diamond, d - lastDiamonds);
            }
            observed = save;
            lastGold = g;
            lastDiamonds = d;
        }

        internal bool TryShowMoney(RewardGrantResult result, Action onFinish)
        {
            if (result.Granted.Count == 0 || !result.Granted.TrueForAll(r => r.Source?.Type == RewardType.Currency &&
                    (r.Source.AssetId == CurrencyIds.Gold || r.Source.AssetId == CurrencyIds.Diamond))) return false;
            foreach (var record in result.Granted) Play(record.Source.AssetId, record.Source.Amount);
            finished += onFinish;
            return true;
        }

        internal void Play(string id, long amount, Action onFinish = null, string reason = "")
        {
            if (amount == 0) { onFinish?.Invoke(); return; }
            var lane = id == CurrencyIds.Diamond ? diamonds : gold;
            // Keep consecutive task claims readable as one total. Weekly receipts stand alone.
            bool diamondGain = lane == diamonds && amount > 0;
            bool merge = lane.Amount != 0 && (amount > 0) == (lane.Amount > 0) &&
                (diamondGain
                    ? lane.Elapsed < DiamondEnter + DiamondHold && creditLabel.text == reason && onFinish == null && finished == null
                    : lane.Elapsed < .32f);
            if (lane == diamonds) creditLabel.text = reason;
            lane.Amount = merge ? lane.Amount + amount : amount;
            lane.Elapsed = diamondGain && merge ? Mathf.Min(lane.Elapsed, DiamondEnter) : 0;
            finished += onFinish;
            lane.Root.gameObject.SetActive(true);
            lane.Root.SetAsLastSibling();
            string text = Math.Abs(lane.Amount).ToString();
            float x = -(text.Length * 28 + 105) * .5f;
            lane.Icon.rectTransform.anchoredPosition = new Vector2(x, 38);
            lane.Sign.text = amount > 0 ? "+" : "-";
            lane.Sign.color = amount > 0 ? new Color32(255, 226, 86, 255) : new Color32(255, 115, 100, 255);
            lane.Sign.rectTransform.anchoredPosition = new Vector2(x + 68, 30);
            for (int i = 0; i < lane.Digits.Length; i++)
            {
                if (i >= text.Length)
                {
                    if (lane.Digits[i] != null) lane.Digits[i].enabled = false;
                    continue;
                }
                var image = lane.Digits[i] ??= Node(lane.Root, "Digit", x + 105 + 28 * i, -22, 31, 44).gameObject.AddComponent<Image>();
                image.enabled = image.preserveAspect = true;
                image.rectTransform.anchoredPosition = new Vector2(x + 105 + 28 * i, 22);
                image.sprite = digits[text[i] - '0'];
                image.color = amount > 0 ? Color.white : new Color(1, .56f, .51f);
            }
            enabled = true;
            Tick(lane, 0);
        }

        void LateUpdate()
        {
            Tick(diamonds, Time.unscaledDeltaTime);
            Tick(gold, Time.unscaledDeltaTime);
            if (diamonds.Amount != 0 || gold.Amount != 0) return;
            enabled = false;
            var callback = finished;
            finished = null;
            callback?.Invoke();
        }

        // Original MoneyPanel timeline at 50 fps. A debit has a shorter downward exit.
        void Tick(Lane lane, float delta)
        {
            if (lane.Amount == 0) return;
            bool debit = lane.Amount < 0;
            lane.Elapsed += delta;
            bool diamondGain = lane == diamonds && !debit;
            float frame = lane.Elapsed * (debit ? 73 : 50);
            if (diamondGain)
            {
                // MoneyPanel settles on frame 5 and starts fading on frame 23.
                frame = lane.Elapsed < DiamondEnter + DiamondHold
                    ? 5 * Mathf.Clamp01(lane.Elapsed / DiamondEnter)
                    : 23 + 7 * (lane.Elapsed - DiamondEnter - DiamondHold) / DiamondExit;
            }
            if (frame >= (diamondGain ? 30 : 34))
            {
                lane.Amount = 0;
                lane.Root.gameObject.SetActive(false);
                return;
            }
            if (frame < 3) lane.Root.SetAsLastSibling();
            float top = (debit ? 186 : 405) + (lane == gold ? 83 : 0);
            float settle = Mathf.Clamp01(frame / 3);
            float y = debit ? top + frame * 1.7f : top + 44 * (1 - settle) - 12 * Mathf.Max(0, frame - 23);
            lane.Root.anchoredPosition = new Vector2(960, -y);
            lane.Root.localScale = Vector3.one * (debit ? .86f : .931f + .069f * settle - .05f * Mathf.Clamp01((frame - 3) / 2));
            if (diamondGain) lane.Root.localScale *= 1.18f;
            lane.Fade.alpha = 1 - Mathf.Clamp01((frame - 23) / 7);
        }
    }
}
