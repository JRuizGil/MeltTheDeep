using UnityEngine;
using UnityEngine.UI;

namespace MeltTheDeep.UI
{
    // Flat label with a point on its left side: it marks a height on the gauge
    [RequireComponent(typeof(CanvasRenderer))]
    public class HudTag : MaskableGraphic
    {
        [SerializeField, Min(0f)] float point = 12f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            float x = r.xMin + point;
            vh.AddVert(new Vector2(r.xMin, r.center.y), color, Vector4.zero);
            vh.AddVert(new Vector2(x, r.yMax), color, Vector4.zero);
            vh.AddVert(new Vector2(r.xMax, r.yMax), color, Vector4.zero);
            vh.AddVert(new Vector2(r.xMax, r.yMin), color, Vector4.zero);
            vh.AddVert(new Vector2(x, r.yMin), color, Vector4.zero);
            vh.AddTriangle(0, 1, 4);
            vh.AddTriangle(1, 2, 3);
            vh.AddTriangle(1, 3, 4);
        }
    }
}
