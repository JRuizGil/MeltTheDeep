using MeltTheDeep.World;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // The module where the player is and how much of its goal is melted. The text changes only when a number does.
    public class ModuleHud : MonoBehaviour
    {
        [SerializeField] PoolProgress progress;
        [SerializeField] Transform player;
        [SerializeField] TMP_Text label;

        int shownModule, shownPercent;

        void Awake()
        {
            if (progress && player && label) return;
            Debug.LogError("ModuleHud: assign the progress, the player and the label in the Inspector.", this);
            enabled = false;
        }

        void LateUpdate()
        {
            int module = progress.ModuleAt(player.position.y + 0.5f); // the feet can be a little under the edge
            int percent = Mathf.FloorToInt(progress.Fraction(module) * 100f);
            if (module == shownModule && percent == shownPercent) return;
            shownModule = module;
            shownPercent = percent;
            label.SetText("Módulo {0} · {1} %", module, percent);
        }
    }
}
