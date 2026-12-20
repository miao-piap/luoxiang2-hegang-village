using UnityEngine;

namespace Luo2.Rig2D
{
    /// Anti-float locomotion grounding for every cutout-rig
    /// character (heroes, villagers, boss). One component, three
    /// jobs, no per-character patches:
    ///
    /// 1. Stride/speed match: the shared Run clip is authored for
    ///    one ground speed (leg length x stride angle / clip
    ///    length). Playing it at fixed speed while heroes run
    ///    5.4 u/s and villagers ~2 u/s makes feet skate/glide.
    ///    In the Run state the Animator playback speed is scaled
    ///    by |vx| / authoredSpeed so the planted foot travels
    ///    backward at exactly body speed.
    /// 2. Foot planting: the clips bob the whole Visual (feet
    ///    included) up to 0.07 u, so both feet leave the floor.
    ///    In LateUpdate (after the Animator wrote the pose) the
    ///    Visual is shifted so the lowest shin/foot sprite sits
    ///    on the ground line while grounded in Idle/Run. Hips
    ///    rotation/bob character stays; feet stop floating.
    /// 3. Ground anchor: capsule bottom is aligned to the root
    ///    (feet line). Prefabs had offset 0.9 with height 1.75,
    ///    sinking feet 0.025 u under the floor.
    ///
    /// Contact01 (1 = foot planted, 0 = airborne) lets the foot
    /// shadow pulse in sync with the stride.
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(Animator))]
    public class GroundedLocomotion2D : MonoBehaviour
    {
        [Tooltip("Run clip length in seconds (Rig2D_Run = 0.56).")]
        public float runClipLength = 0.56f;
        [Tooltip("Thigh swing half-angle in the clip, degrees.")]
        public float strideHalfAngleDeg = 40f;
        [Tooltip("Small residual lift kept so planting does not " +
                 "look glued during the passing pose.")]
        public float plantResidual = 0.012f;
        [Tooltip("Max downward correction; beyond this the " +
                 "character is treated as airborne.")]
        public float maxPlantCorrection = 0.16f;

        public float Contact01 { get; private set; } = 1f;
        public float AuthoredRunSpeed { get; private set; } = 3.4f;
        public float CurrentSpeedMul { get; private set; } = 1f;
        public float LastPlantError { get; private set; }

        Rigidbody2D rb;
        Animator animator;
        Transform visual;
        SpriteRenderer shinNear, shinFar;
        static readonly RaycastHit2D[] GroundHits =
            new RaycastHit2D[8];

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            animator = GetComponent<Animator>();
            visual = transform.Find("Visual");
            if (visual == null) visual = transform;
            shinNear = FindShin("legNearShin_sprite");
            shinFar = FindShin("legFarShin_sprite");

            // Ground anchor: capsule bottom == root == feet line.
            var col = GetComponent<CapsuleCollider2D>();
            if (col != null)
                col.offset = new Vector2(col.offset.x,
                                         col.size.y * 0.5f);

            // Authored speed from this character's own leg length:
            // per full cycle the body covers two stance travels of
            // 2 * legLen * sin(halfAngle).
            float legLen = MeasureLegLength();
            float cycleDist = 4f * legLen
                * Mathf.Sin(strideHalfAngleDeg * Mathf.Deg2Rad);
            AuthoredRunSpeed = Mathf.Max(0.5f,
                cycleDist / Mathf.Max(0.1f, runClipLength));
        }

        SpriteRenderer FindShin(string spriteName)
        {
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
                if (sr.name == spriteName) return sr;
            return null;
        }

        float MeasureLegLength()
        {
            var hips = visual.Find("hips");
            float footY = LowestFootY();
            if (hips != null && !float.IsInfinity(footY))
                return Mathf.Clamp(hips.position.y - footY,
                                   0.35f, 1.4f);
            return 0.75f;
        }

        float LowestFootY()
        {
            float y = float.PositiveInfinity;
            if (shinNear != null && shinNear.enabled)
                y = Mathf.Min(y, shinNear.bounds.min.y);
            if (shinFar != null && shinFar.enabled)
                y = Mathf.Min(y, shinFar.bounds.min.y);
            return y;
        }

        bool InLocomotionState()
        {
            if (animator == null || !animator.isActiveAndEnabled)
                return false;
            var cur = animator.GetCurrentAnimatorStateInfo(0);
            if (cur.IsName("Run") || cur.IsName("Idle")) return true;
            if (animator.IsInTransition(0))
            {
                var next = animator.GetNextAnimatorStateInfo(0);
                return next.IsName("Run") || next.IsName("Idle");
            }
            return false;
        }

        bool InRunState()
        {
            if (animator == null) return false;
            if (animator.GetCurrentAnimatorStateInfo(0).IsName("Run"))
                return true;
            return animator.IsInTransition(0)
                && animator.GetNextAnimatorStateInfo(0).IsName("Run");
        }

        /// Ground top under the feet, or NaN when nothing solid
        /// is within reach (airborne over a pit / high jump).
        float GroundYBelow()
        {
            int n = Physics2D.RaycastNonAlloc(
                new Vector2(transform.position.x,
                            transform.position.y + 0.35f),
                Vector2.down, GroundHits, 0.75f);
            float best = float.NaN;
            for (int i = 0; i < n; i++)
            {
                var hit = GroundHits[i];
                if (hit.collider.isTrigger
                    || !(hit.collider is BoxCollider2D)
                    || hit.collider.transform.root == transform.root)
                    continue;
                if (float.IsNaN(best) || hit.point.y > best)
                    best = hit.point.y;
            }
            return best;
        }

        void LateUpdate()
        {
            if (rb == null || animator == null) return;
            bool loco = InLocomotionState();
            bool run = loco && InRunState();
            float vx = Mathf.Abs(rb.linearVelocity.x);

            // 1) stride speed == ground speed in Run; every other
            // state (attack/hurt/down/idle) plays at authored 1x.
            CurrentSpeedMul = run
                ? Mathf.Clamp(vx / AuthoredRunSpeed, 0.4f, 1.9f)
                : 1f;
            animator.speed = CurrentSpeedMul;

            // 2) foot planting while grounded on solid floor.
            float groundY = GroundYBelow();
            bool grounded = loco && !float.IsNaN(groundY)
                && rb.linearVelocity.y <= 0.6f
                && transform.position.y - groundY < 0.3f;
            if (!grounded)
            {
                Contact01 = Mathf.MoveTowards(Contact01, 0f,
                                              Time.deltaTime * 6f);
                LastPlantError = 0f;
                return;
            }
            float footY = LowestFootY();
            if (float.IsInfinity(footY)) return;
            float error = (groundY + plantResidual) - footY;
            LastPlantError = error;
            if (error < -0.08f || error > maxPlantCorrection)
            {
                // Foot far above floor = real flight phase / jump
                // start; do not yank the body down.
                Contact01 = Mathf.MoveTowards(Contact01, 0.25f,
                                              Time.deltaTime * 6f);
                return;
            }
            // Animator already wrote Visual.localPosition.y this
            // frame (bob curve); shifting here plants the foot
            // without fighting the clip next frame.
            var p = visual.localPosition;
            p.y += error;
            visual.localPosition = p;
            Contact01 = Mathf.MoveTowards(Contact01, 1f,
                                          Time.deltaTime * 10f);
        }

        void OnDisable()
        {
            if (animator != null) animator.speed = 1f;
            CurrentSpeedMul = 1f;
        }
    }
}
