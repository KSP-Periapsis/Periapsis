using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Simple orbit camera that stays behind the primary vessel (camera-local origin).
    /// Looks at the origin where the primary vessel sits.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        [Header("Orbit")]
        public float distance = 50f;
        public float pitch = 15f;
        public float yaw = 0f;

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 10f;

        void LateUpdate()
        {
            // Mouse drag to orbit.
            if (Input.GetMouseButton(1))
            {
                yaw += Input.GetAxis("Mouse X") * rotateSpeed;
                pitch -= Input.GetAxis("Mouse Y") * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -80f, 80f);
            }

            // Scroll to zoom.
            distance -= Input.GetAxis("Mouse ScrollWheel") * zoomSpeed;
            distance = Mathf.Clamp(distance, 5f, 5000f);

            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var offset = rot * new Vector3(0f, 0f, -distance);
            transform.position = offset;
            transform.LookAt(Vector3.zero);
        }
    }
}
