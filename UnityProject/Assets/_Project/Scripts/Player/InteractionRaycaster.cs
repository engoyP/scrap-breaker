using UnityEngine;

namespace ScrapBreaker
{
    public sealed class InteractionRaycaster
    {
        public ScrapPart Target { get; private set; }
        public Vector3 Point { get; private set; }
        public bool AtBed { get; private set; }
        public bool AtSeat { get; private set; }

        public void Scan(Camera view, DumpTrikeController trike, float range)
        {
            Target = null;
            AtBed = AtSeat = false;
            if (!Physics.Raycast(view.transform.position, view.transform.forward, out var hit,
                Mathf.Max(range, 3.5f), ~(1 << 10), QueryTriggerInteraction.Ignore)) return;
            Point = hit.point;
            if (hit.distance <= range) Target = hit.collider.GetComponentInParent<ScrapPart>();
            if (hit.distance > 3.5f || hit.collider.gameObject != trike.gameObject) return;
            AtBed = trike.transform.InverseTransformPoint(Point).z < -.05f;
            AtSeat = !AtBed;
        }
    }
}
