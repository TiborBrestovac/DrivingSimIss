using UnityEngine;
using UnityEngine.InputSystem;

namespace DrivingSim
{
    /// <summary>
    /// Reads keyboard input, steps the vehicle model (kinematic for now; a dynamic
    /// model can later be plugged in through IVehicleModel), places the car on the
    /// ground (y, pitch, roll from 4 ray casts) and handles collisions.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Model")]
        public KinematicCarModel kinematicModel = new KinematicCarModel();
        public Gearbox gearbox = new Gearbox();

        [Header("Geometry (for ground sampling)")]
        public float wheelBase = 2.7f;
        public float track = 1.6f;

        [Header("Environment")]
        public RoadPath road;
        [Tooltip("Multiplied with the surface friction (set by the scenario for slippery road).")]
        public float frictionMultiplier = 1f;

        [Header("Steering feel")]
        public float steerSpeed = 2.2f;
        public float steerReturnSpeed = 4f;

        // ---- public state for HUD / visuals / audio ----
        public IVehicleModel Model { get; private set; }
        public VehicleState State => Model.State;
        public VehicleInput CurrentInput { get; private set; }
        public float SpeedKmh => Mathf.Abs(Model.State.forwardSpeed) * 3.6f;
        public bool LeftBlinker { get; private set; }
        public bool RightBlinker { get; private set; }
        public bool Hazard { get; private set; }
        public bool Headlights { get; set; }
        public bool Horn { get; private set; }
        public bool OnRoad { get; private set; }
        public float RoadDistance { get; private set; } = -1f;
        public float RoadLateral { get; private set; }
        public int CollisionCount { get; private set; }
        public float LastCollisionTime { get; private set; } = -100f;
        public string LastCollisionWith { get; private set; } = "";
        public float CurrentFriction { get; private set; } = 1f;

        /// <summary>Blink phase shared by visuals, HUD and audio (1.4 Hz).</summary>
        public static bool BlinkPhase => (Time.time % 0.7f) < 0.35f;
        public bool LeftIndicatorLit => (LeftBlinker || Hazard) && BlinkPhase;
        public bool RightIndicatorLit => (RightBlinker || Hazard) && BlinkPhase;

