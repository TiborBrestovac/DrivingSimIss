using UnityEngine;

namespace DrivingSim
{
    /// <summary>
    /// Practical task 4 a) + b): simple kinematic ("bicycle") model with manual
    /// control, gear shifting and reverse. Speed is changed directly by
    /// accelerations chosen from the pedals; no forces are involved.
    ///
    ///   v'   = a(throttle, gear) - b(brake) - c(v)
    ///   yaw' = v / L * tan(delta)
    ///   x'   = v * sin(yaw),  z' = v * cos(yaw)
    /// </summary>
    [System.Serializable]
    public class KinematicCarModel : IVehicleModel
    {
        public float wheelBase = 2.7f;
        public float maxAccel = 4.0f;        // m/s^2 in first gear
        public float maxBrakeDecel = 8.5f;   // m/s^2
        public float coastDecel = 0.35f;     // m/s^2 (engine braking, rolling)
        public float dragCoef = 0.00035f;    // m/s^2 per (m/s)^2
        public float maxSteerLockDeg = 32f;
        public float maxLateralAccel = 8f;   // limits steering at speed
        public float maxSpeed = 50f;         // m/s (180 km/h)

        VehicleState s;
        public string Name => "Kinematicki (4a+b)";
        public VehicleState State => s;

        public void Reset(VehicleState state)
        {
            s = state;
            s.forwardSpeed = Vector3.Dot(state.velocity, state.Forward);
            s.lateralSpeed = 0f;
            s.sliding = false;
        }

        public void Step(VehicleInput input, Gearbox gb, SurfaceInfo surface, float dt)
        {
            float v = s.forwardSpeed;

            // --- longitudinal ---
            float a = 0f;
            float ratio = gb.Ratio;
            float rpm = gb.WheelSpeedToRpm(v);
            if (gb.gear != 0 && rpm < gb.redlineRpm)
            {
                float gearFactor = Mathf.Clamp(ratio / gb.ratios[0], 0.3f, 1f);
                float dir = gb.gear > 0 ? 1f : -1f;
                // in reverse only allow ~25 km/h
                if (dir < 0f && v < -7f) gearFactor = 0f;
                a += dir * input.throttle * maxAccel * gearFactor;
            }

            float resist = coastDecel * surface.rollingFactor + dragCoef * v * v;
            float brake = input.brake * maxBrakeDecel * Mathf.Clamp01(surface.friction);
            if (input.handbrake) brake = Mathf.Max(brake, 5f * Mathf.Clamp01(surface.friction));
            a -= 9.81f * surface.gradeSin;

            float vNew = v + a * dt;
            // brakes and resistance oppose motion but never reverse it
            float decel = (brake + resist) * dt;
            if (Mathf.Abs(vNew) <= decel) vNew = 0f;
            else vNew -= Mathf.Sign(vNew) * decel;
            vNew = Mathf.Clamp(vNew, -maxSpeed * 0.3f, maxSpeed);

            // --- steering / heading (bicycle model) ---
            float maxSteer = VehicleMath.MaxSteerAngle(vNew, wheelBase, maxSteerLockDeg, maxLateralAccel);
            s.steerAngle = input.steer * maxSteer;
            float yawRate = vNew / wheelBase * Mathf.Tan(s.steerAngle * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            s.yaw = Mathf.Repeat(s.yaw + yawRate * dt, 360f);

            // --- position ---
            Vector3 fwd = s.Forward;
            s.velocity = fwd * vNew;
            s.position += s.velocity * dt;
            s.forwardSpeed = vNew;
            s.lateralSpeed = 0f;
            s.sliding = false;
            s.rpm = gb.WheelSpeedToRpm(vNew);
        }

        public void ApplyCollision(Vector3 n, float restitution)
        {
            float vn = Vector3.Dot(s.velocity, n);
            if (vn >= 0f) return;
            Vector3 v = s.velocity - (1f + restitution) * vn * n;
            v *= 0.6f;
            s.forwardSpeed = Vector3.Dot(v, s.Forward);
            s.velocity = s.Forward * s.forwardSpeed;
        }

        public void Displace(Vector3 offset) { s.position += offset; }
    }
}
