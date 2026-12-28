using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class TalentTierArrows : MaskableGraphic
    {
        int phase;

        // Flash clip 176 holds each accent for two frames, then rests for four.
        public void Sample(float elapsed)
        {
            int next = Mathf.Min(3, Mathf.FloorToInt(elapsed * 24f) % 10 / 2);
            if (phase == next) return;
            phase = next;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            // The frozen frame already contains both silhouettes. Keep the idle
            // outlines just outside them, expanding away from the centre gap.
            DrawArrow(mesh, -22, phase == 0 ? 1.2f : phase == 1 ? 1.1f : 1f, phase == 0);
            DrawArrow(mesh, 26, .94f * (phase == 1 ? 1.2f : phase == 2 ? 1.1f : 1f), phase == 1);
        }

        static void DrawArrow(VertexHelper mesh, float x, float scale, bool lit)
        {
            var edge = lit ? new Color32(249, 78, 0, 255) : new Color32(161, 23, 0, 255);
            var fill = lit ? new Color32(255, 195, 0, 255) : new Color32(255, 105, 0, 255);
            var shade = lit ? new Color32(255, 140, 0, 255) : new Color32(237, 61, 0, 255);

            void Layer(float width, float height, Color32 color)
            {
                int start = mesh.currentVertCount;
                void Point(float dx, float dy) =>
                    mesh.AddVert(new Vector3(x + dx * width, dy * height), color, Vector2.zero);
                Point(-1, -.90f);
                Point(-1, .90f);
                Point(-.70f, 1);
                Point(1, .08f);
                Point(1, -.08f);
                Point(-.70f, -1);
                for (int i = 1; i <= 4; i++)
                    mesh.AddTriangle(start, start + i, start + i + 1);
            }

            Layer(20 * scale, 35 * scale, edge);
            Layer(16 * scale, 29 * scale, fill);
            int index = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x - 6 * scale, 16 * scale), shade, Vector2.zero);
            mesh.AddVert(new Vector3(x + 11 * scale, 0), shade, Vector2.zero);
            mesh.AddVert(new Vector3(x - 6 * scale, -16 * scale), shade, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
        }
    }
}
