using MeltTheDeep.Water;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.Tools
{
    // Hold the Vacuum action to pull the drops in front of the nozzle into the tank. The Empty action empties it.
    // It only says where and how it sucks: WaterDropsJob moves the drops.
    public class VacuumTool : MonoBehaviour
    {
        [SerializeField] InputActionReference vacuumAction, emptyAction;
        [Tooltip("Child of the camera: distance and angle are measured from here")]
        [SerializeField] Transform nozzle;
        [SerializeField] WaterDrops water;
        [SerializeField] WaterTank tank;
        [Tooltip("The vacuum waits while this one fires: one hose, one thing at a time")]
        [SerializeField] JetTool jetTool;

        [Header("Cone")]
        [SerializeField, Min(0.1f)] float range = 6f;
        [SerializeField, Range(1f, 89f)] float halfAngle = 30f;

        [Header("Pull")]
        [Tooltip("Speed the drops are taken to, towards the nozzle (m/s)")]
        [SerializeField, Min(0.5f)] float pullSpeed = 8f;
        [Tooltip("How fast their velocity is corrected. pullSpeed x steering must be well over gravity (9.81)")]
        [SerializeField, Min(1f)] float steering = 10f;
        [Tooltip("Closer than this the drop goes into the tank")]
        [SerializeField, Min(0.05f)] float absorbDistance = 0.3f;

        [Header("Debug")]
        [SerializeField] bool logTank;

        public bool IsSucking { get; private set; }
        float nextLogTime;

        void Awake()
        {
            if (vacuumAction && emptyAction && nozzle && water && tank && jetTool) return;
            Debug.LogError("VacuumTool: assign the two actions, the nozzle, the water, the tank and the jet in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (vacuumAction) vacuumAction.action.Enable();
            if (emptyAction) emptyAction.action.Enable();
        }

        void OnDisable()
        {
            IsSucking = false;
            if (vacuumAction) vacuumAction.action.Disable();
            if (emptyAction) emptyAction.action.Disable();
        }

        // Buttons are read in Update (once per frame) and used in FixedUpdate, where the drops move
        void Update()
        {
            IsSucking = vacuumAction.action.IsPressed() && !jetTool.IsFiring && !tank.IsFull;
            if (emptyAction.action.WasPressedThisFrame()) tank.Empty();

            if (logTank && IsSucking && Time.time >= nextLogTime)
            {
                nextLogTime = Time.time + 1f;
                Debug.Log($"Tank {tank.Current:F0} / {tank.Capacity:F0} L");
            }
        }

        void FixedUpdate()
        {
            if (!IsSucking || tank.IsFull) return;
            water.Suck(new Suction
            {
                nozzle = nozzle.position, forward = nozzle.forward,
                range = range, cosHalfAngle = Mathf.Cos(halfAngle * Mathf.Deg2Rad),
                pullSpeed = pullSpeed, steering = steering, absorbDistance = absorbDistance
            }, tank);
        }

        void OnDrawGizmosSelected()
        {
            if (nozzle == null) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(nozzle.position, absorbDistance);
            foreach (Vector3 axis in new[] { nozzle.up, -nozzle.up, nozzle.right, -nozzle.right })
                Gizmos.DrawRay(nozzle.position, Quaternion.AngleAxis(halfAngle, axis) * nozzle.forward * range);
        }
    }
}
