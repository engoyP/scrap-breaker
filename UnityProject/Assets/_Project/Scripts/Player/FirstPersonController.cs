using UnityEngine;

namespace ScrapBreaker
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        public Camera view;
        CharacterController motor;
        float yaw, pitch, vertical, coyote, jumpBuffer;
        public Vector3 Position => transform.position;

        public void Place(Vector3 point, float heading)
        {
            if (!motor) motor = GetComponent<CharacterController>();
            motor.enabled = false;
            motor.stepOffset = 0.4f;
            transform.SetPositionAndRotation(point, Quaternion.Euler(0, heading, 0));
            view.transform.SetParent(transform, false);
            view.transform.localPosition = Vector3.up * 1.65f;
            view.transform.localRotation = Quaternion.identity;
            yaw = heading;
            pitch = vertical = coyote = jumpBuffer = 0f;
            motor.enabled = true;
        }

        public void Board(Transform vehicle)
        {
            motor.enabled = false;
            view.transform.SetParent(vehicle, false);
            view.transform.localPosition = new Vector3(0, 1.7f, .35f);
            view.transform.localRotation = Quaternion.identity;
            coyote = jumpBuffer = 0f;
        }

        public void Walk(float boost)
        {
            float dt = Mathf.Min(0.1f, Time.deltaTime);
            yaw += Input.GetAxisRaw("Mouse X") * 2f;
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -83f, 83f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            view.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            var direction = transform.forward * Input.GetAxisRaw("Vertical") + transform.right * Input.GetAxisRaw("Horizontal");
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float speed = sprint ? 8.2f : 5.2f;
            if (Input.GetKeyDown(KeyCode.Space)) jumpBuffer = 0.12f;
            else jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);

            if (motor.isGrounded)
            {
                coyote = 0.11f;
                if (vertical < 0f) vertical = -3f;
            }
            else
            {
                coyote = Mathf.Max(0f, coyote - dt);
            }

            if (jumpBuffer > 0f && coyote > 0f)
            {
                vertical = 6.5f;
                jumpBuffer = coyote = 0f;
            }

            vertical = Mathf.Max(-36f, vertical - 19f * dt);
            motor.Move((Vector3.ClampMagnitude(direction, 1f) * speed * boost + Vector3.up * vertical) * dt);
        }
    }
}
