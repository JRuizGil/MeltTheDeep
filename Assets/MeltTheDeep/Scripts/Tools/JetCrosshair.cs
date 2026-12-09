using UnityEngine;

namespace MeltTheDeep.Tools
{
    // Adaptive circle crosshair for the JetTool.
    // - Aiming at ice: the ring matches the jet's melt sphere on screen (shrinks when far, grows when close).
    // - Firing: the ring swells and pulses with how much ice is melting, and turns hot white.
    // - Rock / nothing in range: small dim ring; firing at rock makes it shake.
    [RequireComponent(typeof(JetTool))]
    public class JetCrosshair : MonoBehaviour
    {
        [Header("Size (pixels)")]
        // idle = nothing in range; min/max clamp the projected melt sphere so it never vanishes or fills the screen
        [SerializeField, Min(1f)] float idleRadius = 25f;
        [SerializeField, Min(1f)] float minRadius = 5f, maxRadius = 50f;
        [SerializeField, Min(0.5f)] float thickness = 1.5f;
        [SerializeField, Min(0f)] float dotRadius = 1.5f;

        [Header("Melt reaction")]
        [Tooltip("Litres per second that count as full intensity")]
        [SerializeField, Min(0.01f)] float fullLitresPerSecond = 40f;
        [Tooltip("Extra size at full intensity (0.5 = 50% bigger)")]
        [SerializeField, Min(0f)] float meltExpand = 0.5f;
        [SerializeField, Min(0f)] float pulseSpeed = 10f, pulseAmount = 0.08f;
        [SerializeField, Min(0f)] float rockShake = 3f;

        [Header("Smoothing")]
        // Higher = snappier. Rise/fall differ so the ring grows fast when melting and relaxes slowly after
        [SerializeField, Min(0.1f)] float sizeSharpness = 14f;
        [SerializeField, Min(0.1f)] float intensityRise = 10f, intensityFall = 3f;

        [Header("Colors")]
        [SerializeField] Color idleColor = new Color(1f, 1f, 1f, 0.35f);
        [SerializeField] Color iceColor = new Color(0.45f, 0.9f, 1f, 0.9f);
        [SerializeField] Color meltColor = new Color(1f, 1f, 1f, 1f);
        [SerializeField] Color rockColor = new Color(1f, 0.35f, 0.3f, 0.8f);

        const int Segments = 64; // ring smoothness

        JetTool jet;       // source of aim/melt state
        Material lineMat;  // material used by the GL drawing calls
        float radius, intensity; // current (smoothed) ring radius in px and melt intensity 0..1
        Color color;

        void Awake()
        {
            jet = GetComponent<JetTool>();
            radius = idleRadius;
            color = idleColor;

            // Built-in unlit vertex-color shader, works in any render pipeline for GL drawing
            lineMat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            lineMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            lineMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMat.SetInt("_ZWrite", 0);
        }

        // Runtime-created material is not garbage collected: destroy it ourselves
        void OnDestroy()
        {
            if (lineMat) Destroy(lineMat);
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // Melt intensity: litres/second normalised, fast attack and slow release so it "breathes"
            float litresPerSecond = dt > 0f ? jet.LitresThisFrame / dt : 0f;
            float targetIntensity = Mathf.Clamp01(litresPerSecond / fullLitresPerSecond);
            float k = targetIntensity > intensity ? intensityRise : intensityFall;
            intensity = Mathf.Lerp(intensity, targetIntensity, 1f - Mathf.Exp(-k * dt));

            // Target size and colour from what we are aiming at
            float targetRadius;
            Color targetColor;
            if (jet.AimHit && jet.AimMeltable)
            {
                targetRadius = Mathf.Clamp(ProjectedRadius(jet.Radius, jet.AimDistance), minRadius, maxRadius);
                targetColor = Color.Lerp(iceColor, meltColor, intensity);
            }
            else if (jet.AimHit)
            {
                targetRadius = minRadius;
                targetColor = rockColor;
            }
            else
            {
                targetRadius = idleRadius;
                targetColor = idleColor;
            }

            // Ice reacting: swell with melt amount
            targetRadius *= 1f + intensity * meltExpand;

            // Frame-rate independent smoothing (same feel at 30 or 144 fps)
            float s = 1f - Mathf.Exp(-sizeSharpness * dt);
            radius = Mathf.Lerp(radius, targetRadius, s);
            color = Color.Lerp(color, targetColor, s);
        }

        // World-space sphere radius at a distance -> radius in screen pixels
        float ProjectedRadius(float worldRadius, float distance)
        {
            Camera cam = jet.PlayerCamera;
            float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            return worldRadius / (Mathf.Max(distance, 0.01f) * Mathf.Tan(halfFov)) * (Screen.height * 0.5f);
        }

        // Drawn on top of everything after the camera renders. OnGUI runs several times per frame
        // (layout, input...), so only draw on Repaint
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || lineMat == null) return;

            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float r = radius;
            float t = thickness * (1f + intensity); // ring gets bolder while melting

            if (jet.IsFiring)
            {
                if (intensity > 0.01f)
                    r *= 1f + Mathf.Sin(Time.time * pulseSpeed) * pulseAmount * intensity;
                else if (jet.AimHit && !jet.AimMeltable)
                    center += Random.insideUnitCircle * rockShake; // jet bouncing off rock
            }

            lineMat.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix(); // coordinates in screen pixels, origin bottom-left
            DrawRing(center, r, t, color);
            if (dotRadius > 0f) DrawDisc(center, dotRadius, color);
            GL.PopMatrix();
        }

        // Ring = one quad per segment between the inner and outer circle,
        // so the line width stays constant in pixels at any radius
        static void DrawRing(Vector2 c, float radius, float thick, Color col)
        {
            float inner = Mathf.Max(0f, radius - thick * 0.5f);
            float outer = radius + thick * 0.5f;
            GL.Begin(GL.QUADS);
            GL.Color(col);
            for (int i = 0; i < Segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / Segments;
                float a1 = (i + 1) * Mathf.PI * 2f / Segments;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                GL.Vertex(c + d0 * inner);
                GL.Vertex(c + d0 * outer);
                GL.Vertex(c + d1 * outer);
                GL.Vertex(c + d1 * inner);
            }
            GL.End();
        }

        // Center dot: triangle fan around the center
        static void DrawDisc(Vector2 c, float radius, Color col)
        {
            GL.Begin(GL.TRIANGLES);
            GL.Color(col);
            for (int i = 0; i < 16; i++)
            {
                float a0 = i * Mathf.PI * 2f / 16;
                float a1 = (i + 1) * Mathf.PI * 2f / 16;
                GL.Vertex(c);
                GL.Vertex(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius);
                GL.Vertex(c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius);
            }
            GL.End();
        }
    }
}
