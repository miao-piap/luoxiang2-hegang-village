using UnityEngine;

namespace Luo2.Rig2D
{
    /// Analytic two-bone IK for arm/leg chains (shoulder-elbow-hand,
    /// hip-knee-foot). Weight blends with Animator pose; aim mode sets
    /// weight 1 so the hand (and weapon) tracks the target.
    public class TwoBoneIK2D : MonoBehaviour
    {
        public Transform root;   // shoulder / hip
        public Transform mid;    // elbow / knee
        public Transform end;    // hand / foot
        public Transform target;
        [Range(0f, 1f)] public float weight = 0f;
        public float bendSign = -1f; // elbow/knee bend direction

        float lenA, lenB;
        void Start()
        {
            if (root && mid && end)
            {
                lenA = Vector2.Distance(root.position, mid.position);
                lenB = Vector2.Distance(mid.position, end.position);
            }
        }

        void LateUpdate()
        {
            if (weight <= 0.001f || root == null || mid == null || end == null || target == null) return;
            Vector2 r = root.position;
            Vector2 t = target.position;
            float dist = Mathf.Clamp(Vector2.Distance(r, t), 0.05f, lenA + lenB - 0.001f);
            float cosA = Mathf.Clamp((lenA * lenA + dist * dist - lenB * lenB) / (2f * lenA * dist), -1f, 1f);
            float angToTarget = Mathf.Atan2(t.y - r.y, t.x - r.x);
            float angRoot = angToTarget + bendSign * Mathf.Acos(cosA);
            Vector2 midPos = r + new Vector2(Mathf.Cos(angRoot), Mathf.Sin(angRoot)) * lenA;
            Vector2 endPos = r + (t - r).normalized * dist;
            float angMid = Mathf.Atan2(endPos.y - midPos.y, endPos.x - midPos.x);

            // rest direction of each segment in bind pose is "down" (-Y)
            float rootZ = (angRoot * Mathf.Rad2Deg) + 90f;
            float midZ = (angMid * Mathf.Rad2Deg) + 90f;
            root.rotation = Quaternion.Slerp(root.rotation, Quaternion.Euler(0, 0, rootZ), weight);
            mid.rotation = Quaternion.Slerp(mid.rotation, Quaternion.Euler(0, 0, midZ), weight);
        }
    }
}
