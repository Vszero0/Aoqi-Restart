using System;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // Shared EvolutionPanelRes stage. The owner supplies the two snapshots and handles dismissal.
    internal sealed class PetEvolutionView : MonoBehaviour
    {
        readonly TextMeshProUGUI[] oldStats = new TextMeshProUGUI[8], newStats = new TextMeshProUGUI[8];
        PetAssetCache cache;
        PetIdleAnimator idle;
        Image pet, arrows, spin;
        Sprite[] arrowFrames, spinFrames;
        TextMeshProUGUI petName, petLevel;
        Material statMaterial;
        Vector2 foot, bounds;
        Button ok;
        Sprite normal, disabled;
        int fps, revealIndex, unlockIndex, afterId, lastFrame;
        float started;
        bool revealed;

        internal bool CanConfirm => ok.interactable;

        internal void Bind(PetAssetCache assets, JToken layout, Action confirm, bool battle)
        {
            cache = assets;
            var panel = layout["popups"]["pet_evolve"];
            string prefix = (string)layout["assetPrefix"];
            Sprite Load(string file) => cache.GetIcon(prefix + file);
            RectTransform Box(string key, JToken r) =>
                Node(transform, key, (float)r["x"], (float)r["y"], (float)r["w"], (float)r["h"]);

            Image Picture(string key)
            {
                var rect = panel[key];
                var image = Box(key, rect).gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                if (rect["png"] != null) image.sprite = Load((string)rect["png"]);
                return image;
            }

            Sprite[] Frames(string key)
            {
                var files = (JArray)panel[key]["frames"];
                var frames = new Sprite[files.Count];
                for (int i = 0; i < files.Count; i++)
                    if (files[i].Type != JTokenType.Null) frames[i] = Load((string)files[i]);
                return frames;
            }

            var background = Picture("bg");
            // Older external packs contain the arrows baked into the background.
            bool baked = background.sprite == null;
            if (baked) background.sprite = Load("pet_evolve_bg.png");
            background.enabled = background.sprite != null;
            pet = Picture("petPortraitRect");
            bounds = pet.rectTransform.sizeDelta;
            foot = pet.rectTransform.anchoredPosition + new Vector2(bounds.x * .5f, -bounds.y);
            idle = pet.gameObject.AddComponent<PetIdleAnimator>();
            spin = Picture("spin");
            arrows = Picture("arrows");
            spinFrames = Frames("spin");
            arrowFrames = baked ? new Sprite[1] : Frames("arrows");
            fps = (int)panel["fps"];
            revealIndex = (int)panel["revealIndex"];
            unlockIndex = battle ? spinFrames.Length - 1 : revealIndex;

            TextMeshProUGUI Label(string key, JToken rect, bool stat = false)
            {
                var label = Box(key, rect).gameObject.AddComponent<TextMeshProUGUI>();
                RuntimeChineseFont.ApplyCrispStyle(label, withOutline: false, withShadow: false);
                label.raycastTarget = false;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 16;
                label.fontSizeMax = 28;
                if (stat)
                {
                    label.color = new Color32(255, 255, 0, 255);
                    if (statMaterial == null)
                    {
                        statMaterial = new Material(label.fontSharedMaterial);
                        statMaterial.EnableKeyword("GLOW_ON");
                        statMaterial.SetColor("_GlowColor", new Color32(255, 153, 0, 255));
                        statMaterial.SetFloat("_GlowOuter", .38f);
                        statMaterial.SetFloat("_GlowPower", .75f);
                    }
                    label.fontSharedMaterial = statMaterial;
                }
                return label;
            }

            petName = Label("Name", panel["petNameRect"]);
            petLevel = Label("Level", panel["petLevelRect"]);
            for (int i = 0; i < oldStats.Length; i++)
            {
                oldStats[i] = Label($"Old{i}", panel["oldStatRects"][i], true);
                newStats[i] = Label($"New{i}", panel["newStatRects"][i], true);
            }

            var image = Picture("btnOk");
            normal = image.sprite;
            disabled = Load("evolution/ok_disabled.png") ?? normal;
            ok = image.gameObject.AddComponent<Button>();
            ok.targetGraphic = image;
            ok.transition = Selectable.Transition.None;
            ok.navigation = new Navigation { mode = Navigation.Mode.None };
            ok.onClick.AddListener(() => confirm());
            OfficialUiHoverManager.AttachJuicyButton(ok, 1.06f, .96f, 2, null, true, true, false);
        }

        internal void Play(int beforeId, int evolvedId, string name, int level, int[] before, int[] after)
        {
            afterId = evolvedId;
            petName.text = name;
            petLevel.text = $"lv.{level}";
            for (int i = 0; i < oldStats.Length; i++)
            {
                oldStats[i].text = before[i].ToString();
                newStats[i].text = after[i].ToString();
                newStats[i].enabled = false;
            }
            // Decode both clips before the clock starts so switching at showNewIcon cannot stall it.
            cache.GetIdleAnimation(afterId);
            ShowPet(beforeId);
            revealed = false;
            SetConfirm(false);
            started = Time.unscaledTime;
            lastFrame = -1;
            Update();
        }

        void ShowPet(int id) => idle.Play(pet, cache, id, foot, 2f, bounds.x, bounds.y);

        void SetConfirm(bool ready)
        {
            ok.interactable = ready;
            ok.image.raycastTarget = ready;
            ok.image.sprite = ready ? normal : disabled;
        }

        void Update()
        {
            int frame = Mathf.FloorToInt((Time.unscaledTime - started) * fps);
            if (frame == lastFrame) return;
            lastFrame = frame;
            arrows.sprite = arrowFrames[frame % arrowFrames.Length];
            arrows.enabled = arrows.sprite != null;
            spin.sprite = frame < spinFrames.Length ? spinFrames[frame] : null;
            spin.enabled = spin.sprite != null;
            if (!revealed && frame >= revealIndex)
            {
                revealed = true;
                ShowPet(afterId);
                foreach (var label in newStats) label.enabled = true;
            }
            if (!CanConfirm && frame >= unlockIndex) SetConfirm(true);
        }

        void OnDestroy()
        {
            if (statMaterial != null) Destroy(statMaterial);
        }
    }
}
