using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class StarHuntPanelController
    {
        readonly Image[] mentorHalos = new Image[5];
        readonly Image[] lights = new Image[24];
        Flight[] flights;

        struct Flight
        {
            public Image Image;
            public Vector2 Start, End;
            public float Time;
        }

        static Vector2 Center(Transform parent, RectTransform target) =>
            parent.InverseTransformPoint(target.TransformPoint(target.rect.center));

        void BuildHuntEffects()
        {
            flights = new Flight[ui.Tray.Length];
            var parent = ui.HuntView.transform;
            var light = cache.GetIcon("maps/fx/starlight_avenue/fx_08_ground_sparkles_star.png");
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i] = Picture(parent, "Starlight", light);
                lights[i].transform.SetAsFirstSibling();
                lights[i].rectTransform.sizeDelta = Vector2.one * (40 + 10 * (i % 4));
            }
            for (int i = 0; i < ui.Mentors.Length; i++)
            {
                var portrait = (RectTransform)ui.Mentors[i].transform;
                var halo = mentorHalos[i] = Picture(parent, "LitAura", light);
                halo.transform.SetSiblingIndex(portrait.GetSiblingIndex());
                halo.rectTransform.sizeDelta = Vector2.one * portrait.rect.width * 2.35f;
                halo.rectTransform.localPosition = Center(parent, portrait);
                OfficialUiHoverManager.CenterPivotWithoutMoving(ui.Glows[i].rectTransform);
            }
        }

        void AnimateHunt()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < mentorHalos.Length; i++)
            {
                var halo = mentorHalos[i];
                if (!halo.enabled) continue;
                float wave = Mathf.Sin(now * 3.2f + i);
                halo.rectTransform.localScale = Vector3.one * (1 + .08f * wave);
                halo.canvasRenderer.SetAlpha(.75f + .24f * wave);
                var sign = ui.Glows[i];
                sign.rectTransform.localScale = Vector3.one * (1 + .045f * wave);
                sign.canvasRenderer.SetAlpha(.88f + .12f * wave);
            }

            for (int i = 0; i < lights.Length; i++)
            {
                var light = lights[i];
                float phase = Mathf.Repeat(now * (.24f + .025f * (i % 4)) + i * .38197f, 1);
                light.canvasRenderer.SetAlpha(Mathf.Sin(phase * Mathf.PI) * .82f);
                if (i < 15)
                {
                    int stage = i / 3;
                    light.enabled = mentorHalos[stage].enabled;
                    if (!light.enabled) continue;
                    float angle = now * 1.45f + i * 2.0944f;
                    float radius = mentorHalos[stage].rectTransform.rect.width * .215f;
                    light.rectTransform.localPosition = mentorHalos[stage].rectTransform.localPosition +
                        new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                }
                else
                {
                    light.rectTransform.localPosition = new Vector3(-865 + (i - 15) * 212 + 24 * Mathf.Sin(i + now),
                        -75 + (i * 137 % 405) + phase * 102);
                }
            }
            for (int i = 0; i < flights.Length; i++)
                if (flights[i].Image != null && flights[i].Image.enabled) MoveStar(i, now);
        }

        // Animate a non-interactive overlay so the tray and its hit areas stay fixed.
        void LaunchStar(int index, int stage, float delay = 0)
        {
            var parent = ui.HuntView.transform;
            var slot = ui.Tray[index];
            ref var flight = ref flights[index];
            if (flight.Image == null)
            {
                flight.Image = Picture(parent, "HuntReward", slot.Icon.sprite);
                flight.Image.preserveAspect = true;
                flight.Image.rectTransform.sizeDelta = slot.Icon.rectTransform.sizeDelta;
            }
            flight.Start = Center(parent, (RectTransform)ui.Mentors[stage].transform);
            flight.End = Center(parent, slot.Icon.rectTransform);
            flight.Time = Time.unscaledTime + delay;
            flight.Image.enabled = true;
            MoveStar(index, Time.unscaledTime);
        }

        void MoveStar(int i, float now)
        {
            var flight = flights[i];
            var slot = ui.Tray[i];
            float t = (now - flight.Time) / .52f;
            if (t >= 1)
            {
                flight.Image.enabled = false;
                slot.Icon.enabled = slot.Icon.sprite != null;
                slot.Label.enabled = true;
                return;
            }
            slot.Icon.enabled = slot.Label.enabled = false;
            flight.Image.sprite = slot.Icon.sprite;
            float progress = Mathf.SmoothStep(0, 1, t);
            float arc = 4 * progress * (1 - progress);
            flight.Image.rectTransform.localPosition = Vector2.Lerp(flight.Start, flight.End, progress) + Vector2.up * (145 * arc);
            flight.Image.rectTransform.localScale = Vector3.one * (Mathf.Clamp01(t * 7) + .35f * arc);
        }

        void FinishFlights()
        {
            for (int i = 0; i < flights.Length; i++)
                if (flights[i].Image != null && flights[i].Image.enabled) MoveStar(i, flights[i].Time + 1);
        }
    }
}
