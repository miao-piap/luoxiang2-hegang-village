using System;
using UnityEngine;

namespace Luo2.Combat.Feel
{
    /// How hard a hit landed. Drives hitstop length (and light-hit shake cap).
    public enum HitTier
    {
        Light = 0,      // normal combo hits
        Heavy = 1,      // heavy / finisher hits
        GuardBreak = 2, // shield break / execution
    }

    /// Direction the camera shake punches in.
    public enum ShakeDirection
    {
        None = 0,
        Horizontal = 1, // sideways swing: shake on X
        SlamDown = 2,   // overhead slam: shake on Y (down first)
    }

    /// One resolved set of feel numbers for a single hit. Plain data, no
    /// behaviour: Hitstop / DirectionalShake / SquashStretch / HitFlash
    /// each consume the fields they need.
    public readonly struct HitFeelParams
    {
        public readonly float HitstopDuration; // seconds, attacker+victim only
        public readonly float JitterAmplitude; // metres, victim high-freq shake
        public readonly ShakeDirection ShakeDirection;
        public readonly float ShakeAmplitude;  // metres of camera offset
        public readonly float ShakeDuration;   // seconds
        public readonly float FlashDuration;   // seconds of white flash
        public readonly Vector3 SquashScale;   // victim scale factor at impact
        public readonly float SquashDuration;  // seconds to spring back

        public HitFeelParams(float hitstopDuration, float jitterAmplitude,
            ShakeDirection shakeDirection, float shakeAmplitude, float shakeDuration,
            float flashDuration, Vector3 squashScale, float squashDuration)
        {
            HitstopDuration = hitstopDuration;
            JitterAmplitude = jitterAmplitude;
            ShakeDirection = shakeDirection;
            ShakeAmplitude = shakeAmplitude;
            ShakeDuration = shakeDuration;
            FlashDuration = flashDuration;
            SquashScale = squashScale;
            SquashDuration = squashDuration;
        }
    }

    /// Tunable hit-feel numbers.
    /// Create one asset via Assets > Create > Luo2 > Combat > Hit Feel Profile
    /// and assign it where hits are resolved; every field is Inspector-editable.
    /// If no asset is assigned yet, callers can use HitFeelProfile.DefaultParams
    /// / DefaultPitch, which carry the same starting values.
    [CreateAssetMenu(menuName = "Luo2/Combat/Hit Feel Profile", fileName = "HitFeelProfile")]
    public class HitFeelProfile : ScriptableObject
    {
        [Header("Hitstop (seconds, only attacker + victim freeze)")]
        [SerializeField, Range(0f, 0.3f)] float lightHitstop = 0.04f;      // 0.03-0.05
        [SerializeField, Range(0f, 0.3f)] float heavyHitstop = 0.10f;      // 0.08-0.12
        [SerializeField, Range(0f, 0.3f)] float guardBreakHitstop = 0.16f; // 0.15-0.18
        [Tooltip("Victim high-frequency jitter during hitstop, metres.")]
        [SerializeField, Range(0f, 0.15f)] float jitterAmplitude = 0.065f; // 0.05-0.08

        [Header("Camera shake (metres / seconds)")]
        [Tooltip("Overhead slam: Y amplitude.")]
        [SerializeField, Range(0f, 0.5f)] float slamShakeAmplitude = 0.20f;   // 0.15-0.25
        [SerializeField, Range(0f, 0.5f)] float slamShakeDuration = 0.15f;
        [Tooltip("Sideways swing: X amplitude.")]
        [SerializeField, Range(0f, 0.5f)] float horizontalShakeAmplitude = 0.14f; // 0.10-0.18
        [SerializeField, Range(0f, 0.5f)] float horizontalShakeDuration = 0.12f;
        [Tooltip("Light hits never shake more than this, whatever the direction.")]
        [SerializeField, Range(0f, 0.1f)] float lightShakeAmplitude = 0.03f;  // <= 0.03
        [SerializeField, Range(0f, 0.5f)] float lightShakeDuration = 0.08f;

        [Header("Victim reaction")]
        [SerializeField, Range(0f, 0.3f)] float flashDuration = 0.07f;        // 0.06-0.08
        [Tooltip("Scale factor at impact, springs back over Squash Duration.")]
        [SerializeField] Vector3 squashScale = new Vector3(1.25f, 0.75f, 1.25f);
        [SerializeField, Range(0f, 0.5f)] float squashDuration = 0.10f;

        [Header("Hit sound")]
        [SerializeField, Range(0.5f, 1.5f)] float pitchMin = 0.90f;
        [SerializeField, Range(0.5f, 1.5f)] float pitchMax = 1.15f;

        public float FlashDuration => flashDuration;
        public Vector3 SquashScale => squashScale;
        public float SquashDuration => squashDuration;

        public float HitstopFor(HitTier tier)
        {
            switch (tier)
            {
                case HitTier.Heavy: return heavyHitstop;
                case HitTier.GuardBreak: return guardBreakHitstop;
                default: return lightHitstop;
            }
        }

        /// Resolve every number for one hit. Light hits are capped at the
        /// light shake values even for slams, so combo hits stay readable.
        public HitFeelParams ParamsFor(HitTier tier, ShakeDirection direction)
        {
            float shakeAmplitude, shakeDuration;
            if (direction == ShakeDirection.None)
            {
                shakeAmplitude = 0f;
                shakeDuration = 0f;
            }
            else if (tier == HitTier.Light)
            {
                shakeAmplitude = lightShakeAmplitude;
                shakeDuration = lightShakeDuration;
            }
            else if (direction == ShakeDirection.SlamDown)
            {
                shakeAmplitude = slamShakeAmplitude;
                shakeDuration = slamShakeDuration;
            }
            else
            {
                shakeAmplitude = horizontalShakeAmplitude;
                shakeDuration = horizontalShakeDuration;
            }

            return new HitFeelParams(
                HitstopFor(tier), jitterAmplitude,
                direction, shakeAmplitude, shakeDuration,
                flashDuration, squashScale, squashDuration);
        }

        /// Random pitch in [pitchMin, pitchMax] so repeated hits do not
        /// sound like a machine gun. Assign to a dedicated hit AudioSource
        /// before PlayOneShot (pitch is per-source, not per-clip).
        public float RandomPitch()
        {
            float lo = Mathf.Min(pitchMin, pitchMax);
            float hi = Mathf.Max(pitchMin, pitchMax);
            return UnityEngine.Random.Range(lo, hi);
        }

        // ---- Fallbacks matching the serialized defaults above, for callers
        // that have no profile asset assigned yet. Keep in sync by hand. ----

        public static HitFeelParams DefaultParams(HitTier tier, ShakeDirection direction)
        {
            float hitstop = tier == HitTier.GuardBreak ? 0.16f
                : tier == HitTier.Heavy ? 0.10f : 0.04f;
            float shakeAmplitude = 0f, shakeDuration = 0f;
            if (direction != ShakeDirection.None)
            {
                if (tier == HitTier.Light) { shakeAmplitude = 0.03f; shakeDuration = 0.08f; }
                else if (direction == ShakeDirection.SlamDown) { shakeAmplitude = 0.20f; shakeDuration = 0.15f; }
                else { shakeAmplitude = 0.14f; shakeDuration = 0.12f; }
            }
            return new HitFeelParams(hitstop, 0.065f, direction,
                shakeAmplitude, shakeDuration, 0.07f,
                new Vector3(1.25f, 0.75f, 1.25f), 0.10f);
        }

        public static float DefaultPitch() => UnityEngine.Random.Range(0.90f, 1.15f);
    }
}
