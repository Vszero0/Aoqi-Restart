using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    public sealed class BattleSandboxBootstrap : MonoBehaviour
    {
        ExternalAssetProvider assets;
        BattleSandboxUI sandbox;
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
            EnsureEventSystem();
            var canvas = new GameObject("Battle Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" }, 24);
            ownsFont = font != null;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!FindObjectOfType<AudioListener>()) canvas.AddComponent<AudioListener>();
            assets = new ExternalAssetProvider();
            var ui = new SandboxWidgets(font);
            try
            {
                sandbox = new BattleSandboxUI(canvas.transform, ui, assets, canvas.AddComponent<AudioSource>(), canvas.AddComponent<AudioSource>());
                foreach (string key in new[] { "confirm", "hit", "super", "heal", "battle" })
                    StartCoroutine(assets.LoadSound(key));
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
                ui.Label(canvas.transform, "沙盒初始化失败：" + error.Message, 0, 0, 1760, 200, 28);
            }
        }

        void Update() => sandbox?.Tick(Time.unscaledDeltaTime);

        void OnDestroy()
        {
            StopAllCoroutines();
            assets?.Dispose();
            if (ownsFont) Destroy(font);
        }
    }
}
