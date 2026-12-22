using UnityEngine;
using UnityEngine.UI;

namespace MeltTheDeep.UI
{
    // The tank drawn as a sight tube: glass, litre marks and water that moves. No sprites, it builds its own mesh.
    // It only knows a level from 0 to 1. TankHud tells it which.
    [RequireComponent(typeof(CanvasRenderer))]
    public class TankGauge : MaskableGraphic
    {
        [Tooltip("Off: warns when full (vacuum). On: warns when empty (hot water)")]
        [SerializeField] bool alertWhenEmpty;

        [Header("Marks")]
        [SerializeField, Min(1)] int divisions = 20;
        [Tooltip("One long mark every this many")]
        [SerializeField, Min(1)] int longEvery = 5;

        [Header("Water")]
        [Tooltip("Seconds the level takes to reach the real one")]
        [SerializeField, Min(0.01f)] float levelTime = 0.15f;
        [Tooltip("How much turning the camera tilts the water")]
        [SerializeField, Min(0f)] float turnTilt = 0.9f;
        [SerializeField, Min(1f)] float springStiffness = 90f;
        [SerializeField, Min(0f)] float springDamping = 5f;
        [Tooltip("Ripples while water comes in (canvas units)")]
        [SerializeField, Min(0f)] float rippleHeight = 3f;

        [Header("Colours")]
        [SerializeField] Color glass = new Color32(10, 30, 46, 215);
        [SerializeField] Color water = new Color32(28, 126, 158, 255);
        [SerializeField] Color surface = new Color32(150, 226, 236, 255);
        [SerializeField] Color marks = new Color32(243, 234, 211, 255);
        [SerializeField] Color alert = new Color32(222, 66, 50, 255);

        const int Columns = 24;       // slices of the water surface
        const float Wall = 3f, Cap = 7f, SurfaceLine = 4f;
        const float InletX = 30f;     // between the marks and the numbers, so it hides neither

        float target, level, levelSpeed;
        float tilt, tiltSpeed;        // spring: water height at the right wall minus the middle
        float flow;                   // 0..1, how much the inlet stream shows
        bool still;

        public float Level => level;
        public bool IsAlert => alertWhenEmpty ? target <= 0f && level < 0.005f : target >= 1f && level > 0.995f;
        public float SurfaceY => rectTransform.rect.height * level;

        public void SetLevel(float fraction, bool instantly = false)
        {
            target = Mathf.Clamp01(fraction);
            if (instantly) level = target;
            still = false;
        }

        // degreesPerSecond: how fast the player turns. The water stays behind, like in a glass you carry
        public void Move(float degreesPerSecond, float dt)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 1f / 30f); // a long frame would make the spring explode

            bool filling = target > level + 0.0005f;
            level = Mathf.SmoothDamp(level, target, ref levelSpeed, levelTime, Mathf.Infinity, dt);
            if (Mathf.Abs(target - level) < 0.0002f) level = target;
            flow = Mathf.MoveTowards(flow, filling ? 1f : 0f, dt * 6f);

            float push = Mathf.Clamp(degreesPerSecond, -300f, 300f) * turnTilt;
            tiltSpeed += (-push * 6f - tilt * springStiffness - tiltSpeed * springDamping) * dt;
            tilt += tiltSpeed * dt;

            bool moving = level != target || flow > 0f || Mathf.Abs(tilt) > 0.05f || Mathf.Abs(tiltSpeed) > 0.5f;
            if (moving || !still) SetVerticesDirty(); // nothing moves: the mesh is not rebuilt
            still = !moving;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float w = rectTransform.rect.width, h = rectTransform.rect.height;
            Color edge = IsAlert ? alert : marks;

            Box(vh, 0f, 0f, w, h, glass);
            if (flow > 0f) DrawInlet(vh, h);
            if (level > 0f) DrawWater(vh, w, h);
            DrawMarks(vh, h);

            // Walls, and the two caps that hold the glass
            Box(vh, 0f, 0f, Wall, h, edge);
            Box(vh, w - Wall, 0f, w, h, edge);
            Box(vh, -5f, -Cap, w + 5f, 0f, edge);
            Box(vh, -5f, h, w + 5f, h + Cap, edge);
            Box(vh, InletX - 9f, h + Cap, InletX + 9f, h + Cap + 6f, edge); // inlet
        }

        void DrawWater(VertexHelper vh, float w, float h)
        {
            float left = Wall, right = w - Wall, y = SurfaceY;
            // Almost empty or almost full there is no room to move
            float room = Mathf.Min(y, h - y);
            float slope = Mathf.Clamp(tilt, -room, room);
            float ripple = Mathf.Min(rippleHeight * flow, room);

            for (int i = 0; i < Columns; i++)
            {
                float t0 = i / (float)Columns, t1 = (i + 1f) / Columns;
                float x0 = Mathf.Lerp(left, right, t0), x1 = Mathf.Lerp(left, right, t1);
                float y0 = Mathf.Clamp(y + Wave(t0, slope, ripple), 0f, h), y1 = Mathf.Clamp(y + Wave(t1, slope, ripple), 0f, h);
                float d0 = Mathf.Max(0f, y0 - SurfaceLine), d1 = Mathf.Max(0f, y1 - SurfaceLine);
                Quad(vh, new Vector2(x0, 0f), new Vector2(x0, d0), new Vector2(x1, d1), new Vector2(x1, 0f), water, water);
                Quad(vh, new Vector2(x0, d0), new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x1, d1), surface, surface);
                // One soft unit on top, or the slope shows steps
                Quad(vh, new Vector2(x0, y0), new Vector2(x0, y0 + 1f), new Vector2(x1, y1 + 1f), new Vector2(x1, y1), surface, Clear(surface));
            }
        }

        static float Wave(float t, float slope, float ripple)
        {
            float time = Time.time;
            return (t * 2f - 1f) * slope + (Mathf.Sin(t * 9f + time * 11f) * 0.6f + Mathf.Sin(t * 17f - time * 7f) * 0.4f) * ripple;
        }

        // The stream that falls from the inlet
        void DrawInlet(VertexHelper vh, float h)
        {
            float half = (3f + 0.6f * Mathf.Sin(Time.time * 23f)) * flow;
            Box(vh, InletX - half, SurfaceY, InletX + half, h, surface);
        }

        void DrawMarks(VertexHelper vh, float h)
        {
            for (int i = 1; i < divisions; i++)
            {
                float y = Mathf.Round(h * i / divisions);
                bool isLong = i % longEvery == 0;
                Box(vh, Wall, y - 1f, Wall + (isLong ? 20f : 10f), y + 1f, isLong ? marks : marks * new Color(1f, 1f, 1f, 0.6f));
            }
        }

        static Color Clear(Color c) => new Color(c.r, c.g, c.b, 0f);

        static void Box(VertexHelper vh, float x0, float y0, float x1, float y1, Color c) =>
            Quad(vh, new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0), c, c);

        // Corners: bottom left, top left, top right, bottom right. (0,0) is the bottom left of the tube: keep the pivot there
        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color bottom, Color top)
        {
            int n = vh.currentVertCount;
            vh.AddVert(a, bottom, Vector4.zero);
            vh.AddVert(b, top, Vector4.zero);
            vh.AddVert(c, top, Vector4.zero);
            vh.AddVert(d, bottom, Vector4.zero);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
