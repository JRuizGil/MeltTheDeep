using MeltTheDeep.Ice;
using MeltTheDeep.Water;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.Tools
{
    // Hold the Jet action to melt the ice the camera is looking at. It spends hot water, also when it hits nothing.
    public class JetTool : MonoBehaviour
    {
        [SerializeField] InputActionReference jetAction;
        [SerializeField] Camera playerCamera;
        [SerializeField] LayerMask iceMask;

        [Header("Jet")]
        [SerializeField, Min(0.1f)] float range = 10f;
        [SerializeField, Min(0.01f)] float radius = 0.6f;
        [Tooltip("Density lost per second at the center of the sphere")]
        [SerializeField, Min(0f)] float meltRate = 1.5f;
        [Tooltip("Pushes the sphere into the ice so less of it is wasted on air")]
        [SerializeField, Min(0f)] float digOffset = 0.25f;

        [Header("Hot water")]
        [Tooltip("Without a tank the jet never runs out")]
        [SerializeField] WaterTank hotTank;
        [Tooltip("Litres per second")]
        [SerializeField, Min(0f)] float hotWaterUse = 4f;

        // point, normal, litres melted in this frame. The water listens to it
        public event System.Action<Vector3, Vector3, float> Melted;

        // Aim state for the crosshair, also when not firing
        public bool IsFiring { get; private set; }
        public bool AimHit { get; private set; }      // something in range
        public bool AimMeltable { get; private set; } // and it is ice
        public float AimDistance { get; private set; }
        public float LitresThisFrame { get; private set; }
        public float LitresTotal { get; private set; }
        public float Radius => radius;
        public float MeltRate { get => meltRate; set => meltRate = value; } // the upgrades
        public Camera PlayerCamera => playerCamera;

        Collider lastCollider; // the volume is searched only when the ray hits another collider
        IceVolume volume;
        Vector3 meltCenter;    // for the gizmo

        void Awake()
        {
            if (!GetComponent<JetCrosshair>()) gameObject.AddComponent<JetCrosshair>();
            if (jetAction && playerCamera) return;
            Debug.LogError("JetTool: assign jetAction and playerCamera in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()  { if (jetAction) jetAction.action.Enable(); }
        void OnDisable() { if (jetAction) jetAction.action.Disable(); }

        void Update()
        {
            LitresThisFrame = 0f;
            IsFiring = jetAction.action.IsPressed() && (!hotTank || hotTank.Remove(hotWaterUse * Time.deltaTime) > 0f);

            Transform cam = playerCamera.transform;
            AimHit = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, range, iceMask, QueryTriggerInteraction.Ignore);
            AimDistance = hit.distance;
            if (AimHit && hit.collider != lastCollider)
            {
                lastCollider = hit.collider;
                volume = lastCollider.GetComponentInParent<IceVolume>();
            }
            AimMeltable = AimHit && volume && volume.Meltable;
            if (!IsFiring || !AimMeltable) return;

            meltCenter = hit.point - hit.normal * digOffset;
            LitresThisFrame = volume.DensityToLitres(volume.Melt(meltCenter, radius, meltRate * Time.deltaTime));
            if (LitresThisFrame <= 0f) return;
            LitresTotal += LitresThisFrame;
            Melted?.Invoke(hit.point, hit.normal, LitresThisFrame);
        }

        // Deeper than the radius, the sphere would leave the surface and melt bubbles inside the ice
        void OnValidate() => digOffset = Mathf.Min(digOffset, radius * 0.9f);

        void OnDrawGizmos()
        {
            if (!IsFiring || !AimMeltable) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(meltCenter, radius);
        }
    }
}
