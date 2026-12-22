using UnityEngine;

namespace MeltTheDeep.Data
{
    // What each level of an upgrade costs and gives. Only data: the level the player has lives in UpgradeRow.
    [CreateAssetMenu(menuName = "Melt the Deep/Upgrade", fileName = "Upgrade_")]
    public class UpgradeData : ScriptableObject
    {
        [System.Serializable]
        public struct Level
        {
            [Min(0)] public int price;
            [Tooltip("The new value, not what is added")]
            public float value;
        }

        [SerializeField] Level[] levels;

        public int LevelCount => levels.Length;
        public Level this[int level] => levels[level];
    }
}
