using UnityEngine;

namespace DrivingSim
{
    /// <summary>Chase camera: follows the car from behind and above, smoothly.</summary>
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public Transform target;
        public float distance = 7.5f;
        public float height = 2.6f;
        public float lookHeight = 1.2f;
        public float followSharpness = 6f;

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        void LateUpdate()
        {
            if (target == null) return;
            Vector3 desired = target.position - Flat(target.forward) * distance + Vector3.up * height;
            if ((transform.position - desired).sqrMagnitude > 2500f) transform.position = desired; // after a teleport
            float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, k);

            // keep the camera above the terrain
            var t = Terrain.activeTerrain;
            if (t != null)
            {
                float gy = t.SampleHeight(transform.position) + t.transform.position.y + 0.5f;
                if (transform.position.y < gy) transform.position = new Vector3(transform.position.x, gy, transform.position.z);
            }
            transform.LookAt(target.position + Vector3.up * lookHeight);
        }
    }
}
