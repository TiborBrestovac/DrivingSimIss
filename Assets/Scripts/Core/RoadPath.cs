using UnityEngine;

namespace DrivingSim
{
    /// <summary>
    /// Centre line of the closed road loop, sampled at a constant spacing.
    /// Used by the player (road distance), traffic (lane following) and the scenario.
    /// </summary>
    public class RoadPath : MonoBehaviour
    {
        public Vector3[] points;
        public float spacing = 2f;
        public float roadWidth = 8f;
        public float laneWidth = 3.6f;

        [Header("Zones (distance along the road, m)")]
        public Vector2 suburbZone = new Vector2(600f, 1300f);
        public Vector2 cityZone = new Vector2(2500f, 3150f);

        public int Count => points != null ? points.Length : 0;
        public float Length => Count * spacing;

        public float Wrap(float s)
        {
            float L = Length;
            if (L <= 0f) return 0f;
            s %= L;
            if (s < 0f) s += L;
            return s;
        }

        /// <summary>Signed shortest along-road difference b - a in (-L/2, L/2].</summary>
        public float Delta(float a, float b)
        {
            float L = Length;
            float d = Wrap(b - a);
            if (d > L * 0.5f) d -= L;
            return d;
        }

        public static bool InZone(float s, Vector2 zone) => s >= zone.x && s <= zone.y;

        public Vector3 GetPoint(float s)
        {
            s = Wrap(s);
            float f = s / spacing;
            int i = (int)f;
            float t = f - i;
            int n = Count;
            return Vector3.Lerp(points[i % n], points[(i + 1) % n], t);
        }

        public Vector3 GetTangent(float s)
        {
            Vector3 d = GetPoint(s + spacing) - GetPoint(s - spacing);
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
        }

        public Vector3 GetRight(float s)
        {
            Vector3 t = GetTangent(s);
            Vector3 r = Vector3.Cross(Vector3.up, t);
            r.y = 0f;
            return r.normalized;
        }

        public Vector3 GetLanePoint(float s, float lateral) => GetPoint(s) + GetRight(s) * lateral;

        /// <summary>
        /// Distance along the road of the closest centre-line point, and the signed
        /// lateral offset (positive = right of the driving direction of the path).
        /// hintS &lt; 0 forces a full search.
        /// </summary>
        public float Project(Vector3 pos, float hintS, out float lateral)
        {
            int n = Count;
            lateral = 0f;
            if (n < 2) return 0f;
            int best = 0;
            float bestD = float.MaxValue;
            if (hintS >= 0f)
            {
                int c = Mathf.RoundToInt(Wrap(hintS) / spacing);
                for (int k = -150; k <= 150; k++)
                {
                    int i = ((c + k) % n + n) % n;
                    float d = SqrXZ(points[i], pos);
                    if (d < bestD) { bestD = d; best = i; }
                }
            }
            if (hintS < 0f || bestD > 40f * 40f)
            {
                for (int i = 0; i < n; i++)
                {
                    float d = SqrXZ(points[i], pos);
                    if (d < bestD) { bestD = d; best = i; }
                }
            }
            // refine on the neighbouring segments
            float sBest = best * spacing;
            float bestSeg = float.MaxValue;
            for (int k = -1; k <= 0; k++)
            {
                int i0 = ((best + k) % n + n) % n;
                int i1 = (i0 + 1) % n;
                Vector3 a = points[i0], b = points[i1];
                Vector2 ab = new Vector2(b.x - a.x, b.z - a.z);
                Vector2 ap = new Vector2(pos.x - a.x, pos.z - a.z);
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                Vector2 q = ab * t - ap;
                float d = q.sqrMagnitude;
                if (d < bestSeg) { bestSeg = d; sBest = (i0 + t) * spacing; }
            }
            sBest = Wrap(sBest);
            Vector3 p = GetPoint(sBest);
            Vector3 off = pos - p; off.y = 0f;
            lateral = Vector3.Dot(off, GetRight(sBest));
            return sBest;
        }

        static float SqrXZ(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (Count < 2) return;
            Gizmos.color = Color.yellow;
            for (int i = 0; i < Count; i += 5)
                Gizmos.DrawLine(points[i] + Vector3.up, points[(i + 5) % Count] + Vector3.up);
        }
#endif
    }
}
