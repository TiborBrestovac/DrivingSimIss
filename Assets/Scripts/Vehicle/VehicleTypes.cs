using UnityEngine;

namespace DrivingSim
{
    /// <summary>Driver commands for one simulation step (all values already smoothed).</summary>
    public struct VehicleInput
    {
        public float throttle;   // 0..1
        public float brake;      // 0..1
        public float steer;      // -1 (left) .. 1 (right)
        public bool handbrake;
    }

    /// <summary>
    /// Common output of every vehicle model: position (x, y, z) and the three
    /// rotation angles. Because both models produce exactly this structure they
    /// can be switched at runtime without the rest of the simulation noticing.
    /// </summary>
    [System.Serializable]
    public struct VehicleState
    {
        public Vector3 position;     // world position (y is filled in from the ground by CarController)
        public float yaw;            // heading, degrees (0 = +Z, positive = clockwise seen from above)
        public float pitch;          // nose-up angle, degrees (from terrain)
        public float roll;           // right-side-up angle, degrees (from terrain)
        public Vector3 velocity;     // horizontal world velocity, m/s
        public float forwardSpeed;   // signed speed along heading, m/s
        public float lateralSpeed;   // speed to the right of heading, m/s (sliding)
        public float steerAngle;     // front wheel angle, degrees
        public float rpm;            // engine revolutions per minute
        public bool sliding;         // tyres saturated (friction circle exceeded)

        public Vector3 Forward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        public Vector3 Right => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
    }

    /// <summary>Road/terrain properties under the car.</summary>
    public struct SurfaceInfo
    {
        public float friction;        // tyre-road friction coefficient (mu)
        public float rollingFactor;   // multiplier for rolling resistance (grass > asphalt)
        public float gradeSin;        // sine of the slope along the heading (uphill > 0)
    }

    public interface IVehicleModel
    {
        string Name { get; }
        VehicleState State { get; }
        void Reset(VehicleState state);
        void Step(VehicleInput input, Gearbox gearbox, SurfaceInfo surface, float dt);
        /// <summary>Reflects the velocity off an obstacle whose outward normal is n.</summary>
        void ApplyCollision(Vector3 normal, float restitution);
        /// <summary>Moves the car horizontally (used to push it out of obstacles).</summary>
        void Displace(Vector3 offset);
    }

    /// <summary>Gearbox shared by both models: R, N, 1..5. Automatic or manual.</summary>
    [System.Serializable]
    public class Gearbox
    {
        public bool automatic = true;
        public float[] ratios = { 3.6f, 2.1f, 1.45f, 1.05f, 0.82f };
        public float reverseRatio = 3.3f;
        public float finalDrive = 3.9f;
        public float wheelRadius = 0.32f;
        public float idleRpm = 900f;
        public float redlineRpm = 6500f;
        public float upshiftRpm = 5400f;
        public float downshiftRpm = 2000f;

        /// <summary>-1 = reverse, 0 = neutral, 1..n = forward gears.</summary>
        public int gear = 1;
        float shiftCooldown;

        public int GearCount => ratios.Length;
        public float Ratio => gear > 0 ? ratios[gear - 1] : (gear < 0 ? reverseRatio : 0f);

        public string GearLabel => gear < 0 ? "R" : (gear == 0 ? "N" : gear.ToString());

        public void ShiftUp() { if (gear < GearCount) gear++; }
        public void ShiftDown() { if (gear > -1) gear--; }

        /// <summary>Engine rpm for a given wheel speed (m/s) in the current gear.</summary>
        public float WheelSpeedToRpm(float speed)
        {
            float wheelRpm = Mathf.Abs(speed) / wheelRadius * 60f / (2f * Mathf.PI);
            float rpm = wheelRpm * Ratio * finalDrive;
            return Mathf.Max(idleRpm, rpm);
        }

        public void UpdateAutomatic(float rpm, float forwardSpeed, float dt)
        {
            shiftCooldown -= dt;
            if (!automatic || gear <= 0 || shiftCooldown > 0f) return;
            if (rpm > upshiftRpm && gear < GearCount) { gear++; shiftCooldown = 0.6f; }
            else if (rpm < downshiftRpm && gear > 1) { gear--; shiftCooldown = 0.6f; }
        }
    }

    public static class VehicleMath
    {
        /// <summary>
        /// Maximum front wheel angle for the current speed, so that full keyboard
        /// steering produces at most ~maxLateralAccel of lateral acceleration.
        /// </summary>
        public static float MaxSteerAngle(float speed, float wheelBase, float maxLockDeg, float maxLateralAccel)
        {
            float v2 = speed * speed;
            if (v2 < 0.01f) return maxLockDeg;
            float limit = Mathf.Atan(wheelBase * maxLateralAccel / v2) * Mathf.Rad2Deg;
            return Mathf.Min(maxLockDeg, limit);
        }
    }
}
