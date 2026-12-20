using System.Collections;
using UnityEngine;

namespace Luo2.Combat.Feel
{
    /// Victim squash & stretch on impact: instantly scale to e.g.
    /// (1.25, 0.75, 1.25), then spring back with a slight overshoot.
    ///
    /// Attach to the character's VISUAL root (the mesh/rig node), not the
    /// physics root, so colliders and movement are unaffected. If the rig
    /// is also scaled by procedural animation code, put this on a parent
    /// node of that rig instead of the node it drives.
    /// Re-triggering restarts from the squash pose; the captured base
    /// scale is never overwritten mid-animation.
    public class SquashStretch : MonoBehaviour
    {
        [Tooltip("Transform to scale. Empty = this transform.")]
        [SerializeField] Transform target;
        [Tooltip("Overshoot on the way back. 0 = plain ease-out, ~1.7 = classic cartoon bounce.")]
        [SerializeField, Range(0f, 3f)] float overshoot = 1.2f;

        Vector3 baseScale;
        bool baseCaptured;
        int version;

        Transform Target => target != null ? target : transform;

        void Awake()
        {
            CaptureBase();
        }

        void CaptureBase()
        {
            if (baseCaptured) return;
            baseScale = Target.localScale;
            baseCaptured = true;
        }

        /// Call after intentionally changing the resting scale
        /// (e.g. a bigger enemy variant) so springs return to the new size.
        public void RecaptureBaseScale()
        {
            baseCaptured = false;
            CaptureBase();
        }

        public void Play(HitFeelParams feel)
        {
            Play(feel.SquashScale, feel.SquashDuration);
        }

        /// squashScale is a factor relative to the base scale,
        /// e.g. (1.25, 0.75, 1.25) = wider and shorter.
        public void Play(Vector3 squashScale, float duration)
        {
            if (duration <= 0f || !gameObject.activeInHierarchy) return;
            CaptureBase();
            version++;
            StopAllCoroutines();
            StartCoroutine(SquashRoutine(squashScale, duration, version));
        }

        IEnumerator SquashRoutine(Vector3 squashScale, float duration, int myVersion)
        {
            Transform t = Target;
            float elapsed = 0f;
            while (elapsed < duration && myVersion == version)
            {
                float p = Mathf.Clamp01(elapsed / duration);
                float eased = EaseOutBack(p, overshoot);
                Vector3 factor = Vector3.Lerp(squashScale, Vector3.one, eased);
                t.localScale = Vector3.Scale(baseScale, factor);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (myVersion == version) t.localScale = baseScale;
        }

        // 0 -> 1 with overshoot past 1 near the end (stretch bounce).
        static float EaseOutBack(float t, float s)
        {
            float u = t - 1f;
            return 1f + (s + 1f) * u * u * u + s * u * u;
        }

        void OnDisable()
        {
            version++;
            if (baseCaptured) Target.localScale = baseScale;
        }
    }
}
