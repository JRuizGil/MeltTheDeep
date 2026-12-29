using TMPro;
using UnityEngine;

namespace MeltTheDeep.World
{
    // How the rack of heaters looks: one hangs for each level left, and a token has the price of the next one.
    // UpgradeRow sells them; this never decides anything.
    public class HeaterRackView : MonoBehaviour
    {
        [SerializeField] UpgradeRow row;
        [Tooltip("As many as levels in the data. They go away in this order")]
        [SerializeField] GameObject[] heaters;

        [Header("Price token")]
        [SerializeField] MeshRenderer tokenRenderer;
        [SerializeField] TMP_Text price;
        [SerializeField] Material affordableMaterial, expensiveMaterial;
        [SerializeField] Color affordableInk = new Color32(18, 50, 74, 255), expensiveInk = new Color32(120, 114, 102, 255);

        void OnEnable()
        {
            row.Bought += Refresh;
            row.Wallet.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            row.Bought -= Refresh;
            row.Wallet.Changed -= Refresh;
        }

        void Refresh()
        {
            for (int i = 0; i < heaters.Length; i++) heaters[i].SetActive(i >= row.Level);
            tokenRenderer.gameObject.SetActive(!row.IsMaxed);
            price.gameObject.SetActive(!row.IsMaxed);
            price.SetText("{0} €", row.Price);
            tokenRenderer.sharedMaterial = row.CanAfford ? affordableMaterial : expensiveMaterial;
            price.color = row.CanAfford ? affordableInk : expensiveInk;
        }
    }
}
