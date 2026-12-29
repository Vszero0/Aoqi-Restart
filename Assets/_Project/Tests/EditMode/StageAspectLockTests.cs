using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public class StageAspectLockTests
    {
        MethodInfo computeViewport;
        MethodInfo computeOrtho;
        Type displayServiceType;
        Type displayDataType;

        [OneTimeSetUp]
        public void LoadRuntimeTypes()
        {
#if !UNITY_EDITOR
            // MonoRunner uses Unity's bundled Mono but doesn't copy the assembly defining Rect.
            var dir = Directory.GetParent(typeof(object).Assembly.Location);
            while (dir != null && dir.Name != "MonoBleedingEdge") dir = dir.Parent;
            if (dir != null)
                Assembly.LoadFrom(Path.Combine(dir.Parent.FullName,
                    "Managed", "UnityEngine", "UnityEngine.CoreModule.dll"));
#endif
            // The Unity EditMode asmdef has no direct reference to Aoqi.Runtime.
            var lockType = Type.GetType("Aoqi.Runtime.UI.StageAspectLock, Aoqi.Runtime", true);
            computeViewport = lockType.GetMethod("ComputeViewportRect");
            computeOrtho = lockType.GetMethod("ComputeWorldCameraOrthoSize");
            displayServiceType = Type.GetType("Aoqi.Runtime.UI.DisplaySettingsService, Aoqi.Runtime", true);
            displayDataType = Type.GetType("Aoqi.Runtime.UI.DisplaySettingsData, Aoqi.Runtime", true);
        }

        Rect ComputeViewportRect(int width, int height) =>
            (Rect)computeViewport.Invoke(null, new object[] { width, height });

        float ComputeWorldOrtho(int width, int height) =>
            (float)computeOrtho.Invoke(null, new object[] { width, height });

        // Elastic zero-black-bar band [12:7 .. 16:9] + invalid inputs all return full frame (0, 0, 1, 1).
        [TestCase(960, 540)]
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(2560, 1440)]
        [TestCase(3840, 2160)]
        [TestCase(1920, 1120)]
        [TestCase(1440, 840)]
        [TestCase(960, 560)]
        [TestCase(12001, 7000)]
        [TestCase(11999, 7000)]
        [TestCase(0, 0)]
        [TestCase(0, 1)]
        [TestCase(1, 0)]
        [TestCase(-1, 560)]
        [TestCase(960, -1)]
        public void Elastic16By9And12By7BandUsesFullFrameZeroBlackBars(int width, int height)
        {
            Assert.AreEqual(new Rect(0, 0, 1, 1), ComputeViewportRect(width, height));
        }

        // Ultrawide screens (> 16:9) pillarbox cleanly to 16:9.
        [TestCase(2560, 1080, 3f / 4f)]
        [TestCase(2, 1, 8f / 9f)]
        public void UltrawidePillarboxesTo16By9(int width, int height, float expectedWidth)
        {
            Rect vp = ComputeViewportRect(width, height);
            Assert.AreEqual(0f, vp.y);
            Assert.AreEqual(1f, vp.height);
            Assert.AreEqual(expectedWidth, vp.width, 1e-6f);
            Assert.AreEqual(1f - vp.xMax, vp.xMin, 1e-6f);
        }

        // Taller screens (< 12:7, e.g. 16:10 or 4:3) letterbox cleanly to 12:7.
        [TestCase(1920, 1200, 14f / 15f)]
        [TestCase(1024, 768, 7f / 9f)]
        [TestCase(1, 1, 7f / 12f)]
        public void TallScreenLetterboxesTo12By7(int width, int height, float expectedHeight)
        {
            Rect vp = ComputeViewportRect(width, height);
            Assert.AreEqual(0f, vp.x);
            Assert.AreEqual(1f, vp.width);
            Assert.AreEqual(expectedHeight, vp.height, 1e-6f);
            Assert.AreEqual(1f - vp.yMax, vp.yMin, 1e-6f);
        }

        [Test]
        public void WorldCameraHorizontalCoverFills16By9And12By7WithoutStretch()
        {
            Assert.AreEqual(5.4f, ComputeWorldOrtho(1920, 1080), 1e-5f);
            Assert.AreEqual(5.4f, ComputeWorldOrtho(1280, 720), 1e-5f);
            Assert.AreEqual(5.4f, ComputeWorldOrtho(2560, 1080), 1e-5f);
            Assert.AreEqual(5.6f, ComputeWorldOrtho(1920, 1120), 1e-5f);
            Assert.AreEqual(5.6f, ComputeWorldOrtho(1920, 1200), 1e-5f);
        }

        [Test]
        public void DisplayPresetsAreFourArithmetic16By9StepsCappedAt1080pWith720pDefault()
        {
            Assert.AreEqual(1280, (int)displayServiceType.GetField("DefaultWidth").GetValue(null));
            Assert.AreEqual(720, (int)displayServiceType.GetField("DefaultHeight").GetValue(null));

            var presets = (Array)displayServiceType.GetField("Presets").GetValue(null);
            Assert.AreEqual(4, presets.Length);

            int[,] expected = { { 960, 540 }, { 1280, 720 }, { 1600, 900 }, { 1920, 1080 } };
            for (int i = 0; i < 4; i++)
            {
                object p = presets.GetValue(i);
                int w = (int)p.GetType().GetField("Width").GetValue(p);
                int h = (int)p.GetType().GetField("Height").GetValue(p);
                Assert.AreEqual(expected[i, 0], w);
                Assert.AreEqual(expected[i, 1], h);
            }
        }

        [Test]
        public void WindowPresetSupportFiltersOversizedWindowsAndPersistsCleanly()
        {
            var isSupported = displayServiceType.GetMethod("IsWindowPresetSupported");
            var clamp = displayServiceType.GetMethod("ClampForDesktop");
            var save = displayServiceType.GetMethod("SaveToFile");
            var load = displayServiceType.GetMethod("LoadOrDefault");

            // 1080p monitor: 540p, 720p, 900p fit in bordered window; 1080p bordered window would overflow titlebar/taskbar.
            Assert.IsTrue((bool)isSupported.Invoke(null, new object[] { 1280, 720, 1920, 1080 }));
            Assert.IsTrue((bool)isSupported.Invoke(null, new object[] { 1600, 900, 1920, 1080 }));
            Assert.IsFalse((bool)isSupported.Invoke(null, new object[] { 1920, 1080, 1920, 1080 }));

            // 1080p monitor with 125% logical space (1536x864): 720p fits, 900p & 1080p are safely blocked.
            Assert.IsTrue((bool)isSupported.Invoke(null, new object[] { 1280, 720, 1536, 864 }));
            Assert.IsFalse((bool)isSupported.Invoke(null, new object[] { 1600, 900, 1536, 864 }));

            // 2K monitor (2560x1440): all 4 presets including 1920x1080 1:1 point-to-point window are supported.
            Assert.IsTrue((bool)isSupported.Invoke(null, new object[] { 1920, 1080, 2560, 1440 }));

            // Moving a saved 1920x1080 windowed config onto a 1080p desktop clamps deterministically to 1600x900.
            string tmp = Path.Combine(Path.GetTempPath(), $"aoqi_disp_test_{Guid.NewGuid():N}.json");
            try
            {
                object data = Activator.CreateInstance(displayDataType);
                displayDataType.GetField("Width").SetValue(data, 1920);
                displayDataType.GetField("Height").SetValue(data, 1080);
                displayDataType.GetField("Fullscreen").SetValue(data, false);
                save.Invoke(null, new[] { data, tmp });

                object loaded = load.Invoke(null, new object[] { tmp });
                Assert.AreEqual(1920, (int)displayDataType.GetField("Width").GetValue(loaded));
                Assert.AreEqual(1080, (int)displayDataType.GetField("Height").GetValue(loaded));

                object clamped = clamp.Invoke(null, new[] { loaded, (object)1920, (object)1080 });
                Assert.AreEqual(1600, (int)displayDataType.GetField("Width").GetValue(clamped));
                Assert.AreEqual(900, (int)displayDataType.GetField("Height").GetValue(clamped));
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }
}
