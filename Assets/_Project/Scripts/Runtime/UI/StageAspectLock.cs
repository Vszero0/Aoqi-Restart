using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class StageAspectLock : MonoBehaviour
    {
        public const float TargetAspect = 1920f / 1120f;
        const float Epsilon = 0.0005f;
        static StageAspectLock instance;
        RectTransform left, right, top, bottom;
        int lastW, lastH;

        public static Rect ComputeViewportRect(int screenWidth, int screenHeight)
        {
            var full = new Rect(0f, 0f, 1f, 1f);
            if (screenWidth <= 0 || screenHeight <= 0) return full;
            float windowAspect = (float)screenWidth / screenHeight;
            if (Mathf.Abs(windowAspect - TargetAspect) <= Epsilon) return full;
            if (windowAspect > TargetAspect)
            {
                float widthNorm = TargetAspect / windowAspect;
                return new Rect((1f - widthNorm) * 0.5f, 0f, widthNorm, 1f);
            }
            float heightNorm = windowAspect / TargetAspect;
            return new Rect(0f, (1f - heightNorm) * 0.5f, 1f, heightNorm);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (!instance) new GameObject(nameof(StageAspectLock)).AddComponent<StageAspectLock>();
        }

        void Awake()
        {
            if (instance && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            var canvas = new GameObject("StageMatte", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;
            left = CreateBar(canvas, "LeftBar");
            right = CreateBar(canvas, "RightBar");
            top = CreateBar(canvas, "TopBar");
            bottom = CreateBar(canvas, "BottomBar");
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (instance == this) instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        void LateUpdate()
        {
            if (lastW != Screen.width || lastH != Screen.height) Apply();
        }

        void Apply()
        {
            lastW = Screen.width;
            lastH = Screen.height;
            Rect vp = ComputeViewportRect(lastW, lastH);
            var cam = Camera.main;
            if (cam && !cam.targetTexture) cam.rect = vp;

            // Overlay canvases can draw beyond the camera viewport, even after a URP clear.
            SetBar(left, Vector2.zero, new Vector2(vp.xMin, 1), vp.xMin > Epsilon);
            SetBar(right, new Vector2(vp.xMax, 0), Vector2.one, vp.xMax < 1f - Epsilon);
            SetBar(top, new Vector2(0, vp.yMax), Vector2.one, vp.yMax < 1f - Epsilon);
            SetBar(bottom, Vector2.zero, new Vector2(1, vp.yMin), vp.yMin > Epsilon);
        }

        static RectTransform CreateBar(Canvas canvas, string name)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(canvas.transform, false);
            image.raycastTarget = false;
            image.color = Color.black;
            return image.rectTransform;
        }

        static void SetBar(RectTransform bar, Vector2 min, Vector2 max, bool visible)
        {
            bar.anchorMin = min;
            bar.anchorMax = max;
            bar.offsetMin = bar.offsetMax = Vector2.zero;
            bar.gameObject.SetActive(visible);
        }
    }
}
