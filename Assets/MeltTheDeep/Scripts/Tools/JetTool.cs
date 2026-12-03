using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.Tools
{
    // Hold the Jet action to melt the ice the camera is looking at.
    public class JetTool : MonoBehaviour
    {
        [SerializeField] InputActionReference jetAction;
        [SerializeField] Camera playerCamera;
        [SerializeField] IceVolume ice;
        [SerializeField] LayerMask iceMask;

        [Header("Jet")]
        [SerializeField, Min(0.1f)] float range = 10f;
        [SerializeField, Min(0.01f)] float radius = 0.6f;
        [Tooltip("Density lost per second at the center of the sphere")]
        [SerializeField, Min(0f)] float meltRate = 1.5f;
        [Tooltip("Pushes the sphere into the ice so less of it is wasted on air")]
        [SerializeField, Min(0f)] float digOffset = 0.25f;

        [Header("Debug")]
        [SerializeField] bool logLitres;

        // point, normal, litres melted this frame. Step 07 spawns water from it
        public event System.Action<Vector3, Vector3, float> Melted;
        public float LitresTotal => litresTotal;

        float litresTotal;
        float nextLogTime;
        bool hasHit;
        Vector3 lastCenter;
        Transform cam;

        void Awake()
        {
            if (jetAction == null || playerCamera == null || ice == null)
            {
                Debug.LogError("JetTool: assign jetAction, playerCamera and ice in the Inspector.", this);
                enabled = false; // one clear error instead of a NullReference every frame
                return;
            }
            cam = playerCamera.transform;
        }

        // Step 02 only enables Move and Look: without this IsPressed() is always false, silently
        void OnEnable()  { if (jetAction) jetAction.action.Enable(); }
        void OnDisable() { if (jetAction) jetAction.action.Disable(); }

        void Update()
        {
            hasHit = false;
            if (!jetAction.action.IsPressed()) return;

            if (!Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, range, iceMask, QueryTriggerInteraction.Ignore))
                return;

            hasHit = true;
            lastCenter = hit.point - hit.normal * digOffset;
            Debug.DrawLine(cam.position, hit.point, Color.cyan);

            // Rate x deltaTime: same litres per second at 30 or 120 fps
            float removed = ice.Melt(lastCenter, radius, meltRate * Time.deltaTime);
            if (removed <= 0f) return;

            float litres = ice.DensityToLitres(removed);
            litresTotal += litres;
            Melted?.Invoke(hit.point, hit.normal, litres);

            // Once per second: logging every frame allocates garbage
            if (logLitres && Time.time >= nextLogTime)
            {
                nextLogTime = Time.time + 1f;
                Debug.Log($"Melted {litresTotal:F0} L");
            }
        }

        // Keep the sphere center inside its own radius
        void OnValidate() => digOffset = Mathf.Min(digOffset, radius * 0.9f);

        void OnDrawGizmos()
        {
            if (!hasHit) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(lastCenter, radius);
        }
    }
}
