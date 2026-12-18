using UnityEngine;

namespace ScrapBreaker
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        public Camera view;
        CharacterController motor;
        float yaw, pitch, vertical;
        public Vector3 Position => transform.position;

        public void Place(Vector3 point, float heading)
        {
            if (!motor) motor = GetComponent<CharacterController>();
            motor.enabled = false;
            transform.SetPositionAndRotation(point, Quaternion.Euler(0, heading, 0));
            view.transform.SetParent(transform, false);
            view.transform.localPosition = Vector3.up * 1.65f;
            view.transform.localRotation = Quaternion.identity;
            yaw = heading;
            pitch = vertical = 0;
            motor.enabled = true;
        }

        public void Board(Transform vehicle)
        {
            motor.enabled = false;
            view.transform.SetParent(vehicle, false);
            view.transform.localPosition = new Vector3(0, 1.7f, .35f);
            view.transform.localRotation = Quaternion.identity;
        }

        public void Walk(float boost)
        {
            yaw += Input.GetAxisRaw("Mouse X") * 2;
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2, -83, 83);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            var direction = transform.forward * Input.GetAxisRaw("Vertical") + transform.right * Input.GetAxisRaw("Horizontal");
            float speed = Input.GetKey(KeyCode.LeftShift) ? 7 : 4.5f;
            if (motor.isGrounded) vertical = Input.GetKeyDown(KeyCode.Space) ? 6 : -2;
            vertical -= 19 * Time.deltaTime;
            motor.Move((Vector3.ClampMagnitude(direction, 1) * speed * boost + Vector3.up * vertical) * Time.deltaTime);
        }
    }
}
