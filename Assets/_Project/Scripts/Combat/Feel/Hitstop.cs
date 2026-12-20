using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Combat.Feel
{
    /// Hitstop: freezes ONLY the attacker's and victim's Animator
    /// (speed = 0) for a few hundredths of a second while the victim
    /// jitters in place. Time.timeScale is never touched, so particles,
    /// camera shake and other enemies keep running.
    ///
    /// Usage: Hitstop.Play(attackerGo, victimGo, profile.ParamsFor(tier, dir));
    /// A shared instance is created on first use if none is in the scene.
    /// Re-triggering on an already-frozen target extends the freeze and
    /// keeps the originally captured Animator speed / position offset, so
    /// overlapping hits cannot stack or leave anything stuck at speed 0.
    public class Hitstop : MonoBehaviour
    {
        const float JitterInterval = 1f / 60f; // high-frequency victim shake

        sealed class FreezeState
        {
            public float OriginalSpeed;
            public double EndTime;
            public int Version;
        }

        sealed class JitterState
        {
            public double EndTime;
            public int Version;
            public Vector3 LastOffset;
        }

        readonly Dictionary<Animator, FreezeState> frozen = new Dictionary<Animator, FreezeState>();
        readonly Dictionary<Transform, JitterState> jittering = new Dictionary<Transform, JitterState>();
        // Root transforms currently in hitstop, so non-Animator rigs
        // (e.g. ProceduralAnimator, driven by Animate(dt) from gameplay code)
        // can ask IsFrozen(root) and pass dt = 0 while frozen.
        readonly Dictionary<Transform, double> frozenRoots = new Dictionary<Transform, double>();

        static Hitstop instance;
        public static int PlayCount { get; private set; }
        public static int LastPlayFrame { get; private set; } = -1;
        public static float LastDuration { get; private set; }

        public static Hitstop Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<Hitstop>();
                    if (instance == null && Application.isPlaying)
                    {
                        var go = new GameObject("Hitstop");
                        instance = go.AddComponent<Hitstop>();
                        DontDestroyOnLoad(go);
                    }
                }
                return instance;
            }
        }

        void Awake()
        {
            if (instance == null) instance = this;
        }

        // ---------- Public entry points ----------

        /// Freeze attacker + victim Animators found under the given objects,
        /// jitter the victim root. Either object may be null.
        public static void Play(GameObject attacker, GameObject victim, HitFeelParams feel)
        {
            if (Instance == null) return;
            Animator attackerAnim = attacker != null
                ? attacker.GetComponentInChildren<Animator>(true) : null;
            Animator victimAnim = victim != null
                ? victim.GetComponentInChildren<Animator>(true) : null;
            instance.PlayInternal(attackerAnim, victimAnim, feel,
                attacker != null ? attacker.transform : null,
                victim != null ? victim.transform : null);
        }

        /// Freeze the two Animators directly; jitter victimRoot
        /// (defaults to the victim Animator's transform).
        public static void Play(Animator attacker, Animator victim, HitFeelParams feel,
            Transform victimRoot = null)
        {
            if (Instance == null) return;
            instance.PlayInternal(attacker, victim, feel,
                attacker != null ? attacker.transform : null,
                victimRoot != null ? victimRoot
                    : victim != null ? victim.transform : null);
        }

        /// Raw-duration overload for one-off tuning without a profile.
        public static void Play(Animator attacker, Animator victim, float duration,
            float jitterAmplitude = 0.065f, Transform victimRoot = null)
        {
            var feel = new HitFeelParams(duration, jitterAmplitude,
                ShakeDirection.None, 0f, 0f, 0f, Vector3.one, 0f);
            Play(attacker, victim, feel, victimRoot);
        }

        /// True while this Animator is held at speed 0 by hitstop.
        public bool IsFrozen(Animator animator)
        {
            return animator != null && frozen.ContainsKey(animator);
        }

        /// True while this transform (or an ancestor) is in hitstop.
        /// For ProceduralAnimator rigs: if (Hitstop.Instance.IsFrozen(rig.transform))
        /// pass dt = 0 to Animate() instead of the frame dt.
        public bool IsFrozen(Transform root)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            for (Transform t = root; t != null; t = t.parent)
            {
                double end;
                if (frozenRoots.TryGetValue(t, out end) && now < end) return true;
            }
            return false;
        }

        // ---------- Implementation ----------

        void PlayInternal(Animator attacker, Animator victim, HitFeelParams feel,
            Transform attackerRoot, Transform victimRoot)
        {
            if (feel.HitstopDuration <= 0f) return;
            PlayCount++;
            LastPlayFrame = Time.frameCount;
            LastDuration = feel.HitstopDuration;
            Freeze(attacker, feel.HitstopDuration);
            if (victim != attacker) Freeze(victim, feel.HitstopDuration);
            MarkRoot(attackerRoot, feel.HitstopDuration);
            MarkRoot(victimRoot, feel.HitstopDuration);
            if (victimRoot != null && feel.JitterAmplitude > 0f)
                Jitter(victimRoot, feel.HitstopDuration, feel.JitterAmplitude);
        }

        void MarkRoot(Transform root, float duration)
        {
            if (root == null) return;
            double end = Time.realtimeSinceStartupAsDouble + duration;
            double existing;
            if (!frozenRoots.TryGetValue(root, out existing) || end > existing)
                frozenRoots[root] = end;
        }

        void Freeze(Animator animator, float duration)
        {
            if (animator == null) return;
            FreezeState state;
            if (!frozen.TryGetValue(animator, out state))
            {
                state = new FreezeState { OriginalSpeed = animator.speed };
                frozen[animator] = state;
            }
            double end = Time.realtimeSinceStartupAsDouble + duration;
            if (end > state.EndTime) state.EndTime = end;
            state.Version++;
            animator.speed = 0f;
            StartCoroutine(FreezeRoutine(animator, state.Version));
        }

        IEnumerator FreezeRoutine(Animator animator, int version)
        {
            FreezeState state;
            while (frozen.TryGetValue(animator, out state) && state.Version == version)
            {
                double remaining = state.EndTime - Time.realtimeSinceStartupAsDouble;
                if (remaining <= 0.0) break;
                yield return new WaitForSecondsRealtime((float)remaining);
            }
            // Only the latest trigger restores; older coroutines just exit.
            if (frozen.TryGetValue(animator, out state) && state.Version == version)
            {
                frozen.Remove(animator);
                if (animator != null) animator.speed = state.OriginalSpeed;
            }
        }

        void Jitter(Transform target, float duration, float amplitude)
        {
            JitterState state;
            if (!jittering.TryGetValue(target, out state))
            {
                state = new JitterState();
                jittering[target] = state;
            }
            double end = Time.realtimeSinceStartupAsDouble + duration;
            if (end > state.EndTime) state.EndTime = end;
            state.Version++;
            StartCoroutine(JitterRoutine(target, state.Version, amplitude));
        }

        IEnumerator JitterRoutine(Transform target, int version, float amplitude)
        {
            JitterState state;
            while (target != null
                   && jittering.TryGetValue(target, out state)
                   && state.Version == version
                   && Time.realtimeSinceStartupAsDouble < state.EndTime)
            {
                // Offset is applied as a delta over LastOffset, so gameplay
                // movement (knockback etc.) during the freeze is preserved
                // and removing the offset restores the true position.
                Vector2 c = Random.insideUnitCircle;
                Vector3 offset = new Vector3(c.x, c.y, 0f) * amplitude;
                target.localPosition += offset - state.LastOffset;
                state.LastOffset = offset;
                yield return new WaitForSecondsRealtime(JitterInterval);
            }
            if (jittering.TryGetValue(target, out state) && state.Version == version)
            {
                jittering.Remove(target);
                if (target != null) target.localPosition -= state.LastOffset;
            }
        }

        void OnDisable()
        {
            // Coroutines stop when disabled; never leave speed 0 or an
            // offset behind.
            foreach (KeyValuePair<Animator, FreezeState> pair in frozen)
                if (pair.Key != null) pair.Key.speed = pair.Value.OriginalSpeed;
            frozen.Clear();
            foreach (KeyValuePair<Transform, JitterState> pair in jittering)
                if (pair.Key != null) pair.Key.localPosition -= pair.Value.LastOffset;
            jittering.Clear();
            frozenRoots.Clear();
            if (instance == this) instance = null;
        }
    }
}