        Rigidbody rb;
        float steer;
        float smoothedY, smoothedPitch, smoothedRoll;
        bool groundInit;
        readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            kinematicModel.wheelBase = wheelBase;
            Model = kinematicModel;
            var s = new VehicleState { position = transform.position, yaw = transform.eulerAngles.y };
            Model.Reset(s);
        }

        /// <summary>Swaps the vehicle model, keeping position, heading and velocity.</summary>
        public void SetModel(IVehicleModel model)
        {
            VehicleState s = Model.State;
            Model = model;
            Model.Reset(s);
        }

        /// <summary>Places the car at a point with a heading, at rest.</summary>
        public void Teleport(Vector3 position, float yawDeg)
        {
            var s = new VehicleState { position = position, yaw = yawDeg };
            Model.Reset(s);
            groundInit = false;
            steer = 0f;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDeg, 0f));
            if (rb != null) { rb.position = position; rb.rotation = transform.rotation; }
            RoadDistance = -1f;
            if (gearbox.gear < 0) gearbox.gear = 1;
        }

        /// <summary>Teleports the car to the right lane of the closest road point.</summary>
        public void ResetToRoad()
        {
            if (road == null) return;
            float s = road.Project(transform.position, RoadDistance, out _);
            Vector3 p = road.GetLanePoint(s, road.laneWidth * 0.5f);
            Vector3 t = road.GetTangent(s);
            Teleport(p, Mathf.Atan2(t.x, t.z) * Mathf.Rad2Deg);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.tKey.wasPressedThisFrame) gearbox.automatic = !gearbox.automatic;
            if (!gearbox.automatic)
            {
                if (kb.leftShiftKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame) gearbox.ShiftUp();
                if (kb.leftCtrlKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame) gearbox.ShiftDown();
            }
            if (kb.rKey.wasPressedThisFrame && Mathf.Abs(State.forwardSpeed) < 1.5f)
                gearbox.gear = gearbox.gear < 0 ? 1 : -1;
            if (kb.qKey.wasPressedThisFrame) { LeftBlinker = !LeftBlinker; RightBlinker = false; }
            if (kb.eKey.wasPressedThisFrame) { RightBlinker = !RightBlinker; LeftBlinker = false; }
            if (kb.xKey.wasPressedThisFrame) Hazard = !Hazard;
            if (kb.lKey.wasPressedThisFrame) Headlights = !Headlights;
            if (kb.backspaceKey.wasPressedThisFrame) ResetToRoad();
            Horn = kb.hKey.isPressed;

            // blinker auto-cancel after a completed turn is not simulated – press again to cancel
        }

        VehicleInput ReadInput(float dt)
        {
            var kb = Keyboard.current;
            var input = new VehicleInput();
            if (kb == null) return input;

            bool gas = kb.wKey.isPressed || kb.upArrowKey.isPressed;
            bool brk = kb.sKey.isPressed || kb.downArrowKey.isPressed;
            float target = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) target -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) target += 1f;

            float rate = (Mathf.Abs(target) < 0.01f || Mathf.Sign(target) != Mathf.Sign(steer)) ? steerReturnSpeed : steerSpeed;
            steer = Mathf.MoveTowards(steer, target, rate * dt);

            input.steer = steer;
            input.handbrake = kb.spaceKey.isPressed;

            // In reverse gear W still means "drive" (backwards) and S brakes.
            input.throttle = gas ? 1f : 0f;
            input.brake = brk ? 1f : 0f;
            return input;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            VehicleInput input = ReadInput(dt);
            CurrentInput = input;

            SurfaceInfo surface = SampleSurface(out float groundY, out float pitch, out float roll);

            gearbox.UpdateAutomatic(Model.State.rpm, Model.State.forwardSpeed, dt);
            Model.Step(input, gearbox, surface, dt);

            // keep inside the terrain
            VehicleState s = Model.State;
            var terr = Terrain.activeTerrain;
            float lim = terr != null ? terr.terrainData.size.x * 0.5f - 15f : 1280f;
            if (Mathf.Abs(s.position.x) > lim || Mathf.Abs(s.position.z) > lim)
            {
                Vector3 n = -new Vector3(s.position.x, 0f, s.position.z).normalized;
                Model.ApplyCollision(n, 0.2f);
                Model.Displace(n * 0.5f);
                s = Model.State;
            }

            // ground following (y, pitch, roll) – the model outputs x, z and yaw
            SampleGround(s.position, s.yaw, out groundY, out pitch, out roll);
            if (!groundInit) { smoothedY = groundY; smoothedPitch = pitch; smoothedRoll = roll; groundInit = true; }
            smoothedY = Mathf.Lerp(smoothedY, groundY, 0.5f);
            smoothedPitch = Mathf.Lerp(smoothedPitch, pitch, 0.3f);
            smoothedRoll = Mathf.Lerp(smoothedRoll, roll, 0.3f);
            // feed the height back so the model's position (x, y, z) matches the ground
            Model.Displace(new Vector3(0f, smoothedY - s.position.y, 0f));

            Vector3 pos = new Vector3(s.position.x, smoothedY, s.position.z);
            Quaternion rot = Quaternion.Euler(-smoothedPitch, s.yaw, smoothedRoll);
            rb.MovePosition(pos);
            rb.MoveRotation(rot);

            if (road != null)
            {
                RoadDistance = road.Project(pos, RoadDistance, out float lat);
                RoadLateral = lat;
            }
        }

        SurfaceInfo SampleSurface(out float y, out float pitch, out float roll)
        {
            VehicleState s = Model.State;
            SampleGround(s.position, s.yaw, out y, out pitch, out roll);
            var info = new SurfaceInfo
            {
                friction = (OnRoad ? 1.0f : 0.75f) * frictionMultiplier,
                rollingFactor = OnRoad ? 1f : 4f,
                gradeSin = Mathf.Sin(pitch * Mathf.Deg2Rad)
            };
            CurrentFriction = info.friction;
            return info;
        }

        void SampleGround(Vector3 pos, float yaw, out float y, out float pitch, out float roll)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 f = q * Vector3.forward * (wheelBase * 0.5f);
            Vector3 r = q * Vector3.right * (track * 0.5f);
            bool road1, road2, road3, road4;
            float hFL = GroundHeight(pos + f - r, out road1);
            float hFR = GroundHeight(pos + f + r, out road2);
            float hRL = GroundHeight(pos - f - r, out road3);
            float hRR = GroundHeight(pos - f + r, out road4);
            OnRoad = (road1 ? 1 : 0) + (road2 ? 1 : 0) + (road3 ? 1 : 0) + (road4 ? 1 : 0) >= 2;
            y = (hFL + hFR + hRL + hRR) * 0.25f;
            pitch = Mathf.Atan2((hFL + hFR) - (hRL + hRR), 2f * wheelBase) * Mathf.Rad2Deg;
            roll = Mathf.Atan2((hFR + hRR) - (hFL + hRL), 2f * track) * Mathf.Rad2Deg;
        }

        float GroundHeight(Vector3 p, out bool isRoad)
        {
            isRoad = false;
            Vector3 origin = new Vector3(p.x, p.y + 30f, p.z);
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 200f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var gs = hits[i].collider.GetComponentInParent<GroundSurface>();
                if (gs == null) continue;
                if (hits[i].point.y > best)
                {
                    best = hits[i].point.y;
                    isRoad = gs.isRoad;
                }
            }
            if (float.IsNegativeInfinity(best))
            {
                // fallback: terrain sample (e.g. before colliders are ready)
                var t = Terrain.activeTerrain;
                best = t != null ? t.SampleHeight(p) + t.transform.position.y : p.y;
            }
            return best;
        }

        // ---------------- collisions (task 11 b + c) ----------------

        void OnTriggerEnter(Collider other) { HandleHit(other, true); }
        void OnTriggerStay(Collider other) { HandleHit(other, false); }

        void HandleHit(Collider other, bool first)
        {
            if (!enabled) return;
            if (other.GetComponentInParent<GroundSurface>() != null) return;
            if (other.transform.IsChildOf(transform)) return;

            Vector3 c = transform.position + Vector3.up * 0.8f;
            Vector3 cp = other.ClosestPoint(c);
            Vector3 n = c - cp;
            n.y = 0f;
            if (n.sqrMagnitude < 1e-4f)
            {
                n = other.bounds.center - c;
                n.y = 0f;
                n = -n;
            }
            if (n.sqrMagnitude < 1e-4f) n = -State.Forward * Mathf.Sign(State.forwardSpeed + 0.001f);
            n.Normalize();

            Model.ApplyCollision(n, 0.25f);
            Model.Displace(n * (first ? 0.15f : 0.08f));

            if (first || Time.time - LastCollisionTime > 1f)
            {
                if (Time.time - LastCollisionTime > 0.5f) CollisionCount++;
                LastCollisionTime = Time.time;
                LastCollisionWith = other.gameObject.name;
            }
        }
    }
}
