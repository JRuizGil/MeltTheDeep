using MeltTheDeep.Economy;
using MeltTheDeep.Water;
using UnityEngine;

namespace MeltTheDeep.World
{
    // Surface station: sells the water of the vacuum and refills the hot water. It starts with the Use action
    // and goes on alone while the player stays near.
    public class ServiceStation : MonoBehaviour, IUsable
    {
        [SerializeField] WaterTank vacuumTank, hotTank;
        [SerializeField] Wallet wallet;

        [Tooltip("Seconds to empty or fill a whole tank, whatever its size: bigger tanks do not mean longer waits")]
        [SerializeField, Min(0.5f)] float wholeTankTime = 7f;
        [SerializeField, Min(0f)] float pricePerLitre = 0.1f;
        [Tooltip("Farther than this it stops (m)")]
        [SerializeField, Min(1f)] float workRadius = 4f;

        Transform user; // who started it. Nobody: stopped

        public bool IsRunning => user;
        bool HasWork => !vacuumTank.IsEmpty || !hotTank.IsFull;

        public string Hint => "Vender y recargar";
        public bool CanUse => !IsRunning && HasWork;
        public void Use(Transform who) => user = who;

        void Awake()
        {
            if (vacuumTank && hotTank && wallet) return;
            Debug.LogError("ServiceStation: assign the two tanks and the wallet in the Inspector.", this);
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!IsRunning) return;
            if (!HasWork || (user.position - transform.position).sqrMagnitude > workRadius * workRadius)
            {
                user = null;
                return;
            }
            // Pays what came out, not what was asked for: in the last frame there is less left
            float share = Time.deltaTime / wholeTankTime;
            wallet.Add(vacuumTank.Remove(vacuumTank.Capacity * share) * pricePerLitre);
            hotTank.Add(hotTank.Capacity * share);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, workRadius);
        }
    }
}
