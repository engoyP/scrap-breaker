using UnityEngine;

namespace ScrapBreaker
{
    public sealed class DumpTrikeController : MonoBehaviour
    {
        public Vector3 garage;
        public Transform beaconShutter;
        public float Speed { get; private set; }
        public readonly VehicleCargoBed bed = new VehicleCargoBed();
        static readonly Vector3[] Exits = { Vector3.right * 1.5f, Vector3.left * 1.5f,
            Vector3.back * 2.2f, Vector3.forward * 2.2f };
        static readonly Vector3 HalfSize = new Vector3(.84f,.68f,1.42f);

        void Update()
        {
            if (beaconShutter) beaconShutter.Rotate(0, 135f * Time.deltaTime, 0);
        }

        public void Drive()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            float target = Input.GetAxisRaw("Vertical") * (Input.GetKey(KeyCode.LeftShift) ? 13 : 9);
            Speed = Input.GetKey(KeyCode.Space) ? 0 : Mathf.MoveTowards(Speed, target, 13 * dt);
            float steer = Input.GetAxisRaw("Horizontal") * dt * 85;
            var facing = transform.rotation * Quaternion.Euler(0, steer, 0);
            Vector3 next = transform.position + facing * Vector3.forward * (Speed * dt);
            if (Free(next, facing)) transform.SetPositionAndRotation(next, facing);
            else Speed = 0;
        }

        static bool Free(Vector3 position, Quaternion facing, bool checkPlayer = true)
        {
            return Mathf.Abs(position.x) < 36 && position.z > -10 && position.z < 69 &&
                !Physics.CheckBox(position + Vector3.up * .75f, HalfSize, facing,
                    (1 << 0) | (checkPlayer ? 1 << 10 : 0), QueryTriggerInteraction.Ignore);
        }

        public void RestoreParking(Vector3 point, float yaw)
        {
            // The player has not been restored yet. Only the ground and yard obstacles count.
            point.y = garage.y;
            if (Free(point, Quaternion.Euler(0, yaw, 0), false)) Park(point, yaw);
            else Park(garage, 0);
        }

        public bool RecoverNearby()
        {
            Speed = 0;
            for (int step = 1; step <= 2; step++)
            foreach (var offset in Exits)
            {
                var point = transform.TransformPoint(offset * step);
                if (!Free(point, transform.rotation)) continue;
                Park(point, transform.eulerAngles.y);
                return true;
            }
            return false;
        }

        void Park(Vector3 point, float yaw)
        {
            Speed = 0;
            transform.SetPositionAndRotation(point, Quaternion.Euler(0, yaw, 0));
        }

        public bool Recall()
        {
            if (!Free(garage, Quaternion.identity)) return false;
            Park(garage, 0);
            return true;
        }

        public bool TryExit(out Vector3 point)
        {
            Speed = 0;
            foreach (var offset in Exits)
            {
                var p = transform.TransformPoint(offset);
                if (!Physics.Raycast(p + Vector3.up, Vector3.down, out var floor, 2, 1 << 9)) continue;
                if (Vector3.Dot(floor.normal, Vector3.up) < .85f) continue;
                point = floor.point + Vector3.up * .04f;
                if (!Physics.CheckCapsule(point + Vector3.up * .36f, point + Vector3.up * 1.48f,
                    .34f, (1 << 0) | (1 << 8))) return true;
            }
            point = default;
            return false;
        }
    }
}
