using UnityEngine;

namespace Luo2.Combat.Feel
{
    /// Directional camera shake: a slam punches the camera down (Y),
    /// a sideways swing punches it sideways (X), decaying fast.
    ///
    /// Attach to the camera, or better to an empty "ShakeOffset" child of
    /// the camera rig so follow code and shake never fight over the same
    /// transform. The offset is applied as a delta in LateUpdate on top of
    /// whatever position follow code set, and removed again next frame,
    /// so it also works directly on a follow-driven camera as long as this
    /// LateUpdate runs after the follow script's (set Script Execution
    /// Order if the shake looks one frame late / gets overwritten).
    ///
    /// Uses unscaled time: shake keeps playing during hitstop / slow-mo.
    /// Re-triggering restarts with the new values instead of stacking.
    public class DirectionalShake : MonoBehaviour
    {
        [Tooltip("Oscillations over the shake duration. 2-3 reads as a punch, more reads as vibration.")]
        [SerializeField, Range(0.5f, 6f)] float cycles = 2.5f;
        [Tooltip("How fast the amplitude dies: offset *= (1 - t)^decayPower.")]
        [SerializeField, Range(0.5f, 4f)] float decayPower = 2f;

        Vector3 axis;        // unit direction of the current punch
        float amplitude;     // metres at t = 0
        float duration;      // seconds
        float elapsed;       // unscaled seconds since trigger
        Vector3 lastOffset;  // offset currently added to localPosition
        bool shaking;

        public bool IsShaking => shaking;

        /// Get the shake component on a camera, adding one if missing.
        /// Lets hit code call DirectionalShake.On(Camera.main).Shake(...)
        /// without any scene setup.
        public static DirectionalShake On(Camera cam)
        {
            if (cam == null) return null;
            DirectionalShake shake = cam.GetComponent<DirectionalShake>();
            if (shake == null) shake = cam.gameObject.AddComponent<DirectionalShake>();
            return shake;
        }

        /// Shake from resolved profile params. sign flips the punch
        /// direction (pass the attacker's facing for horizontal swings).
        public void Shake(HitFeelParams feel, float sign = 1f)
        {
            Shake(feel.ShakeDirection, feel.ShakeAmplitude, feel.ShakeDuration, sign);
        }

        public void Shake(ShakeDirection direction, float shakeAmplitude,
            float shakeDuration, float sign = 1f)
        {
            if (direction == ShakeDirection.None
                || shakeAmplitude <= 0f || shakeDuration <= 0f)
                return;
            axis = direction == ShakeDirection.SlamDown
                ? Vector3.down
                : Vector3.right * (sign < 0f ? -1f : 1f);
            amplitude = shakeAmplitude;
            duration = shakeDuration;
            elapsed = 0f;
            shaking = true;
            // Apply the first punch immediately so the impact frame moves,
            // instead of waiting for the next LateUpdate.
            ApplyOffset(OffsetAt(0f));
        }

        public void StopShake()
        {
            shaking = false;
            ApplyOffset(Vector3.zero);
        }

        void LateUpdate()
        {
            if (!shaking) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= duration)
            {
                StopShake();
                return;
            }
            ApplyOffset(OffsetAt(elapsed / duration));
        }

        // Damped oscillation: full punch at t=0, fast decay to zero.
        Vector3 OffsetAt(float t)
        {
            float decay = Mathf.Pow(1f - t, decayPower);
            float wave = Mathf.Cos(t * cycles * Mathf.PI * 2f);
            return axis * (amplitude * decay * wave);
        }

        void ApplyOffset(Vector3 offset)
        {
            transform.localPosition += offset - lastOffset;
            lastOffset = offset;
        }

        void OnDisable()
        {
            // Never leave a residual offset on the camera.
            shaking = false;
            if (lastOffset != Vector3.zero)
            {
                transform.localPosition -= lastOffset;
                lastOffset = Vector3.zero;
            }
        }
    }
}
