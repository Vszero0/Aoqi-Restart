using System;
using System.IO;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Plays the official Flash FightPower change burst VFX (fightpowereft_res.swf:
    /// Up_Res 27f flaming sweep + orange up-arrows / Down_Res 27f green down-arrows)
    /// anchored to the rightmost combat-power digit, matching official FightPowerView.as.
    /// Dynamically sliced Sprites are destroyed cleanly in Dispose().
    /// </summary>
    public sealed class FightPowerEffectPlayer : IDisposable
    {
        struct ClipData
        {
            public Sprite[] Frames;
            public float Fps;
            public float RelX, RelY, Width, Height;
        }

        readonly PetAssetCache cache;
        bool loaded;
        ClipData upClip, downClip;

        Image view;
        Sprite[] activeFrames;
        float activeFps = 24f;
        float elapsed;
        bool playing;

        public FightPowerEffectPlayer(PetAssetCache assetCache)
        {
            cache = assetCache;
        }

        void EnsureLoaded()
        {
            if (loaded || cache == null) return;
            loaded = true;
            string metaPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "tactics", "fight_power_eft.json");
            if (!File.Exists(metaPath)) return;
            var root = JObject.Parse(File.ReadAllText(metaPath));
            var effects = root["effects"];
            if (effects == null) return;
            upClip = LoadClip(effects["up"]);
            downClip = LoadClip(effects["down"]);
        }

        ClipData LoadClip(JToken tok)
        {
            if (tok == null) return default;
            var atlasSprite = cache.LoadExternalSprite("ui/tactics/" + (string)tok["atlas"]);
            if (atlasSprite == null || atlasSprite.texture == null) return default;
            var tex = atlasSprite.texture;
            var arr = (JArray)tok["frames"];
            var frames = new Sprite[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var f = arr[i];
                var rect = new Rect((int)f["x"], tex.height - (int)f["y"] - (int)f["h"], (int)f["w"], (int)f["h"]);
                frames[i] = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            return new ClipData
            {
                Frames = frames,
                Fps = (float?)tok["fps"] ?? 24f,
                RelX = (float)tok["relX"],
                RelY = (float)tok["relY"],
                Width = (float)tok["w"],
                Height = (float)tok["h"]
            };
        }

        public void Play(bool isUp, RectTransform parent, float anchorStageX, float anchorStageY)
        {
            if (parent == null) return;
            EnsureLoaded();
            var clip = isUp ? upClip : downClip;
            if (clip.Frames == null || clip.Frames.Length == 0) return;

            if (view == null)
            {
                var rt = CollectionAssetStore.Node(parent, "FightPowerVfx", 0, 0, clip.Width, clip.Height);
                view = rt.gameObject.AddComponent<Image>();
                view.raycastTarget = false;
            }
            else if (view.transform.parent != parent)
            {
                view.transform.SetParent(parent, false);
            }

            var vrt = view.rectTransform;
            vrt.anchorMin = vrt.anchorMax = vrt.pivot = new Vector2(0f, 1f);
            vrt.anchoredPosition = new Vector2(anchorStageX + clip.RelX, -(anchorStageY + clip.RelY));
            vrt.sizeDelta = new Vector2(clip.Width, clip.Height);
            vrt.SetAsLastSibling();

            activeFrames = clip.Frames;
            activeFps = clip.Fps > 0f ? clip.Fps : 24f;
            elapsed = 0f;
            playing = true;
            view.sprite = activeFrames[0];
            view.color = Color.white;
            view.enabled = true;
            view.gameObject.SetActive(true);
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (!playing || view == null || activeFrames == null) return;
            elapsed += Mathf.Max(0f, unscaledDeltaTime) * activeFps;
            int idx = (int)elapsed;
            if (idx >= activeFrames.Length)
            {
                Stop();
                return;
            }
            view.sprite = activeFrames[idx];
        }

        public void BringToFront()
        {
            if (view != null)
                view.rectTransform.SetAsLastSibling();
        }

        public void Stop()
        {
            playing = false;
            if (view != null)
            {
                view.enabled = false;
                view.gameObject.SetActive(false);
            }
        }

        public void Dispose()
        {
            Stop();
            if (view != null)
            {
                UnityEngine.Object.Destroy(view.gameObject);
                view = null;
            }
            DestroyClip(ref upClip);
            DestroyClip(ref downClip);
            loaded = false;
        }

        static void DestroyClip(ref ClipData clip)
        {
            if (clip.Frames != null)
            {
                foreach (var s in clip.Frames)
                    if (s != null) UnityEngine.Object.Destroy(s);
                clip.Frames = null;
            }
        }
    }
}
