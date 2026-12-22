using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Plays the official Flash scene-name broadcast when entering a main-city map.
    /// The shared banner plate and per-map name art are composited at runtime and
    /// driven by per-frame transform/alpha data exported from the official SWF timeline.
    /// </summary>
    public sealed class SceneNameBroadcastController : MonoBehaviour
    {
        const string AssetFolder = "ui/scene_name_movies";
        const float StartDelay = 0.5f;

        static readonly HashSet<string> BroadcastMaps = new()
        {
            "aoqi_square", "commercial_street", "stargod_hall", "pet_hospital",
            "pet_center", "ares_hall", "summon_sanctuary", "starlight_avenue"
        };

        enum PlayMode { Movie, NewMovie }

        RectTransform bandRect;
        RectTransform textRect;
        Image bandImage;
        Image textImage;
        Texture2D bandTexture;
        Texture2D textTexture;
        Sprite bandSprite;
        Sprite textSprite;

        PlayMode mode;
        float fps = 60f;
        float elapsed;
        float startDelayRemaining;
        bool playing;
        float bandOffsetX;
        float bandOffsetY;
        float bandY;
        float textY;
        readonly List<float[]> frames = new();

        public static SceneNameBroadcastController Create(RectTransform stage)
        {
            if (stage == null) return null;
            var existing = stage.Find("SceneNameBroadcast");
            if (existing != null)
            {
                var found = existing.GetComponent<SceneNameBroadcastController>();
                if (found != null) return found;
            }

            var go = new GameObject("SceneNameBroadcast", typeof(RectTransform));
            go.transform.SetParent(stage, false);
            go.transform.SetSiblingIndex(0);
            var rootRt = (RectTransform)go.transform;
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            var ctrl = go.AddComponent<SceneNameBroadcastController>();
            ctrl.bandImage = CreateChildImage(rootRt, "Band", out ctrl.bandRect);
            ctrl.textImage = CreateChildImage(rootRt, "Text", out ctrl.textRect);
            return ctrl;
        }

        static Image CreateChildImage(RectTransform parent, string name, out RectTransform rect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = false;
            img.enabled = false;
            return img;
        }

        public void Play(string mapId)
        {
            StopAndRelease();
            if (string.IsNullOrEmpty(mapId) || !BroadcastMaps.Contains(mapId)) return;

            string baseDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), AssetFolder);
            string jsonPath = Path.Combine(baseDir, mapId + ".json");
            if (!File.Exists(jsonPath))
            {
                Debug.LogWarning($"[SceneNameBroadcast] Missing broadcast meta: {jsonPath}");
                return;
            }

            try
            {
                var meta = JObject.Parse(File.ReadAllText(jsonPath));
                string modeName = (string)meta["mode"] ?? "movie";
                mode = modeName == "new_movie" ? PlayMode.NewMovie : PlayMode.Movie;
                fps = Mathf.Max(1f, (float?)meta["fps"] ?? 60f);
                string bandFile = (string)meta["band"] ?? (mode == PlayMode.Movie ? "band_movie.png" : "band_new.png");
                string textFile = (string)meta["text"] ?? mapId + ".png";

                bandTexture = LoadTexture(Path.Combine(baseDir, bandFile));
                textTexture = LoadTexture(Path.Combine(baseDir, textFile));
                if (bandTexture == null || textTexture == null)
                {
                    ReleaseAssets();
                    return;
                }

                bandSprite = Sprite.Create(bandTexture, new Rect(0f, 0f, bandTexture.width, bandTexture.height),
                    new Vector2(0.5f, 0.5f), 100f);
                textSprite = Sprite.Create(textTexture, new Rect(0f, 0f, textTexture.width, textTexture.height),
                    new Vector2(0.5f, 0.5f), 100f);
                bandImage.sprite = bandSprite;
                textImage.sprite = textSprite;
                bandRect.sizeDelta = bandSprite.rect.size;
                textRect.sizeDelta = textSprite.rect.size;

                if (mode == PlayMode.Movie)
                {
                    bandOffsetX = (float?)meta["bandOffsetX"] ?? 0f;
                    bandOffsetY = (float?)meta["bandOffsetY"] ?? 0f;
                }
                else
                {
                    bandY = (float?)meta["bandY"] ?? 0f;
                    textY = (float?)meta["textY"] ?? 0f;
                }

                var frameArray = meta["frames"] as JArray;
                if (frameArray != null)
                {
                    for (int i = 0; i < frameArray.Count; i++)
                    {
                        var row = frameArray[i] as JArray;
                        if (row == null) continue;
                        var values = new float[row.Count];
                        for (int j = 0; j < row.Count; j++)
                            values[j] = (float)row[j];
                        frames.Add(values);
                    }
                }
                if (frames.Count == 0)
                {
                    ReleaseAssets();
                    return;
                }

                elapsed = 0f;
                startDelayRemaining = StartDelay;
                playing = true;
                bandImage.enabled = false;
                textImage.enabled = false;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SceneNameBroadcast] Failed to load '{mapId}': {e.Message}");
                ReleaseAssets();
            }
        }

        static Texture2D LoadTexture(string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[SceneNameBroadcast] Missing broadcast image: {path}");
                return null;
            }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path), true))
            {
                Destroy(tex);
                Debug.LogWarning($"[SceneNameBroadcast] Invalid broadcast image: {path}");
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }

        void Update()
        {
            if (!playing) return;

            // Wait briefly after entering the map before starting the broadcast.
            if (startDelayRemaining > 0f)
            {
                startDelayRemaining -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                if (startDelayRemaining > 0f) return;
                ApplyAt(0f);
                bandImage.enabled = true;
                textImage.enabled = true;
                return;
            }

            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float frameTime = elapsed * fps;
            if (frameTime >= frames.Count - 1)
            {
                Finish();
                return;
            }
            ApplyAt(frameTime);
        }

        void ApplyAt(float frameTime)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(frameTime), 0, frames.Count - 1);
            int next = Mathf.Min(i + 1, frames.Count - 1);
            float t = Mathf.Clamp01(frameTime - i);
            float[] a = frames[i];
            float[] b = frames[next];

            if (mode == PlayMode.Movie)
            {
                float x = Mathf.Lerp(a[0], b[0], t);
                float y = Mathf.Lerp(a[1], b[1], t);
                float s = Mathf.Lerp(a[2], b[2], t);
                float alpha = Mathf.Lerp(a[3], b[3], t);
                bandRect.anchoredPosition = new Vector2(x + bandOffsetX * s, -(y + bandOffsetY * s));
                bandRect.localScale = new Vector3(s, s, 1f);
                textRect.anchoredPosition = new Vector2(x, -y);
                textRect.localScale = new Vector3(s, s, 1f);
                var c = new Color(1f, 1f, 1f, alpha);
                bandImage.color = c;
                textImage.color = c;
            }
            else
            {
                float bx = Mathf.Lerp(a[0], b[0], t);
                float tx = Mathf.Lerp(a[1], b[1], t);
                bandRect.anchoredPosition = new Vector2(bx, -bandY);
                textRect.anchoredPosition = new Vector2(tx, -textY);
                bandRect.localScale = Vector3.one;
                textRect.localScale = Vector3.one;
                bandImage.color = Color.white;
                textImage.color = Color.white;
            }
        }

        void Finish()
        {
            playing = false;
            ReleaseAssets();
        }

        void StopAndRelease()
        {
            playing = false;
            startDelayRemaining = 0f;
            ReleaseAssets();
        }

        void ReleaseAssets()
        {
            if (bandImage != null)
            {
                bandImage.enabled = false;
                bandImage.sprite = null;
            }
            if (textImage != null)
            {
                textImage.enabled = false;
                textImage.sprite = null;
            }
            if (bandSprite != null)
            {
                Destroy(bandSprite);
                bandSprite = null;
            }
            if (textSprite != null)
            {
                Destroy(textSprite);
                textSprite = null;
            }
            if (bandTexture != null)
            {
                Destroy(bandTexture);
                bandTexture = null;
            }
            if (textTexture != null)
            {
                Destroy(textTexture);
                textTexture = null;
            }
            frames.Clear();
        }

        void OnDestroy()
        {
            StopAndRelease();
        }
    }
}
