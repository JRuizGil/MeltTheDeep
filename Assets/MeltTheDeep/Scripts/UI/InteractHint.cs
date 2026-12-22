using MeltTheDeep.World;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // The key and what it does, only while the player looks at something they can use.
    public class InteractHint : MonoBehaviour
    {
        [SerializeField] Interactor interactor;
        [SerializeField] GameObject hint;
        [SerializeField] TMP_Text label;

        IUsable shown;

        void Awake()
        {
            if (interactor && hint && label) { hint.SetActive(false); return; }
            Debug.LogError("InteractHint: assign the interactor, the hint and the label in the Inspector.", this);
            enabled = false;
        }

        void LateUpdate()
        {
            if (interactor.Current == shown) return;
            shown = interactor.Current;
            hint.SetActive(shown != null);
            if (shown != null) label.SetText(shown.Hint);
        }
    }
}
