using MeltTheDeep.Data;
using MeltTheDeep.Economy;
using UnityEngine;
using UnityEngine.Events;

namespace MeltTheDeep.World
{
    // One upgrade of the shop: look at it and press Use to buy the next level.
    // It does not know what it improves: 'apply' is joined to a property in the Inspector.
    public class UpgradeRow : MonoBehaviour, IUsable
    {
        [SerializeField] UpgradeData data;
        [SerializeField] Wallet wallet;
        [Tooltip("Gets the value of the level just bought")]
        [SerializeField] UnityEvent<float> apply;

        public int Level { get; private set; } // levels bought
        public int LevelCount => data.LevelCount;
        public bool IsMaxed => Level >= data.LevelCount;
        public int Price => IsMaxed ? 0 : data[Level].price;
        public bool CanAfford => wallet.Money >= Price;
        public Wallet Wallet => wallet;

        public event System.Action Bought;

        public string Hint => "Comprar";
        public bool CanUse => !IsMaxed && CanAfford;

        void Awake()
        {
            if (data && wallet) return;
            Debug.LogError("UpgradeRow: assign the data and the wallet in the Inspector.", this);
            gameObject.SetActive(false);
        }

        public void Use(Transform user)
        {
            if (IsMaxed || !wallet.TrySpend(Price)) return;
            apply.Invoke(data[Level].value);
            Level++;
            Bought?.Invoke();
        }
    }
}
