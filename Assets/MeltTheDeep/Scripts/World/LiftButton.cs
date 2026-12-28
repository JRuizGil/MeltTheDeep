using UnityEngine;

namespace MeltTheDeep.World
{
    // Something that moves the lift: the two buttons of the cabin, and the closed shaft, that calls it.
    public class LiftButton : MonoBehaviour, IUsable
    {
        public enum Action { Up, Down, Call }

        [SerializeField] Lift lift;
        [SerializeField] Action action;
        [Tooltip("Call: it comes to the stop closest to the player")]
        [SerializeField] Transform player;

        bool IsLocked => lift.StopBelow > lift.DeepestStop;
        int CallStop => lift.NearestStop(player.position.y);

        public string Hint => action switch
        {
            Action.Up => "Subir a la superficie",
            Action.Down => IsLocked ? "Funde más hielo para bajar" : "Bajar un módulo",
            _ => CallStop > lift.DeepestStop ? "Completa el módulo de arriba" : "Llamar al ascensor"
        };

        // From outside the cabin its buttons do nothing: it would leave without the player.
        // When it is locked the hint still shows, to say why
        public bool CanUse => action switch
        {
            Action.Up => lift.PlayerInside && !lift.AtSurface,
            Action.Down => lift.PlayerInside && lift.StopBelow <= lift.StopCount - 1,
            _ => !lift.IsMoving
        };

        public void Use(Transform user)
        {
            if (action == Action.Up) lift.GoTo(0);
            else if (action == Action.Call) lift.GoTo(CallStop);
            else if (!IsLocked) lift.GoTo(lift.StopBelow);
        }
    }
}
