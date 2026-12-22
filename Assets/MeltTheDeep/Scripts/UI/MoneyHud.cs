using MeltTheDeep.Economy;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // Shows the money. The text changes only when the whole number does.
    public class MoneyHud : MonoBehaviour
    {
        [SerializeField] Wallet wallet;
        [SerializeField] TMP_Text label;

        int shown = -1;

        void Awake()
        {
            if (wallet && label) return;
            Debug.LogError("MoneyHud: assign the wallet and the label in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (!wallet || !label) return;
            wallet.Changed += Refresh;
            Refresh(); // the event only tells changes: the first value is asked for
        }

        void OnDisable() { if (wallet) wallet.Changed -= Refresh; }

        void Refresh()
        {
            int money = Mathf.FloorToInt(wallet.Money + 0.01f);
            if (money == shown) return;
            shown = money;
            label.SetText("{0} €", money);
        }
    }
}
