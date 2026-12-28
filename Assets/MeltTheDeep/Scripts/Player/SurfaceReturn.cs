using UnityEngine;
using UnityEngine.InputSystem;

namespace MeltTheDeep.Player
{
    // Takes the player back to the surface: without hot water there is no other way out of a deep hole.
    // The lift is the normal way up; this is the way out when the player can't reach it.
    [RequireComponent(typeof(CharacterController))]
    public class SurfaceReturn : MonoBehaviour
    {
        [Tooltip("The action has a Hold interaction: a short press does nothing")]
        [SerializeField] InputActionReference returnAction;
        [Tooltip("On something that never melts. The player also looks where it looks")]
        [SerializeField] Transform surfacePoint;

        CharacterController controller;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (returnAction && surfacePoint) return;
            Debug.LogError("SurfaceReturn: assign returnAction and surfacePoint in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()  { if (returnAction) returnAction.action.Enable(); }
        void OnDisable() { if (returnAction) returnAction.action.Disable(); }

        void Update()
        {
            if (!returnAction.action.WasPerformedThisFrame()) return;
            controller.enabled = false; // while it is on, it undoes any move that is not its own
            transform.SetPositionAndRotation(surfacePoint.position, surfacePoint.rotation);
            controller.enabled = true;
        }
    }
}
