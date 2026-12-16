using UnityEngine;

namespace DrivingSim
{
    /// <summary>Marks colliders the car drives on (road mesh, terrain). They are not obstacles.</summary>
    public class GroundSurface : MonoBehaviour
    {
        public bool isRoad;
        public float friction = 1.0f;
        public float rollingFactor = 1.0f;
    }
}
