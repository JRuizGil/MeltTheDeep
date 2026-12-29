using MeltTheDeep.Tools;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // The key of the heaters and how many are left. Without heaters it is hidden.
    public class HeaterHud : MonoBehaviour
    {
        [SerializeField] HeaterTool tool;
        [SerializeField] GameObject panel;
        [SerializeField] TMP_Text label;

        void Awake()
        {
            if (tool && panel && label) return;
            Debug.LogError("HeaterHud: assign the tool, the panel and the label in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (!tool) return;
            tool.Changed += Refresh;
            Refresh();
        }

        void OnDisable() { if (tool) tool.Changed -= Refresh; }

        void Refresh()
        {
            panel.SetActive(tool.Count > 0);
            label.SetText("Calentador: {0}", tool.Count);
        }
    }
}
