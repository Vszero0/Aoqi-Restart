using System;
using System.Collections.Generic;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed partial class UserCardPanelController
    {
        readonly StageMotion[] stageMotions = new StageMotion[63];

        void OnDestroy() => ClearStageMotions();

        void ClearStageMotions()
        {
            for (int i = 0; i < stageMotions.Length; i++)
            {
                stageMotions[i]?.Dispose();
                stageMotions[i] = null;
            }
        }

        void SyncStageMotions()
        {
            for (int i = 0; i < stageMotions.Length; i++)
            {
                var part = usingHdSkinView ? svParts[i] : null;
                var clip = part == null ? null : ui.Store.MotionFor(svMetas[i], part);
                // Preserve the clock when a different slot changes or the drawer redraws.
                if (stageMotions[i]?.Clip == clip) continue;
                stageMotions[i]?.Dispose();
                stageMotions[i] = clip == null ? null :
                    new StageMotion(stageLayers[i], clip, ui.Store.MotionPath(svMetas[i], part));
            }
        }

        // Stream local atlas pages separately from the permanent icon cache.
        // A long entrance can use dozens of pages that will never be needed again.
        sealed class StageMotion : IDisposable
        {
            sealed class Page : IDisposable
            {
                public UnityWebRequest Request;
                public Texture2D Texture;
                public int LastUse;

                public void Dispose()
                {
                    Request?.Dispose();
                    if (Texture) Destroy(Texture);
                }
            }

            public readonly PaperdollMotion Clip;
            readonly Image anchor;
            readonly RawImage[] layers;
            readonly string path;
            readonly Dictionary<int, Page> pages = new();
            readonly List<int> expired = new();
            double start, waitBegan;
            int drawn = -1, waiting = -1;
            bool failed;

            public StageMotion(Image anchor, PaperdollMotion clip, string path)
            {
                this.anchor = anchor;
                this.path = path;
                Clip = clip;
                layers = new RawImage[clip.Tracks.Length];
                anchor.enabled = false;
                anchor.rectTransform.anchoredPosition = Vector2.zero;
                for (int i = 0; i < layers.Length; i++)
                {
                    layers[i] = Node(anchor.transform, "Track_" + i, 0, 0, 0, 0).gameObject.AddComponent<RawImage>();
                    layers[i].raycastTarget = layers[i].enabled = false;
                }
            }

            bool Prepare(int tick)
            {
                bool ready = true;
                for (int ahead = 0; ahead <= 4; ahead++)
                for (int i = 0; i < layers.Length; i++)
                {
                    var cell = Clip.FrameAt(i, tick + ahead);
                    if (cell == null) continue;
                    int index = cell[0];
                    if (!pages.TryGetValue(index, out var page))
                    {
                        string uri = new Uri($"{path}_{index}.png").AbsoluteUri;
                        var request = UnityWebRequestTexture.GetTexture(uri, true);
                        request.SendWebRequest();
                        pages.Add(index, page = new Page { Request = request });
                    }
                    page.LastUse = tick;
                    if (ahead != 0 || page.Texture) continue;
                    if (!page.Request.isDone) { ready = false; continue; }
                    if (page.Request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning($"装扮动画图集加载失败，使用静态图 {path}_{index}.png");
                        failed = true;
                        Dispose();
                        return false;
                    }
                    page.Texture = DownloadHandlerTexture.GetContent(page.Request);
                    page.Texture.wrapMode = TextureWrapMode.Clamp;
                    page.Request.Dispose();
                    page.Request = null;
                }
                return ready;
            }

            public bool Draw()
            {
                if (failed) return false;
                double now = Time.unscaledTimeAsDouble;
                int tick = waiting >= 0 ? waiting : drawn < 0 ? 0 : (int)((now - start) * PaperdollMotion.Fps);
                if (tick == drawn) return true;
                // Slow storage must not skip the entrance or queue unbounded prefetches.
                if (!Prepare(tick))
                {
                    if (waiting < 0) { waiting = tick; waitBegan = now; }
                    return !failed;
                }
                if (drawn < 0) start = now;
                else if (waiting >= 0) start += now - waitBegan;
                waiting = -1;
                drawn = tick;
                for (int i = 0; i < layers.Length; i++)
                {
                    var cell = Clip.FrameAt(i, tick);
                    var layer = layers[i];
                    layer.enabled = cell != null;
                    if (cell == null) { layer.texture = null; continue; }
                    var tex = pages[cell[0]].Texture;
                    layer.texture = tex;
                    layer.uvRect = new Rect((float)cell[1] / tex.width, 1f - (float)(cell[2] + cell[4]) / tex.height,
                        (float)cell[3] / tex.width, (float)cell[4] / tex.height);
                    layer.rectTransform.sizeDelta = new Vector2(cell[3], cell[4]);
                    layer.rectTransform.anchoredPosition = new Vector2(cell[5], -cell[6]);
                }

                expired.Clear();
                foreach (var entry in pages)
                    if (entry.Value.LastUse < tick - 3) expired.Add(entry.Key);
                foreach (int key in expired)
                {
                    pages[key].Dispose();
                    pages.Remove(key);
                }
                return true;
            }

            public void Dispose()
            {
                foreach (var layer in layers)
                    if (layer) { layer.enabled = false; Destroy(layer.gameObject); }
                foreach (var page in pages.Values) page.Dispose();
                pages.Clear();
            }
        }
    }
}
