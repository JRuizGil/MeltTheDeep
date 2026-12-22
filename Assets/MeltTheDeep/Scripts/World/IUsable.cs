using UnityEngine;

namespace MeltTheDeep.World
{
    // Anything the player can look at and use with the Use action. A new one only needs these three things:
    // Interactor and InteractHint do not change.
    public interface IUsable
    {
        string Hint { get; }  // what the key does, for the HUD
        bool CanUse { get; }  // false: no hint, and the key does nothing
        void Use(Transform user);
    }
}
