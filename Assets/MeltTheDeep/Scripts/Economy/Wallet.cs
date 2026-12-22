using UnityEngine;

namespace MeltTheDeep.Economy
{
    // The player's money. Same idea as WaterTank: it keeps a number and tells when it changes.
    public class Wallet : MonoBehaviour
    {
        public float Money { get; private set; }
        public event System.Action Changed;

        public void Add(float amount)
        {
            if (amount <= 0f) return;
            Money += amount;
            Changed?.Invoke();
        }

        // All or nothing: without enough money it takes nothing
        public bool TrySpend(float amount)
        {
            if (amount > Money) return false;
            Money -= amount;
            Changed?.Invoke();
            return true;
        }
    }
}
