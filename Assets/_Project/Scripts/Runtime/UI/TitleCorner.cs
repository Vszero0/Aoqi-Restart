using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    // Mirror the adjacent sky across the diagonal edge of the baked-in ribbon.
    internal sealed class TitleCorner : RawImage
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            const float u = 1f - 184f / 1920f;
            const float v = 1f - 184f / 1120f;
            mesh.AddVert(new Vector2(r.xMin, r.yMax), color, new Vector2(u, 1f));
            mesh.AddVert(new Vector2(r.xMax, r.yMax), color, new Vector2(u, v));
            mesh.AddVert(new Vector2(r.xMax, r.yMin), color, new Vector2(1f, v));
            mesh.AddTriangle(0, 1, 2);
        }
    }
}
