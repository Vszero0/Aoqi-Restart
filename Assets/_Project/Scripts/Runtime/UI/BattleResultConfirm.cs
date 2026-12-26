using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    // Only the artwork moves. The transparent button keeps a stable hit area.
    internal sealed class BattleResultConfirm : Button
    {
        RawImage art;
        BattleResultArrows arrows;
        float hover, press;

        internal void Initialize(SandboxWidgets ui, Texture2D sheet)
        {
            transition = Transition.None;
            navigation = new Navigation { mode = Navigation.Mode.None };
            art = ui.Box(transform, "Artwork", 0, 0, 170, 54).gameObject.AddComponent<RawImage>();
            art.texture = sheet;
            art.raycastTarget = false;
            var arrowGo = ui.Box(art.transform, "ArrowFlash", 0, 0, 170, 54).gameObject;
            if (arrowGo.GetComponent<CanvasRenderer>() == null)
                arrowGo.AddComponent<CanvasRenderer>();
            arrows = arrowGo.AddComponent<BattleResultArrows>();
            arrows.raycastTarget = false;
            arrows.canvasRenderer.SetAlpha(0);
            SetVictory(true);
        }

        internal void SetVictory(bool victory)
        {
            // The two designs share the same 1360 x 432 crop, 436 px apart on a 1536 x 1024 sheet.
            art.uvRect = new Rect(88f / 1536, (victory ? 494f : 58f) / 1024, 1360f / 1536, 432f / 1024);
        }

        void Update()
        {
            float step = 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime);
            hover = Mathf.Lerp(hover, currentSelectionState == SelectionState.Highlighted ? 1f : 0f, step);
            press = Mathf.Lerp(press, currentSelectionState == SelectionState.Pressed ? 1f : 0f, step);
            art.rectTransform.localScale = Vector3.one * (1f + .07f * hover - .05f * press);
            art.rectTransform.anchoredPosition = new Vector2(3f * hover, 0);
            float pulse = .38f + .32f * Mathf.Sin(Time.unscaledTime * 9f);
            arrows.canvasRenderer.SetAlpha(hover * pulse);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            hover = press = 0;
            if (!art) return;
            art.rectTransform.localScale = Vector3.one;
            art.rectTransform.anchoredPosition = Vector2.zero;
            arrows.canvasRenderer.SetAlpha(0);
        }
    }

    // Trace just the two printed chevrons, leaving the lettering and bevel at full contrast.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class BattleResultArrows : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            for (int i = 0; i < 2; i++)
            {
                int start = mesh.currentVertCount;
                float x = 52.5f + i * 8.3f;
                void Add(float dx, float y) => mesh.AddVert(new Vector3(x + dx, y), Color.white, Vector2.zero);
                Add(0, 5.5f); Add(3.2f, 5.5f);
                Add(3.9f, .4f); Add(7.1f, .4f);
                Add(-2.4f, -5.7f); Add(.8f, -5.7f);
                for (int j = start; j < start + 4; j += 2)
                {
                    mesh.AddTriangle(j, j + 1, j + 2);
                    mesh.AddTriangle(j + 2, j + 1, j + 3);
                }
            }
        }
    }
}
