using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Luo2.Rig2D;
using Luo2.Combat.Feel;

namespace Luo2.Gameplay2D
{
    /// Melee combat, separate from movement: buffered 3-hit combo,
    /// strike lands mid-swing, NonAlloc hit query (no per-hit GC),
    /// one OnHit event -> feel systems react (hitstop/shake/flash).
    /// Weapon stats come from WeaponSocket2D.Current (separate object
    /// on the hand bone, unlocked weapons only).
    /// Day-1 action skeleton: swap-cancel + entry attack (Luo ground
    /// shockwave / Xia sliding thrust), air combat (Luo down+attack
    /// slam, Xia air light-attack hang), perfect-dodge next-hit bonus.
    public partial class MeleeCombat2D : MonoBehaviour
    {
        public Animator animator;
        public WeaponSocket2D weaponSocket;
        public HeroMotor2D motor;
        public LayerMask enemyMask = ~0;
        public bool readKeyboard;
        public bool isActive = true;
        public string heroId = "Luo";
        public bool heavyHero = true;   // Luo = heavy panel, Xia = light
        [Header("Soft-lock panel (Day 2)")]
        public float baseDamage = 25f;      // Luo 25 / Xia 10
        public float basePoiseDamage = 25f; // Luo 25 / Xia 6
        public float bareDamage = 10f;      // unarmed, before first pickup
        public float barePoiseDamage = 10f;
        [Header("Combo")]
        public float[] comboDamageMul = { 1f, 1.1f, 1.6f };  // finisher hits harder
        public float[] comboCooldown = { 0.34f, 0.34f, 0.52f };
        public float strikeDelay = 0.15f;                     // mid-swing contact
        public float attackBufferTime = 0.14f;
        public float comboResetTime = 0.9f;
        [Header("Entry / air")]
        public float entryDamageMulLuo = 1.2f;   // shockwave, high posture damage
        public float entryRadiusLuo = 1.8f;
        public float entryDamageMulXia = 0.8f;   // sliding thrust, closes distance
        public float entrySlideDistance = 2.2f;
        public float slamRadius = 2.2f;
        public float slamDamageMul = 1.4f;
        public float airHangTime = 0.38f;

        /// Weapon id of the swing in flight (audio picks per weapon).
        public string LastSwingWeaponId { get; private set; } = "";
        public string CurrentWeaponId =>
            weaponSocket != null && weaponSocket.Current != null
            && weaponSocket.Current.unlocked
                ? weaponSocket.Current.id : "";
        public int ShotsFired { get; private set; }
        [Header("Nail gun magazine (manifest: 6, auto-refill)")]
        public Sprite nailProjectileSprite;
        public Sprite nailStuckSprite;
        public int nailMagazine = 6;
        public float nailPinDuration = 1.1f;
        public int NailAmmo { get; private set; } = 6;
        public int NailsPinned { get; private set; }
        /// Last trigger pull found an empty magazine (dry click).
        public bool LastSwingDry { get; private set; }
        float lastCombatActionAt = -99f;
        float nailReloadTimer;
        bool nailReloadAnnounced;
        public int ComboStep { get; private set; }
        public int ComboCount { get; private set; }
        public int EntryAttackCount { get; private set; }
        public int ChainAttackCount { get; private set; }
        public string LastMoveName { get; private set; } = "";
        public string LastChainMoveName { get; private set; } = "";
        public string LastAssistMoveName { get; private set; } = "";
        public WeaponMove CurrentMove =>
            WeaponMoves2D.For(heavyHero, CurrentWeaponId);
        float swingArcT = -1f, swingArcTotal, swingArcDur;
        /// Q03 tactical entry proof counters (autotest + tuning):
        /// Luo entry shatters hyper-armour, Xia entry clears
        /// enemy projectiles (meal boxes) out of the air.
        public int EntryHyperArmourBreaks { get; private set; }
        public int EntryProjectilesCleared { get; private set; }
        public int SlamCount { get; private set; }
        public bool IsAttacking => cooldown > 0f || strikeTimer >= 0f || buffer > 0f;
        /// Perfect dodge sets 1.35; consumed by the next landed hit.
        public float nextHitMul = 1f;
        public event Action<GameObject, float, int> OnHit;    // victim, damage, comboStep
        public event Action<int> OnComboChanged;
        /// Swing started (audio/VFX hook): heavy, comboStep, facing.
        public event Action<bool, int, int> OnSwing;
        /// Hit resolved (audio/VFX hook): victim, damage, step,
        /// result, hit position, heavy.
        public event Action<GameObject, float, int, VillagerHitResult, Vector3, bool> OnHitDetailed;

        // generous: NonAlloc silently drops colliders past the
        // buffer size, and a street strike circle can overlap
        // ground/platform/prop/enemy colliders all at once
        static readonly Collider2D[] HitBuffer = new Collider2D[32];
        float cooldown, buffer, comboTimer, strikeTimer = -1f;
        // Luo air down+attack intent, latched at press time:
        // the swing may only start after recovery, by which
        // time Down can have been released / re-read; without
        // the latch the dive silently became a normal air swing
        float slamIntent;
        int pendingStep;
        int pendingKind;   // 0 combo, 1 entry, 2 slam shockwave

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (weaponSocket == null) weaponSocket = GetComponentInChildren<WeaponSocket2D>();
            if (motor == null) motor = GetComponent<HeroMotor2D>();
            if (motor != null) motor.SlamLanded += OnSlamLanded;
        }

