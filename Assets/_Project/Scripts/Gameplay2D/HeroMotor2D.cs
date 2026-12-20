using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Luo2.Gameplay2D
{
    /// Conventional 2D side-scroller motor (one responsibility: movement).
    /// Accel/decel (no ice-skating), coyote time, jump buffering, variable
    /// jump height, heavier fall gravity. Day-1 action skeleton:
    /// double jump, dash-dodge (2 charges, i-frames), air hang (Xia),
    /// ground slam dive (Luo). Drives Animator params only; skeletal
    /// clips (Rig2D) own the limbs - no sprite sliding.
    /// Animator contract: IsRunning(bool), IsGrounded(bool),
    /// Speed(float 0..1), VelocityY(float), Attack(trigger), Hurt(trigger).
    [RequireComponent(typeof(Rigidbody2D))]
    public class HeroMotor2D : MonoBehaviour
    {
        [Header("Move")]
        public float moveSpeed = 5.4f;
        public float groundAccelTime = 0.07f;   // reach top speed fast
        public float groundDecelTime = 0.05f;   // stop fast, no sliding
        public float airAccelTime = 0.14f;
        [Header("Jump")]
        public float jumpVelocity = 11.5f;
        public float doubleJumpMul = 0.85f;     // 2nd jump ~1.6 vs 2.2 body heights
        public float coyoteTime = 0.10f;
        public float jumpBufferTime = 0.12f;
        public float fallGravityScale = 1.9f;
        public float lowJumpGravityScale = 2.4f;
        public float baseGravityScale = 2.6f;
        [Header("Dash dodge")]
        public float dashDistance = 2.8f;
        public float dashTime = 0.22f;
        public float dashIFrameTime = 0.16f;    // i-frames cover the front of the dash
        public float dashRechargeTime = 0.65f;  // per charge
        public int dashMaxCharges = 2;
        [Header("Air combat")]
        public float slamFallSpeed = 18f;       // Luo air down+attack dive
        public float airHangGravityMul = 0.35f; // Xia air light-attack hang
        [Header("Wiring")]
        public Animator animator;
        public Transform visual;                // flipped for facing
        public LayerMask groundMask = ~0;
        public bool readKeyboard;               // off when an input reader feeds us
        public bool touchMoveActive;            // touch stick held: keyboard must not zero move
        public bool isActive = true;

        public int Facing { get; private set; } = 1;
        public bool IsGrounded { get; private set; }
        public bool IsDashing => dashTimer > 0f;
        public bool IsSlamming => slamming;
        public bool IsAirHanging => hangTimer > 0f;
        public bool DownHeld => kbDownHeld || scriptedDownHeld;
        public int DashCharges => dashCharges;
        public int DoubleJumpCount { get; private set; }
        public int DashCount { get; private set; }
        public float Speed01 => Mathf.Clamp01(Mathf.Abs(rb.linearVelocity.x) / moveSpeed);
        public event Action Jumped;
        public event Action DoubleJumped;
        public event Action Landed;
        public event Action SlamLanded;
        public event Action Dashed;

        static readonly Collider2D[] GroundBuffer = new Collider2D[16];
        Rigidbody2D rb;
        HeroHealth2D health;
        float moveInput, coyote, jumpBuffer;
        bool kbJumpHeld, scriptedJumpHeld, kbDownHeld, scriptedDownHeld, wasGrounded;
        bool jumpHeld => kbJumpHeld || scriptedJumpHeld;
        int airJumpsLeft = 1;
        int dashCharges, dashDir = 1;
        float dashTimer, dashRecharge;
        bool slamming;
        float hangTimer;
        static readonly int P_Run = Animator.StringToHash("IsRunning");
        static readonly int P_Ground = Animator.StringToHash("IsGrounded");
        static readonly int P_Speed = Animator.StringToHash("Speed");
        static readonly int P_Vy = Animator.StringToHash("VelocityY");

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            health = GetComponent<HeroHealth2D>();
            rb.gravityScale = baseGravityScale;
            rb.freezeRotation = true;
            dashCharges = dashMaxCharges;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual == null) { var v = transform.Find("Visual"); visual = v != null ? v : transform; }
        }

        public void SetMoveInput(float x) => moveInput = Mathf.Clamp(x, -1f, 1f);
        public void QueueJump() => jumpBuffer = jumpBufferTime;
        public void SetJumpHeld(bool held) => scriptedJumpHeld = held;
        public void SetDownHeld(bool held) => scriptedDownHeld = held;

        public void SetFacing(int dir)
        {
            Facing = dir >= 0 ? 1 : -1;
            if (visual != null)
            {
                var s = visual.localScale;
                s.x = Mathf.Abs(s.x) * Facing;
                visual.localScale = s;
            }
        }

        /// Dash-dodge: fixed distance/time, i-frames up front, 2 charges
        /// that refill one by one. Cancels slam/hang; usable in the air.
        public bool TryDash()
        {
            if (!isActive || dashCharges <= 0 || IsDashing) return false;
            dashCharges--;
            DashCount++;
            dashDir = Mathf.Abs(moveInput) > 0.01f
                ? (moveInput > 0 ? 1 : -1) : Facing;
            SetFacing(dashDir);
            dashTimer = dashTime;
            slamming = false;
            hangTimer = 0f;
            if (health == null) health = GetComponent<HeroHealth2D>();
            health?.GrantDashIFrames(dashIFrameTime);
            rb.linearVelocity = new Vector2(
                dashDir * dashDistance / dashTime, 0f);
            Dashed?.Invoke();
            return true;
        }

        public void CancelDash() => dashTimer = 0f;

        // --- enemy slow / pin (scan beam, whistle zone, splash) ---
        float slowMul = 1f, slowUntil = -99f;
        public bool IsSlowed => Time.time < slowUntil;
        public float SlowMul => IsSlowed ? slowMul : 1f;
        public int SlowApplications { get; private set; }

        /// Slow the hero's run speed to mul (0.05..1) for seconds.
        /// The strongest slow wins; reapplying refreshes the timer.
        /// mul <= 0.2 is a pin: jumping is locked too, but the dash
        /// still escapes (counterplay, never a hard stun-lock).
        public void ApplySlow(float mul, float seconds)
        {
            if (seconds <= 0f) return;
            mul = Mathf.Clamp(mul, 0.05f, 1f);
            if (!IsSlowed || mul < slowMul) slowMul = mul;
            slowUntil = Mathf.Max(slowUntil, Time.time + seconds);
            SlowApplications++;
        }

        /// External shove (fan gust, shockwave): sets horizontal
        /// velocity outright, only ever adds upward velocity.
        public void ApplyPush(Vector2 velocity)
        {
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            rb.linearVelocity = new Vector2(velocity.x,
                Mathf.Max(rb.linearVelocity.y, velocity.y));
        }

        /// Luo: dive straight down; landing shockwave is combat's job
        /// (it listens to SlamLanded).
        public void StartSlam()
        {
            slamming = true;
            hangTimer = 0f;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x * 0.2f,
                                            -slamFallSpeed);
        }

        /// Xia: brief low-gravity hang while air light attacks chain.
        public void StartAirHang(float duration)
        {
            if (IsGrounded) return;
            hangTimer = Mathf.Max(hangTimer, duration);
            if (rb.linearVelocity.y < -1f)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, -1f);
        }

        void Update()
        {
            if (readKeyboard && isActive) ReadKeyboard();
            float dt = Time.deltaTime;
            if (IsGrounded) { coyote = coyoteTime; airJumpsLeft = 1; }
            // check before decrementing: a slow frame must not eat the buffer
            // (a pin-strength slow locks jumping; dash still escapes)
            if (jumpBuffer > 0f && !IsDashing && SlowMul > 0.2f)
            {
                if (coyote > 0f)
                {
                    jumpBuffer = 0f; coyote = 0f;
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpVelocity);
                    Jumped?.Invoke();
                }
                else if (!IsGrounded && airJumpsLeft > 0)
                {
                    jumpBuffer = 0f; airJumpsLeft--;
                    DoubleJumpCount++;
                    slamming = false;
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x,
                                                    jumpVelocity * doubleJumpMul);
                    DoubleJumped?.Invoke();
                }
            }
            coyote -= dt;
            jumpBuffer -= dt;
            if (dashTimer > 0f) dashTimer -= dt;
            if (hangTimer > 0f) hangTimer -= dt;
            if (dashCharges < dashMaxCharges)
            {
                dashRecharge += dt;
                if (dashRecharge >= dashRechargeTime)
                {
                    dashRecharge = 0f;
                    dashCharges++;
                }
            }
            else dashRecharge = 0f;
            if (animator != null)
            {
                animator.SetBool(P_Run, Mathf.Abs(rb.linearVelocity.x) > 0.4f && IsGrounded);
                animator.SetBool(P_Ground, IsGrounded);
                animator.SetFloat(P_Speed, Speed01);
                animator.SetFloat(P_Vy, rb.linearVelocity.y);
            }
        }

        void FixedUpdate()
        {
            // grounded = solid under the feet (robust vs buddy/enemy contacts)
            IsGrounded = false;
            if (rb.linearVelocity.y <= 0.5f)
            {
                int n = Physics2D.OverlapCircleNonAlloc(
                    (Vector2)transform.position + new Vector2(0f, 0.02f), 0.3f,
                    GroundBuffer, groundMask);
                for (int i = 0; i < n; i++)
                    // ground/platforms are boxes; characters are capsules.
                    // Standing on a buddy/enemy head is not grounded
                    // (it used to eat Luo's air slam).
                    if (!GroundBuffer[i].isTrigger
                        && GroundBuffer[i] is BoxCollider2D
                        && GroundBuffer[i].transform.root != transform.root)
                    { IsGrounded = true; break; }
            }
            if (IsGrounded && !wasGrounded)
            {
                Landed?.Invoke();
                if (slamming) { slamming = false; SlamLanded?.Invoke(); }
            }
            wasGrounded = IsGrounded;

            if (IsDashing)
            {
                // locked dash velocity, no gravity sag mid-dodge
                rb.gravityScale = 0f;
                rb.linearVelocity = new Vector2(
                    dashDir * dashDistance / dashTime, 0f);
                return;
            }

            float target = isActive ? moveInput * moveSpeed * SlowMul : 0f;
            if (slamming) target = rb.linearVelocity.x;   // dive stays vertical
            float time = IsGrounded
                ? (Mathf.Abs(target) > 0.01f ? groundAccelTime : groundDecelTime)
                : airAccelTime;
            float vx = Mathf.MoveTowards(rb.linearVelocity.x, target,
                moveSpeed / Mathf.Max(time, 0.01f) * Time.fixedDeltaTime);
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
            if (Mathf.Abs(moveInput) > 0.01f && isActive)
                SetFacing(moveInput > 0 ? 1 : -1);
            // variable jump + snappy fall; air hang floats, slam plunges
            if (hangTimer > 0f && !IsGrounded)
                rb.gravityScale = baseGravityScale * airHangGravityMul;
            else if (rb.linearVelocity.y < -0.1f) rb.gravityScale = baseGravityScale * fallGravityScale;
            else if (rb.linearVelocity.y > 0.1f && !jumpHeld) rb.gravityScale = baseGravityScale * lowJumpGravityScale;
            else rb.gravityScale = baseGravityScale;
        }

        void ReadKeyboard()
        {
            var kb = Keyboard.current; if (kb == null) return;
            float x = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (!touchMoveActive) SetMoveInput(x);
            kbJumpHeld = kb.spaceKey.isPressed || kb.wKey.isPressed;
            kbDownHeld = kb.sKey.isPressed || kb.downArrowKey.isPressed;
            if (kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) QueueJump();
            if (kb.leftShiftKey.wasPressedThisFrame || kb.kKey.wasPressedThisFrame
                || kb.lKey.wasPressedThisFrame) TryDash();
        }
    }
}
