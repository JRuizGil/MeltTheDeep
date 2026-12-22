using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.World
{
    // On the camera: finds the usable thing the player looks at, and uses it with the Use action.
    public class Interactor : MonoBehaviour
    {
        [SerializeField] InputActionReference useAction;
        [SerializeField, Min(0.1f)] float reach = 3f;
        [Tooltip("Without Player and Water: they would cover the station")]
        [SerializeField] LayerMask mask;

        public IUsable Current { get; private set; } // null: nothing to use

        Collider lastCollider; // searched only when the ray hits another collider
        IUsable lastUsable;

        void Awake()
        {
            if (useAction) return;
            Debug.LogError("Interactor: assign useAction in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()  { if (useAction) useAction.action.Enable(); }
        void OnDisable() { if (useAction) useAction.action.Disable(); }

        void Update()
        {
            Current = null;
            if (!Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)) return;
            if (hit.collider != lastCollider)
            {
                lastCollider = hit.collider;
                lastUsable = lastCollider.GetComponentInParent<IUsable>();
            }
            if (lastUsable == null || !lastUsable.CanUse) return;

            Current = lastUsable;
            if (useAction.action.WasPressedThisFrame()) Current.Use(transform);
        }
    }
}
