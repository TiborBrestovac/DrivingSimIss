using UnityEngine;

namespace DrivingSim
{
    /// <summary>
    /// Animates the player's car model: wheel spin + steering, blinkers (task 10),
    /// head/tail lights (task 13). References are filled in by the world builder.
    /// </summary>
    public class CarVisuals : MonoBehaviour
    {
        public CarController car;
        public Transform[] frontWheels;
        public Transform[] rearWheels;
        public float wheelRadius = 0.34f;

        public Renderer[] leftSignals;
        public Renderer[] rightSignals;
        public Renderer[] headLightRenderers;
        public Renderer[] tailLightRenderers;
        public Light[] headLights;

        public Material signalOnMaterial;
        public Material headLightOnMaterial;
        public Material tailLightOnMaterial;

        [Header("Steering Wheel")]
        public Transform steeringWheel;
        public float steeringWheelMultiplier = 12f;
        public Vector3 steeringWheelAxis = Vector3.forward;

        WheelInfo[] wheels;
        Material[] leftOff, rightOff, headOff, tailOff;
        float spin;
        private Quaternion steeringWheelBaseRotation;

        struct WheelInfo
        {
            public Transform t;
            public Quaternion baseRot;
            public Vector3 axleLocal;     // axle axis in the wheel's own space
            public Vector3 upParent;      // car up axis in the wheel's parent space
            public float spinSign;
            public bool front;
        }

        void Start()
        {
            if (car == null) car = GetComponentInParent<CarController>();
            var list = new System.Collections.Generic.List<WheelInfo>();
            if (frontWheels != null) foreach (var w in frontWheels) if (w) list.Add(MakeWheel(w, true));
            if (rearWheels != null) foreach (var w in rearWheels) if (w) list.Add(MakeWheel(w, false));
            if (steeringWheel != null) steeringWheelBaseRotation = steeringWheel.localRotation;
            wheels = list.ToArray();
            leftOff = Originals(leftSignals);
            rightOff = Originals(rightSignals);
            headOff = Originals(headLightRenderers);
            tailOff = Originals(tailLightRenderers);
        }

        WheelInfo MakeWheel(Transform w, bool front)
        {
            var info = new WheelInfo { t = w, baseRot = w.localRotation, front = front };
            info.axleLocal = SmallestAxis(w);
            Transform root = car != null ? car.transform : transform;
            info.upParent = w.parent != null ? w.parent.InverseTransformDirection(root.up).normalized : Vector3.up;
            Vector3 axleWorld = w.TransformDirection(info.axleLocal);
            info.spinSign = Vector3.Dot(axleWorld, root.right) >= 0f ? 1f : -1f;
            return info;
        }

        /// <summary>Axis of the thinnest extent of the mesh (= wheel axle for a wheel).</summary>
        public static Vector3 SmallestAxis(Transform t)
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return Vector3.right;
            Vector3 s = Vector3.Scale(mf.sharedMesh.bounds.size, t.localScale);
            s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            if (s.x <= s.y && s.x <= s.z) return Vector3.right;
            if (s.y <= s.x && s.y <= s.z) return Vector3.up;
            return Vector3.forward;
        }

        static Material[] Originals(Renderer[] rs)
        {
            if (rs == null) return new Material[0];
            var m = new Material[rs.Length];
            for (int i = 0; i < rs.Length; i++) m[i] = rs[i] ? rs[i].sharedMaterial : null;
            return m;
        }

        static void SetLit(Renderer[] rs, Material[] off, Material on, bool lit)
        {
            if (rs == null) return;
            for (int i = 0; i < rs.Length; i++)
            {
                if (!rs[i]) continue;
                Material target = lit && on != null ? on : off[i];
                if (rs[i].sharedMaterial != target) rs[i].sharedMaterial = target;
            }
        }

        void LateUpdate()
        {
            if (car == null || car.Model == null) return;
            VehicleState s = car.State;

            //steering wheel
            if (steeringWheel != null)
            {
                float wheelAngle = -s.steerAngle * steeringWheelMultiplier;

                steeringWheel.localRotation =
                    steeringWheelBaseRotation *
                    Quaternion.AngleAxis(wheelAngle, steeringWheelAxis);
            }

            spin += s.forwardSpeed / Mathf.Max(0.05f, wheelRadius) * Mathf.Rad2Deg * Time.deltaTime;
            spin = Mathf.Repeat(spin, 360f);
            if (wheels != null)
            {
                foreach (var w in wheels)
                {
                    Quaternion steerQ = w.front ? Quaternion.AngleAxis(s.steerAngle, w.upParent) : Quaternion.identity;
                    w.t.localRotation = steerQ * w.baseRot * Quaternion.AngleAxis(spin * w.spinSign, w.axleLocal);
                }
            }

            SetLit(leftSignals, leftOff, signalOnMaterial, car.LeftIndicatorLit);
            SetLit(rightSignals, rightOff, signalOnMaterial, car.RightIndicatorLit);
            SetLit(headLightRenderers, headOff, headLightOnMaterial, car.Headlights);
            bool braking = car.CurrentInput.brake > 0.1f;
            SetLit(tailLightRenderers, tailOff, tailLightOnMaterial, car.Headlights || braking);
            if (headLights != null)
                foreach (var l in headLights) if (l) l.enabled = car.Headlights;
        }
    }
}
