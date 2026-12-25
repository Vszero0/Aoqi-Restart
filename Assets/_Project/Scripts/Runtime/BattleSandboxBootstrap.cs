using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    public sealed class BattleSandboxBootstrap : MonoBehaviour
    {
        ExternalAssetProvider assets;
        BattleAppCoordinator sandbox;
        Font font;
        bool ownsFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            string scene = SceneManager.GetActiveScene().name;
            if ((scene == "SampleScene" || scene == "BattleSandbox") && !FindObjectOfType<BattleSandboxBootstrap>())
                new GameObject("BattleSandbox").AddComponent<BattleSandboxBootstrap>();
        }

        public static void EnsureEventSystem()
        {
            if (!FindObjectOfType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            EnsureEventSystem();
            var canvas = new GameObject("Battle Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960, 540);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" }, 24);
            ownsFont = font != null;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!FindObjectOfType<AudioListener>()) canvas.AddComponent<AudioListener>();
            var ui = new SandboxWidgets(font);
            try
            {
                assets = new ExternalAssetProvider();
                sandbox = new BattleAppCoordinator(this, canvas.transform, ui, assets, canvas.AddComponent<AudioSource>(), canvas.AddComponent<AudioSource>());
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
                var notice = ui.Label(canvas.transform, error.GetType().Name + ": " + error.Message, 0, -56, -20, 32, 14);
                notice.rectTransform.anchorMin = Vector2.up;
                notice.rectTransform.anchorMax = Vector2.one;
                notice.color = Color.red;
            }
        }

        void Update()
        {
            try { sandbox?.Tick(Time.unscaledDeltaTime); }
            catch (System.Exception error)
            {
                sandbox?.ShowError(error);
            }
        }

        void OnDestroy()
        {
            StopAllCoroutines();
            sandbox?.Dispose();
            assets?.Dispose();
            if (ownsFont) Destroy(font);
        }
    }
}
