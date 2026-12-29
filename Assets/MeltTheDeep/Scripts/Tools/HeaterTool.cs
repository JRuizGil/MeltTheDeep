using MeltTheDeep.Ice;
using MeltTheDeep.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.Tools
{
    // The heaters the player has bought and not used yet. The Place action leaves one on the ice the camera looks at.
    public class HeaterTool : MonoBehaviour
    {
        [SerializeField] InputActionReference placeAction;
        [SerializeField] Camera playerCamera;
        [SerializeField] Heater prefab;
        [SerializeField] PoolProgress progress;
        [Tooltip("The first thing it hits has to be ice. Without Player and Water")]
        [SerializeField] LayerMask mask;
        [Tooltip("The same as the jet, so the crosshair is right for both")]
        [SerializeField, Min(0.5f)] float reach = 10f;

        Heater last;

        public int Count { get; private set; }
        public event System.Action Changed;

        void Awake()
        {
            if (placeAction && playerCamera && prefab && progress) return;
            Debug.LogError("HeaterTool: assign the action, the camera, the prefab and the progress in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()  { if (placeAction) placeAction.action.Enable(); }
        void OnDisable() { if (placeAction) placeAction.action.Disable(); }

        // The shop calls it. A float because UpgradeRow gives the value of the level, and here it is how many
        public void Add(float amount)
        {
            Count += Mathf.RoundToInt(amount);
            Changed?.Invoke();
        }

        void Update()
        {
            if (Count == 0 || !placeAction.action.WasPressedThisFrame()) return;
            Transform cam = playerCamera.transform;
            if (!Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)) return;
            IceVolume volume = hit.collider.GetComponentInParent<IceVolume>();
            if (!volume || !volume.Meltable) return; // on rock or tiles it is not spent
            if (last && last.IsWorkingOn(hit.point)) return; // pressed twice: the second would be wasted

            Count--;
            Changed?.Invoke();
            // The coil points into the ice
            last = Instantiate(prefab, hit.point, Quaternion.FromToRotation(Vector3.up, hit.normal));
            last.Place(volume, progress);
        }
    }
}