        public void QueueAttack()
        {
            buffer = attackBufferTime;
            if (heavyHero && motor != null && !motor.IsGrounded
                && motor.DownHeld)
                slamIntent = 0.5f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            cooldown -= dt; comboTimer -= dt;
            // intent survives landing until it expires or the
            // buffered swing starts: one slow frame can land
            // Luo before StartSwing runs, and clearing on
            // grounded ate the dive (autotest slam sample:
            // airborne+down at queue, grounded next frame)
            slamIntent -= dt;
            // nail magazine refills out of combat (never pick up
            // ammo); melee hits with another weapon feed it too
            if (NailAmmo < nailMagazine
                && Time.time - lastCombatActionAt > 3.5f)
            {
                if (!nailReloadAnnounced)
                {
                    nailReloadAnnounced = true;
                    SfxPlayer2D.Instance?.Play(SfxKind.NailGunReload);
                }
                nailReloadTimer -= dt;
                if (nailReloadTimer <= 0f)
                {
                    NailAmmo++;
                    nailReloadTimer = 0.7f;
                }
            }
            if (comboTimer <= 0f && ComboStep != 0) { ComboStep = 0; }
            if (readKeyboard && isActive)
            {
                var kb = Keyboard.current;
                if (kb != null && (kb.jKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame)) QueueAttack();
                if (kb != null && kb.qKey.wasPressedThisFrame) weaponSocket?.SwapNext();
            }
            // check before decrementing the buffer: one slow frame
            // (dt > attackBufferTime on a busy phone) must not eat
            // a buffered swing before it can start
            if (buffer > 0f && cooldown <= 0f && isActive) StartSwing();
            buffer -= dt;
            if (strikeTimer >= 0f)
            {
                strikeTimer -= dt;
                if (strikeTimer < 0f) Strike();
            }
            // weapon swing arc: overhead chop / thrust / 360 spin
            if (swingArcT >= 0f && weaponSocket != null)
            {
                swingArcT += dt;
                float k = Mathf.Clamp01(swingArcT / swingArcDur);
                float ang = -swingArcTotal * 0.5f
                            + swingArcTotal * k;
                var w = weaponSocket.Current;
                float baseAng = w != null ? w.localAngle : -55f;
                weaponSocket.transform.localRotation =
                    Quaternion.Euler(0, 0, baseAng + ang
                        * (motor != null ? motor.Facing : 1));
                if (k >= 1f)
                {
                    swingArcT = -1f;
                    weaponSocket.Apply();
                    if (animator != null) animator.speed = 1f;
                }
            }
        }

        void StartSwing()
        {
            buffer = 0f;
            LastSwingWeaponId = CurrentWeaponId;
            pendingKind = 0;
            pendingStep = ComboStep;
            bool gun = IsGun(LastSwingWeaponId);
            LastSwingDry = LastSwingWeaponId == "nailgun"
                           && NailAmmo <= 0;
            var move = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
            LastMoveName = move.name;
            if (gun) { GunProfile(LastSwingWeaponId, out float gcd, out _, out _, out _, out _); cooldown = gcd * move.cooldownMul; }
            else cooldown = comboCooldown[Mathf.Clamp(pendingStep, 0, comboCooldown.Length - 1)]
                            * move.cooldownMul;
            if (animator != null) animator.speed = move.animSpeed;
            swingArcTotal = move.swingArc;
            swingArcDur = Mathf.Max(0.12f, cooldown);
            swingArcT = 0f;
            comboTimer = comboResetTime;
            ComboStep = (ComboStep + 1) % comboDamageMul.Length;
            animator?.SetTrigger("Attack");
            OnSwing?.Invoke(heavyHero, pendingStep,
                            motor != null ? motor.Facing : 1);
            var rb = GetComponent<Rigidbody2D>();
            bool airborne = motor != null && !motor.IsGrounded;
            if (heavyHero && motor != null
                && ((airborne && motor.DownHeld) || slamIntent > 0f))
            {
                // Luo air down+attack: dive, shockwave on landing.
                // Intent latched in the air but the swing only
                // starts after touchdown (slow frame): the slam
                // shockwave fires on the spot instead of a plain
                // ground swing.
                slamIntent = 0f;
                strikeTimer = -1f;
                Debug.Log("[Slice] Luo slam dive");
                if (airborne) motor.StartSlam();
                else OnSlamLanded();
                return;
            }
            strikeTimer = move.strikeDelay;
            if (airborne && !heavyHero)
                motor.StartAirHang(airHangTime);   // Xia hangs while chaining
            else if (rb != null && motor != null && motor.IsGrounded)
                // per-weapon movement: hammer plants, pipe lunges,
                // shotgun recoils back, pole hops into the spin
                rb.linearVelocity = new Vector2(
                    motor.Facing * move.pulse,
                    Mathf.Max(rb.linearVelocity.y, move.hop));
        }

        // Hero panel + weapon BONUS (WeaponEntry.damage/poiseBonus).
        // Unarmed uses the bare panel until the first pickup.
        float BaseDamage(out float range, out bool armed, out float poise)
        {
            var w = weaponSocket != null ? weaponSocket.Current : null;
            armed = w != null && w.unlocked;   // weapons are earned, not owned at start
            range = armed ? w.range : 1.15f;  // bare fists: short + weak
            poise = armed ? basePoiseDamage + w.poiseBonus : barePoiseDamage;
            return armed ? baseDamage + w.damage : bareDamage;
        }

    }
}
