using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ScrapObjectData : ScriptableObject
    {
        public int tier, hp, pieces, price, pickup;
        public bool wood;
    }
}
