using System;
using Aoqi.Runtime.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class StageAspectLock : MonoBehaviour
    {
        // Elastic zero-black-bar band: native 12:7 Flash stage (1920x1120) up to standard 16:9 (1920x1080).
        public const float MinAspect = 1920f / 1120f;
        public const float MaxAspect = 16f / 9f;
        public const float TargetAspect = MaxAspect;
        const float Epsilon = 0.0005f;

        static StageAspectLock instance;
        public static event Action OnViewportChanged;

        RectTransform left, right, top, bottom;
        int lastW, lastH;

        public static Rect ComputeViewportRect(int screenWidth, int screenHeight)
        {
            var full = new Rect(0f, 0f, 1f, 1f);
            if (screenWidth <= 0 || screenHeight <= 0) return full;
            float windowAspect = (float)screenWidth / screenHeight;
            if (windowAspect >= MinAspect - Epsilon && windowAspect <= MaxAspect + Epsilon)
                return full;

            if (windowAspect > MaxAspect)
            {
                float widthNorm = MaxAspect / windowAspect;
                return new Rect((1f - widthNorm) * 0.5f, 0f, widthNorm, 1f);
            }

            float heightNorm = windowAspect / MinAspect;
            return new Rect(0f, (1f - heightNorm) * 0.5f, 1f, heightNorm);
        }

        public static float ComputeWorldCameraOrthoSize(int screenWidth, int screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0) return WorldPlayerController.StageHalfH;
            Rect vp = ComputeViewportRect(screenWidth, screenHeight);
            float effW = screenWidth * vp.width;
            float effH = Mathf.Max(1f, screenHeight * vp.height);
            float effAspect = effW / effH;
            return Mathf.Clamp(WorldPlayerController.StageHalfW / effAspect, 5.4f, WorldPlayerController.StageHalfH);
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
            if ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
                && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                DisplaySettingsService.ToggleFullscreen();
            }

            if (lastW != Screen.width || lastH != Screen.height) Apply();
        }

        public static void ForceRefresh()
        {
            if (instance != null) instance.Apply();
        }

        void Apply()
        {
            lastW = Screen.width;
            lastH = Screen.height;
            Rect vp = ComputeViewportRect(lastW, lastH);
            var cam = Camera.main;
            if (cam && !cam.targetTexture)
            {
                cam.rect = vp;
                if (cam.orthographic && FindObjectOfType<WorldMapController>() != null)
                    cam.orthographicSize = ComputeWorldCameraOrthoSize(lastW, lastH);
            }

            // Overlay canvases can draw beyond the camera viewport, even after a URP clear.
            SetBar(left, Vector2.zero, new Vector2(vp.xMin, 1), vp.xMin > Epsilon);
            SetBar(right, new Vector2(vp.xMax, 0), Vector2.one, vp.xMax < 1f - Epsilon);
            SetBar(top, new Vector2(0, vp.yMax), Vector2.one, vp.yMax < 1f - Epsilon);
            SetBar(bottom, Vector2.zero, new Vector2(1, vp.yMin), vp.yMin > Epsilon);

            OnViewportChanged?.Invoke();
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
