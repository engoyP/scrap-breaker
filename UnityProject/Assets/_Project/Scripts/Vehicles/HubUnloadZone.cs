using UnityEngine;

namespace ScrapBreaker
{
    public sealed class HubUnloadZone : MonoBehaviour
    {
        public bool locked;
        public bool Contains(Vector3 point)
        {
            var local = transform.InverseTransformPoint(point);
            return Mathf.Abs(local.x) < 3.6f && Mathf.Abs(local.z) < 2.7f;
        }

        public bool RequestSale(Vector3 point, float speed, bool driving)
        {
            if (!Contains(point)) locked = false;
            else if (!locked && driving && Mathf.Abs(speed) <= 2)
            {
                locked = true;
                return true;
            }
            return false;
        }
    }
}
