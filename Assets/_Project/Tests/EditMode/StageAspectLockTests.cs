using System;
using NUnit.Framework;
using UnityEngine;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public class StageAspectLockTests
    {
        System.Reflection.MethodInfo compute;

        [OneTimeSetUp]
        public void LoadViewportMethod()
        {
#if !UNITY_EDITOR
            // MonoRunner uses Unity's bundled Mono but doesn't copy the assembly defining Rect.
            var dir = System.IO.Directory.GetParent(typeof(object).Assembly.Location);
            while (dir != null && dir.Name != "MonoBleedingEdge") dir = dir.Parent;
            if (dir != null)
                System.Reflection.Assembly.LoadFrom(System.IO.Path.Combine(dir.Parent.FullName,
                    "Managed", "UnityEngine", "UnityEngine.CoreModule.dll"));
#endif
            // The Unity EditMode asmdef has no direct reference to Aoqi.Runtime.
            compute = Type.GetType("Aoqi.Runtime.UI.StageAspectLock, Aoqi.Runtime", true)
                .GetMethod("ComputeViewportRect");
        }

        Rect ComputeViewportRect(int width, int height) =>
            (Rect)compute.Invoke(null, new object[] { width, height });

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
        public void NativeNearNativeOrInvalidUsesFullFrame(int width, int height)
        {
            Assert.AreEqual(new Rect(0, 0, 1, 1), ComputeViewportRect(width, height));
        }

        [TestCase(1920, 1080, 27f / 28)]
        [TestCase(2560, 1080, 81f / 112)]
        [TestCase(2, 1, 6f / 7)]
        public void Pillarbox(int width, int height, float expectedWidth)
        {
            Rect vp = ComputeViewportRect(width, height);
            Assert.AreEqual(0f, vp.y);
            Assert.AreEqual(1f, vp.height);
            Assert.AreEqual(expectedWidth, vp.width, 1e-6f);
            Assert.AreEqual(1f - vp.xMax, vp.xMin, 1e-6f);
        }

        [TestCase(1920, 1200, 14f / 15)]
        [TestCase(1024, 768, 7f / 9)]
        [TestCase(1, 1, 7f / 12)]
        public void Letterbox(int width, int height, float expectedHeight)
        {
            Rect vp = ComputeViewportRect(width, height);
            Assert.AreEqual(0f, vp.x);
            Assert.AreEqual(1f, vp.width);
            Assert.AreEqual(expectedHeight, vp.height, 1e-6f);
            Assert.AreEqual(1f - vp.yMax, vp.yMin, 1e-6f);
        }
    }
}
