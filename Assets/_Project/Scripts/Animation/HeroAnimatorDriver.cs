using UnityEngine;

namespace Luo2.Characters
{
    /// <summary>
    /// Thin, standalone wrapper around HeroAnimator.controller parameters
    /// (Speed float, Attack/Hurt triggers, Dead bool). Other systems can drive
    /// animation through this component without knowing parameter names.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    public class HeroAnimatorDriver : MonoBehaviour
    {
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int AttackHash = Animator.StringToHash("Attack");
        static readonly int HurtHash = Animator.StringToHash("Hurt");
        static readonly int DeadHash = Animator.StringToHash("Dead");

        [Tooltip("If set, Speed is fed automatically from this CharacterController's velocity.")]
        public CharacterController motor;
        [Tooltip("Velocity (m/s) that maps to Speed = 1 (full Run).")]
        public float fullRunSpeed = 5f;
        [Tooltip("Smooth damp time for the Speed parameter.")]
        public float speedDampTime = 0.1f;

        Animator _animator;
        public Animator Animator => _animator != null ? _animator : (_animator = GetComponent<Animator>());
        public bool IsDead { get; private set; }

        void Awake()
        {
            _animator = GetComponent<Animator>();
            if (motor == null) motor = GetComponent<CharacterController>();
        }

        void Update()
        {
            if (motor == null || IsDead) return;
            Vector3 v = motor.velocity; v.y = 0f;
            SetSpeed01(fullRunSpeed > 0.01f ? v.magnitude / fullRunSpeed : 0f);
        }

        /// <summary>0 = Idle, 1 = full Run. Controller blends Idle&lt;-&gt;Run at 0.1.</summary>
        public void SetSpeed01(float value)
        {
            if (Animator == null) return;
            Animator.SetFloat(SpeedHash, Mathf.Clamp01(value), speedDampTime, Time.deltaTime);
        }

        public void PlayAttack() { if (!IsDead && Animator != null) Animator.SetTrigger(AttackHash); }
        public void PlayHurt()   { if (!IsDead && Animator != null) Animator.SetTrigger(HurtHash); }

        public void SetDead(bool dead)
        {
            IsDead = dead;
            if (Animator == null) return;
            if (dead) { Animator.ResetTrigger(AttackHash); Animator.ResetTrigger(HurtHash); }
            Animator.SetBool(DeadHash, dead);
        }

        public void ResetState()
        {
            SetDead(false);
            if (Animator != null) Animator.SetFloat(SpeedHash, 0f);
        }
    }
}
