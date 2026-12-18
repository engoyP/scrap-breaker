using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ToolData : ScriptableObject
    {
        public int level;
        public float range, damage, interval;
        public GameObject model;
    }
}
