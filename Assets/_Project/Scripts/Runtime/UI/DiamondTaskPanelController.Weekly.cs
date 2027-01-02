using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed partial class DiamondTaskPanelController
    {
        DailyTaskClaimResult opening;
        RectTransform reveal, creditBlocker;
        Image chest, halo, rays;
        readonly Image[] sparks = new Image[16];
        Image[] guaranteed, lucky;
        TMP_Text luckyLabel;
        float revealTime;
        int lastRoll;

        void BuildReveal()
        {
            Sprite Fx(string key) => cache.LoadExternalSprite("ui/cosmetic_blindbox/classic/" + key + ".png");
            creditBlocker = Node(coreLayer, "WeeklyCredit", 0, 0, 1920, 1120);
            creditBlocker.gameObject.AddComponent<Image>().color = Color.clear;
            creditBlocker.gameObject.SetActive(false);
            reveal = Node(coreLayer, "WeeklyReveal", 0, 0, 1920, 1120);
            reveal.gameObject.AddComponent<Image>().color = new Color32(4, 12, 48, 224);
            rays = Art(reveal, "Rays", Fx("rays"), 480, 20, 960, 650);
            halo = Art(reveal, "Glow", Fx("glow"), 485, 30, 950, 780);
            chest = Art(reveal, "Chest", Load("weekly_chest"), 775, 215, 370, 328, true);
            foreach (var image in new[] { rays, halo, chest })
                OfficialUiHoverManager.CenterPivotWithoutMoving(image.rectTransform);
            var star = Fx("star");
            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i] = Art(reveal, "Spark", star, 0, 0, 56, 56, true);
                OfficialUiHoverManager.CenterPivotWithoutMoving(sparks[i].rectTransform);
            }
            Label(reveal, "每周宝箱", 680, 74, 560, 88, 58, Yellow, Blue);
            Art(reveal, "Diamond", diamond, 770, 551, 120, 120, true);
            guaranteed = Number(reveal, aqua, 897, 566, 229, 94, DailyDiamondTaskService.WeeklyChestDiamondReward);
            luckyLabel = Label(reveal, "幸运加赠", 606, 716, 313, 112, 52, Color.white, Blue);
            lucky = Number(reveal, orange, 906, 704, 354, 131, 0);
            Clickable(Art(reveal, "Skip", Fx("btn_skip"), 1480, 907, 264, 87, true), FinishReveal);
            reveal.gameObject.SetActive(false);
        }

        void StartReveal()
        {
            lastRoll = -1;
            revealTime = 0;
            reveal.SetAsLastSibling();
            reveal.gameObject.SetActive(true);
            TickReveal();
        }

        void TickReveal()
        {
            float t = revealTime;
            revealTime += Time.unscaledDeltaTime;
            if (t >= 2.85f) { FinishReveal(); return; }
            float land = Mathf.Clamp01(t / .32f);
            float burst = Mathf.Clamp01((t - 1.78f) / .8f);
            bool settled = t >= 1.78f;
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Min(1, burst * 2.6f));
            var color = opening.Bonus switch
            {
                99 => new Color32(255, 202, 54, 255),
                66 => new Color32(210, 127, 255, 255),
                48 => new Color32(73, 194, 255, 255),
                _ => new Color32(226, 247, 255, 255)
            };
            float shake = t > .75f && !settled ? Mathf.Sin(52 * t) * 5 : 0;
            chest.rectTransform.anchoredPosition = new Vector2(960, -379 + 330 * (1 - land) * (1 - land));
            chest.rectTransform.localEulerAngles = Vector3.forward * shake;
            chest.rectTransform.localScale = Vector3.one * (1 + .15f * pulse - .11f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - .32f) / .22f)));
            halo.color = settled ? color : new Color(.35f, .73f, 1, land * .67f);
            halo.rectTransform.localScale = Vector3.one * (1 + pulse * .6f);
            rays.color = halo.color;
            rays.rectTransform.localScale = Vector3.one * (land + .2f * burst);
            guaranteed[0].transform.parent.gameObject.SetActive(t >= .32f);
            luckyLabel.gameObject.SetActive(t >= .72f);
            luckyLabel.text = settled ? "幸运加赠 +" : "幸运加赠";
            luckyLabel.color = settled ? color : Color.white;
            lucky[0].transform.parent.gameObject.SetActive(t >= .72f);
            int number = settled ? opening.Bonus : DailyDiamondTaskService.BonusTiers[(int)(t * 16) % DailyDiamondTaskService.BonusTiers.Count];
            if (number != lastRoll) SetDigits(lucky, orange, lastRoll = number);
            for (int i = 0; i < sparks.Length; i++)
            {
                float angle = i * 2.4f + burst * .4f;
                float radius = (1 - (1 - burst) * (1 - burst)) * (350 + (i % 3) * 115);
                var rt = sparks[i].rectTransform;
                rt.anchoredPosition = new Vector2(960 + Mathf.Cos(angle) * radius, -389 + Mathf.Sin(angle) * radius * .64f);
                rt.localScale = Vector3.one * Mathf.Sin(Mathf.PI * burst) * (i % 2 == 0 ? .66f : 1);
                rt.localEulerAngles = Vector3.forward * (angle * 50 + burst * 240);
            }
        }

        void FinishReveal()
        {
            if (opening == null || !reveal.gameObject.activeSelf) return;
            var result = opening;
            reveal.gameObject.SetActive(false);
            creditBlocker.SetAsLastSibling();
            creditBlocker.gameObject.SetActive(true);
            Refresh();
            wallet.FlyFrom(new Vector2(960, -559));
            currency.Play(CurrencyIds.Diamond, result.DiamondsGranted, () =>
            {
                opening = null;
                creditBlocker.gameObject.SetActive(false);
                receipt?.Invoke(result.Supplies);
            });
            onChanged?.Invoke();
        }
    }
}
