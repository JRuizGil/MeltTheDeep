using MeltTheDeep.World;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // The key and what it does, only while the player looks at something they can use.
    public class InteractHint : MonoBehaviour
    {
        [SerializeField] Interactor interactor;
        [SerializeField] RectTransform hint;
        [SerializeField] TMP_Text label;

        const float KeyWidth = 62f; // the key and the margins

        IUsable shown;
        string shownText;

        void Awake()
        {
            if (interactor && hint && label) { hint.gameObject.SetActive(false); return; }
            Debug.LogError("InteractHint: assign the interactor, the hint and the label in the Inspector.", this);
            enabled = false;
        }

        void LateUpdate()
        {
            string text = interactor.Current?.Hint; // the same thing can change what it says
            if (interactor.Current == shown && text == shownText) return;
            shown = interactor.Current;
            shownText = text;
            hint.gameObject.SetActive(shown != null);
            if (shown == null) return;
            label.SetText(text);
            hint.sizeDelta = new Vector2(KeyWidth + label.preferredWidth, hint.sizeDelta.y); // as wide as its text
        }
    }
}
