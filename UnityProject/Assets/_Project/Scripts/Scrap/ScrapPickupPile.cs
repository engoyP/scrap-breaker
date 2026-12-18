using UnityEngine;

namespace ScrapBreaker
{
    [System.Serializable]
    public sealed class PileState
    {
        public int kind;
        public Vector3 position;
        public InventorySystem stock;
    }

    public sealed class ScrapPickupPile : MonoBehaviour
    {
        public PileState state;
    }
}
