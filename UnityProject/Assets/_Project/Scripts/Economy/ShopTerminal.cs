using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ShopTerminal : MonoBehaviour
    {
        public bool Nearby(Vector3 point) => (point - transform.position).sqrMagnitude < 25;
    }
}
