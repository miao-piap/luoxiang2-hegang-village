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
    public class MeleeCombat2D : MonoBehaviour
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
        public static bool IsGun(string id) =>
            id == "shotgun" || id == "pistol" || id == "smg" || id == "nailgun";
        // gun profile: cooldown, range, pellets, recoil, flash scale
        public static void GunProfile(string id, out float cd, out float range,
            out int pellets, out float recoil, out float flash)
        {
            switch (id)
            {
                case "shotgun": cd=0.85f; range=5.5f; pellets=6; recoil=4.5f; flash=1.7f; break;
                case "smg":     cd=0.11f; range=8f;   pellets=1; recoil=0.7f; flash=0.8f; break;
                case "nailgun": cd=0.28f; range=7f;   pellets=1; recoil=1.0f; flash=0.6f; break;
                default:        cd=0.34f; range=9f;   pellets=1; recoil=1.6f; flash=1f; break; // pistol
            }
        }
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
        /// ZZZ chain attack: partner tags in on a Dazed enemy
        /// with a heavy finisher-class blow (invuln from swap).
        public void ChainAttack()
        {
            ChainAttackCount++;
            LastChainMoveName = CurrentMove.chainName;
            LastSwingWeaponId = CurrentWeaponId;
            buffer = 0f; pendingKind = 3; pendingStep = 2;
            cooldown = Mathf.Max(cooldown, 0.45f);
            comboTimer = comboResetTime;
            animator?.SetTrigger("Attack");
            OnSwing?.Invoke(true, 2, motor != null ? motor.Facing : 1);
            strikeTimer = 0.09f;
            var rb = GetComponent<Rigidbody2D>();
            if (rb != null && motor != null)
                rb.linearVelocity = new Vector2(
                    motor.Facing * 5f, Mathf.Max(rb.linearVelocity.y, 1.5f));
        }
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
        int pendingStep;
        int pendingKind;   // 0 combo, 1 entry, 2 slam shockwave

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (weaponSocket == null) weaponSocket = GetComponentInChildren<WeaponSocket2D>();
            if (motor == null) motor = GetComponent<HeroMotor2D>();
            if (motor != null) motor.SlamLanded += OnSlamLanded;
        }

        public void QueueAttack() => buffer = attackBufferTime;

        /// Swap-cancel: outgoing hero drops recovery (and any strike
        /// that has not landed yet) so the tag feels instant.
        public void CancelForSwap()
        {
            buffer = 0f;
            cooldown = 0f;
            strikeTimer = -1f;
            motor?.CancelDash();
        }

        /// Incoming hero enters attacking (0.15s-class判定, i-frames are
        /// granted by HeroSwap2D). Luo: radial shockwave. Xia: low
        /// sliding thrust through the enemy's position.
        public void EntryAttack()
        {
            EntryAttackCount++;
            LastAssistMoveName = CurrentMove.assistName;
            LastSwingWeaponId = CurrentWeaponId;
            LastAssistMoveName = CurrentMove.assistName;
            LastSwingWeaponId = CurrentWeaponId;
            buffer = 0f;
            pendingKind = 1;
            pendingStep = 2;   // finisher-class posture damage for Luo
            cooldown = Mathf.Max(cooldown, heavyHero ? 0.4f : 0.25f);
            comboTimer = comboResetTime;
            animator?.SetTrigger("Attack");
            OnSwing?.Invoke(heavyHero, 2, motor != null ? motor.Facing : 1);
            strikeTimer = 0.07f;
            var rb = GetComponent<Rigidbody2D>();
            if (rb != null && motor != null)
            {
                var mv = CurrentMove;
                // assist entry movement differs per weapon/hero:
                // pole vaults, shotgun recoils back, sign charges...
                float vx = motor.Facing * (heavyHero
                    ? Mathf.Max(1.6f, mv.pulse * 0.7f)
                    : entrySlideDistance / 0.18f);
                if (CurrentWeaponId == "shotgun") vx = -motor.Facing * 3f;
                rb.linearVelocity = new Vector2(vx,
                    Mathf.Max(rb.linearVelocity.y, mv.hop));
            }
        }

        void OnSlamLanded()
        {
            if (!isActive) return;
            SlamCount++;
            pendingKind = 2;
            pendingStep = 2;
            Strike();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            cooldown -= dt; comboTimer -= dt;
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
            if (airborne && heavyHero && motor.DownHeld)
            {
                // Luo air down+attack: dive, shockwave on landing
                strikeTimer = -1f;
                Debug.Log("[Slice] Luo slam dive");
                motor.StartSlam();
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

        void Strike()
        {
            if (pendingKind == 0 && IsGun(LastSwingWeaponId)) { FireGun(); pendingKind = 0; return; }
            float baseDmg = BaseDamage(out float weaponRange, out _, out float basePoise);
            int facing = motor != null ? motor.Facing : 1;
            float dmg, range;
            Vector2 origin;
            bool radial = pendingKind != 0;
            if (pendingKind == 1)          // entry attack
            {
                dmg = baseDmg * (heavyHero ? entryDamageMulLuo : entryDamageMulXia);
                range = heavyHero ? entryRadiusLuo : Mathf.Max(weaponRange, 1.35f);
                origin = (Vector2)transform.position
                         + new Vector2(heavyHero ? 0f : facing * 0.7f, 0.9f);
            }
            else if (pendingKind == 3)     // chain attack
            {
                var cmv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
                dmg = baseDmg * cmv.chainDmgMul;
                range = cmv.chainRange;
                origin = (Vector2)transform.position
                         + new Vector2(facing * 0.6f, 1.0f);
            }
            else if (pendingKind == 2)     // slam shockwave
            {
                dmg = baseDmg * slamDamageMul;
                range = slamRadius;
                origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            }
            else                           // combo swing
            {
                var mv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
                dmg = baseDmg * comboDamageMul[
                    Mathf.Clamp(pendingStep, 0, comboDamageMul.Length - 1)];
                range = weaponRange * mv.rangeMul;
                origin = (Vector2)transform.position
                         + new Vector2(facing * mv.originX, mv.originY);
                if (mv.special == WeaponSpecial.BothSides)
                    origin = (Vector2)transform.position
                             + new Vector2(0f, mv.originY);
            }
            float poiseDmg = basePoise * (pendingKind == 1 && heavyHero ? 2f
                               : pendingKind == 2 ? 1.4f : 1f)
                * WeaponMoves2D.For(heavyHero, LastSwingWeaponId).poiseMul;
            // Q03: Luo tag-in ALWAYS breaks shield / hyper-armour,
            // even bare-handed before the first pickup (guard shield
            // 70, hoe poise 55; floor 60 x finisher 1.3 = 78, and
            // the guard frontal multiplier takes it far past 70).
            // Cooldown 1.5s / i-frames 0.25s stay as tuned.
            if (pendingKind == 1 && heavyHero)
                poiseDmg = Mathf.Max(poiseDmg, 60f);
            dmg *= nextHitMul;
            if (pendingKind == 1 && !heavyHero)
                ClearEntryProjectiles(facing);
            int n = Physics2D.OverlapCircleNonAlloc(origin, range, HitBuffer, enemyMask);
            if (pendingKind == 1 && !heavyHero)
            {
                // Q03: Xia tag-in reaches UP - a second high circle
                // so an enemy standing on an awning/roof edge in
                // front of her is face-checked, not whiffed under.
                var high = (Vector2)transform.position
                           + new Vector2(facing * 0.9f, 2.05f);
                var extra = new Collider2D[16];
                int m = Physics2D.OverlapCircleNonAlloc(
                    high, 1.35f, extra, enemyMask);
                for (int i = 0; i < m && n < HitBuffer.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < n; j++)
                        if (HitBuffer[j] == extra[i]) { dup = true; break; }
                    if (!dup) HitBuffer[n++] = extra[i];
                }
            }
            bool landed = false;
            for (int i = 0; i < n; i++)
            {
                // smashable props share the melee query (same hit
                // path as enemies); their own material sfx plays
                // via BreakablesDirector2D, never flesh/metal
                var prop = HitBuffer[i]
                    .GetComponentInParent<Breakable2D>();
                if (prop != null)
                {
                    if (prop.IsBroken) continue;
                    int pDir = radial
                        ? (prop.transform.position.x
                           >= transform.position.x ? 1 : -1)
                        : facing;
                    if (!prop.TakeHit(dmg, pDir)) continue;
                    landed = true;
                    OnHit?.Invoke(prop.gameObject, dmg, pendingStep);
                    if (prop.IsBroken)
                    {
                        // light 40ms-class hitstop on the break
                        // only, never the heavy enemy freeze
                        var pFeel = HitFeelProfile.DefaultParams(
                            HitTier.Light, ShakeDirection.Horizontal);
                        Hitstop.Play(gameObject, prop.gameObject,
                                     pFeel);
                    }
                    continue;
                }
                var npc = HitBuffer[i].GetComponentInParent<Npc2D>();
                if (npc == null)
                {
                    // street-end mini-boss shares the same hit path
                    var boss = HitBuffer[i]
                        .GetComponentInParent<BossHeShangSheng2D>();
                    if (boss == null || boss.IsDown || !boss.IsActive)
                        continue;
                    int bDir = radial
                        ? (boss.transform.position.x >= transform.position.x
                           ? 1 : -1)
                        : facing;
                    if (!boss.TakeHit(dmg, bDir, heavyHero, pendingStep,
                                      poiseDmg))
                        continue;
                    Vector3 bPos = boss.transform.position
                                   + new Vector3(bDir * -0.3f, 1.0f, 0f);
                    OnHitDetailed?.Invoke(boss.gameObject, dmg, pendingStep,
                                          VillagerHitResult.Landed, bPos,
                                          heavyHero);
                    landed = true;
                    BloodFx2D.Burst(bPos, bDir, pendingStep >= 2 ? 26 : 16,
                                    pendingStep >= 2 ? 1.5f : 1f);
                    OnHit?.Invoke(boss.gameObject, dmg, pendingStep);
                    var bTier = pendingStep >= 2
                        ? HitTier.Heavy : HitTier.Light;
                    var bFeel = HitFeelProfile.DefaultParams(
                        bTier, ShakeDirection.Horizontal);
                    Hitstop.Play(gameObject, boss.gameObject, bFeel);
                    if (Camera.main != null)
                        DirectionalShake.On(Camera.main)
                            .Shake(bFeel, facing);
                    var bFlash = boss.GetComponent<HitFlash>()
                        ?? boss.gameObject.AddComponent<HitFlash>();
                    bFlash.Play(bFeel);
                    continue;
                }
                if (npc.hp <= 0f) continue;
                int hitDir = radial
                    ? (npc.transform.position.x >= transform.position.x ? 1 : -1)
                    : facing;
                bool wasHyper = npc.HyperArmour;
                var result = npc.TakeHit(dmg, hitDir, heavyHero, pendingStep, poiseDmg);
                ApplyWeaponSpecial(npc, hitDir);
                if (pendingKind == 1 && heavyHero && wasHyper
                    && !npc.IsDown)
                {
                    // Q03: red-telegraph hyper-armour gets LAUNCHED
                    // by Luo's tag-in, not just poise-chipped - the
                    // tactical answer to a cleaner/hoe windup.
                    var nrb = npc.GetComponent<Rigidbody2D>();
                    if (nrb != null)
                        nrb.linearVelocity = new Vector2(
                            hitDir * 6.5f, 4.5f);
                    EntryHyperArmourBreaks++;
                }
                Vector3 hitPos = npc.transform.position
                                 + new Vector3(hitDir * -0.3f, 1.1f, 0f);
                OnHitDetailed?.Invoke(npc.gameObject, dmg, pendingStep,
                                      result, hitPos, heavyHero);
                if (result == VillagerHitResult.PostureHit && !heavyHero)
                {
                    // Xia frontal on the shield: chip damage landed
                    // (soft lock, never immune) but she recoils and
                    // loses rhythm - circling behind is the answer
                    var rb = GetComponent<Rigidbody2D>();
                    if (rb != null && pendingKind == 0)
                        rb.linearVelocity = new Vector2(-facing * 3.4f, 1.6f);
                    cooldown = Mathf.Max(cooldown, 0.34f);
                    if (Camera.main != null)
                        DirectionalShake.On(Camera.main).Shake(
                            HitFeelProfile.DefaultParams(HitTier.Light,
                                ShakeDirection.Horizontal), -facing);
                    landed = true;
                    OnHit?.Invoke(npc.gameObject, dmg, pendingStep);
                    continue;
                }
                landed = true;
                BloodFx2D.Burst(hitPos, hitDir,
                    npc.hp <= 0f ? 34 : pendingStep >= 2 ? 24 : 15,
                    npc.hp <= 0f ? 1.7f : pendingStep >= 2 ? 1.4f : 1f);
                OnHit?.Invoke(npc.gameObject, dmg, pendingStep);
                // feel: freeze attacker+victim animators only, directional shake
                var tier = pendingStep >= 2
                           || result == VillagerHitResult.PostureHit
                    ? HitTier.Heavy : HitTier.Light;
                var feel = HitFeelProfile.DefaultParams(tier,
                    ShakeDirection.Horizontal);
                Hitstop.Play(gameObject, npc.gameObject, feel);
                if (Camera.main != null) DirectionalShake.On(Camera.main).Shake(feel, facing);
                var flash = npc.GetComponent<HitFlash>() ?? npc.gameObject.AddComponent<HitFlash>();
                flash.Play(feel);
            }
            if (landed)
            {
                nextHitMul = 1f;   // perfect-dodge bonus spent
                lastCombatActionAt = Time.time;
                if (!IsGun(LastSwingWeaponId))
                    NailAmmo = Mathf.Min(nailMagazine, NailAmmo + 2);
            }
            ComboCount = landed ? ComboCount + 1 : 0;
            OnComboChanged?.Invoke(ComboCount);
            pendingKind = 0;
        }
        /// Per-weapon on-hit mechanic (not just damage).
        void ApplyWeaponSpecial(Npc2D npc, int hitDir)
        {
            if (npc.IsDown) return;
            var mv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
            var nrb = npc.GetComponent<Rigidbody2D>();
            switch (mv.special)
            {
                case WeaponSpecial.Launch:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 3f * mv.knockMul, 6f);
                    break;
                case WeaponSpecial.Pull:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(-hitDir * 5f, 1.5f);
                    break;
                case WeaponSpecial.Pin:
                    npc.ApplyPin(heavyHero ? 1.4f : 0.9f); break;
                case WeaponSpecial.Knockback:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 8f * mv.knockMul, 3f);
                    break;
                case WeaponSpecial.Shred:
                case WeaponSpecial.Bleed:
                    BloodFx2D.Burst(npc.transform.position
                        + Vector3.up * 1.1f, hitDir, 22, 1.5f);
                    npc.ApplySlow(1.2f);
                    break;
                case WeaponSpecial.Slow:
                    npc.ApplySlow(1.6f); break;
                case WeaponSpecial.ShieldBreak:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 5f, 2f);
                    break;
            }
        }

        /// Q03: Xia tag-in swats enemy projectiles (delivery meal
        /// boxes) out of the air around her entry slide, so swapping
        /// to her is the answer to incoming弹幕. Pooled boxes just
        /// deactivate; a spark marks each clear (no floating text).
        void ClearEntryProjectiles(int facing)
        {
            Vector2 centre = (Vector2)transform.position
                             + new Vector2(facing * 0.6f, 1.1f);
            foreach (var proj in FindObjectsByType<VillagerProjectile2D>(
                         FindObjectsSortMode.None))
            {
                if (!proj.gameObject.activeInHierarchy) continue;
                if (Vector2.Distance(proj.transform.position, centre)
                    > 3.0f) continue;
                VfxPlayer2D.Instance?.Play(VfxKind.SparkLight,
                    proj.transform.position, facing < 0, 0.9f);
                proj.gameObject.SetActive(false);
                EntryProjectilesCleared++;
            }
        }

        /// Nail landed (projectile callback): same hit events as
        /// melee/hitscan so audio/VFX/combo react identically.
        public void NotifyNailHit(GameObject victim, float dmg,
                                  VillagerHitResult result, Vector3 pos,
                                  bool pinned)
        {
            lastCombatActionAt = Time.time;
            if (pinned) NailsPinned++;
            // QA #7: nail hits bleed like other gun hits (smaller
            // than shotgun); props don't, shield chip barely does.
            bool flesh = victim.GetComponentInParent<Npc2D>() != null
                || victim.GetComponentInParent<BossHeShangSheng2D>()
                   != null;
            if (flesh)
                BloodFx2D.Burst(pos, motor != null ? motor.Facing : 1,
                    result == VillagerHitResult.PostureHit ? 5 : 12,
                    1.0f);
            OnHitDetailed?.Invoke(victim, dmg, pendingStep, result,
                                  pos, heavyHero);
            OnHit?.Invoke(victim, dmg, pendingStep);
            ComboCount++;
            OnComboChanged?.Invoke(ComboCount);
        }

        // Nail gun fires a physical nail (NailProjectile art) that
        // pins villagers (NailStuck + root) or sticks into walls as
        // a foothold; 6-round magazine, dry click when empty.
        void FireNail(Vector3 muzzle, int facing, float range,
                      float recoil, float flashScale)
        {
            var rb = GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.linearVelocity = new Vector2(-facing * recoil,
                                                rb.linearVelocity.y);
            if (NailAmmo <= 0) return;   // dry click already sounded
            NailAmmo--;
            ShotsFired++;
            nailReloadAnnounced = false;
            lastCombatActionAt = Time.time;
            float baseDmg = BaseDamage(out _, out _, out float basePoise);
            float dmg = baseDmg * nextHitMul;
            nextHitMul = 1f;
            var go = new GameObject("NailProjectile");
            go.transform.position = muzzle;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = nailProjectileSprite;
            sr.sortingOrder = 67;
            go.transform.localScale = Vector3.one * 0.8f;
            var proj = go.AddComponent<NailProjectile2D>();
            proj.owner = this;
            proj.stuckSprite = nailStuckSprite;
            proj.damage = dmg;
            proj.poiseDamage = basePoise;
            proj.comboStep = pendingStep;
            proj.velocity = new Vector2(facing * 17f, 0f);
            proj.maxRange = range + 0.5f;
            proj.pinDuration = nailPinDuration;
            GunFx2D.Shot(muzzle, muzzle + new Vector3(facing * 0.7f, 0f, 0f),
                         facing, flashScale);
            OnComboChanged?.Invoke(ComboCount);
        }

        // Hitscan gun: muzzle at hand socket, tracer + flash, recoil,
        // pellets spread for shotgun, blood burst on flesh hit.
        void FireGun()
        {
            string id = LastSwingWeaponId;
            GunProfile(id, out _, out float range, out int pellets,
                       out float recoil, out float flashScale);
            float baseDmg = BaseDamage(out _, out _, out float basePoise);
            int facing = motor != null ? motor.Facing : 1;
            Vector3 muzzle = weaponSocket != null
                ? weaponSocket.transform.position + new Vector3(facing * 0.55f, 0.1f, 0f)
                : transform.position + new Vector3(facing * 0.9f, 1.15f, 0f);
            if (id == "nailgun")
            {
                FireNail(muzzle, facing, range, recoil, flashScale);
                return;
            }
            var rb = GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.linearVelocity = new Vector2(-facing * recoil,
                                                rb.linearVelocity.y);
            ShotsFired++;
            bool anyHit = false;
            // QA #6: one shot = one blood budget. Pellets hitting
            // the same victim add diminishing droplets and share
            // ONE splatter; whole shot capped well under the
            // 160-drop pool (was up to 180 drops + 6 splatters).
            int shotBlood = 0;
            var bloodied = new System.Collections.Generic.HashSet<GameObject>();
            for (int pellet = 0; pellet < pellets; pellet++)
            {
                float spreadY = pellets > 1
                    ? (pellet - (pellets - 1) / 2f) * 0.28f
                    : UnityEngine.Random.Range(-0.06f, 0.06f);
                Vector3 end = muzzle + new Vector3(facing * range, spreadY, 0f);
                // nearest living enemy in the shot lane
                Npc2D best = null; BossHeShangSheng2D bestBoss = null;
                float bestDist = range;
                foreach (var npc in FindObjectsByType<Npc2D>(FindObjectsSortMode.None))
                {
                    if (npc.hp <= 0f || !npc.gameObject.activeInHierarchy) continue;
                    float dx = (npc.transform.position.x - muzzle.x) * facing;
                    float dy = Mathf.Abs(npc.transform.position.y + 1.0f
                                         - (muzzle.y + spreadY * dx / range));
                    if (dx < 0.2f || dx > bestDist || dy > 0.85f) continue;
                    bestDist = dx; best = npc; bestBoss = null;
                }
                foreach (var boss in FindObjectsByType<BossHeShangSheng2D>(FindObjectsSortMode.None))
                {
                    if (boss.IsDown || !boss.IsActive) continue;
                    float dx = (boss.transform.position.x - muzzle.x) * facing;
                    if (dx < 0.2f || dx > bestDist) continue;
                    if (Mathf.Abs(boss.transform.position.y + 1.0f - muzzle.y) > 1.0f) continue;
                    bestDist = dx; bestBoss = boss; best = null;
                }
                float dmg = (id == "shotgun" ? baseDmg * 0.55f
                           : id == "smg" ? baseDmg * 0.8f : baseDmg) * nextHitMul;
                // hero x gun: Xia pistol crits every 3rd, Luo
                // pistol is a slow heavy slug; Luo SMG suppresses
                if (id == "pistol" && !heavyHero
                    && ShotsFired % 3 == 0) dmg *= 2.2f;
                if (id == "pistol" && heavyHero) dmg *= 1.5f;
                if (best != null)
                {
                    Vector3 hitPos = best.transform.position
                                     + new Vector3(-facing * 0.25f, 1.05f, 0f);
                    end = hitPos;
                    var result = best.TakeHit(dmg, facing, heavyHero, 1, basePoise);
                    if (id == "smg") best.ApplySlow(heavyHero ? 1.8f : 1f);
                    if (id == "shotgun")
                    {
                        var brb = best.GetComponent<Rigidbody2D>();
                        if (brb != null) brb.linearVelocity =
                            new Vector2(facing * (heavyHero ? 9f : 6f), 3.5f);
                    }
                    bool firstBlood = bloodied.Add(best.gameObject);
                    int drops = Mathf.Min(
                        firstBlood ? (best.hp <= 0f ? 30 : 18) : 6,
                        Mathf.Max(0, 54 - shotBlood));
                    if (drops > 0)
                    {
                        BloodFx2D.Burst(hitPos, facing, drops,
                            id == "shotgun" ? 1.6f : 1.15f,
                            splatter: firstBlood);
                        shotBlood += drops;
                    }
                    OnHitDetailed?.Invoke(best.gameObject, dmg, 1, result, hitPos, heavyHero);
                    OnHit?.Invoke(best.gameObject, dmg, 1);
                    var fl = best.GetComponent<HitFlash>() ?? best.gameObject.AddComponent<HitFlash>();
                    fl.Play(HitFeelProfile.DefaultParams(HitTier.Light, ShakeDirection.Horizontal));
                    anyHit = true;
                }
                else if (bestBoss != null)
                {
                    Vector3 hitPos = bestBoss.transform.position
                                     + new Vector3(-facing * 0.25f, 1.0f, 0f);
                    end = hitPos;
                    if (bestBoss.TakeHit(dmg, facing, heavyHero, 1, basePoise))
                    {
                        bool firstBlood = bloodied.Add(bestBoss.gameObject);
                        int drops = Mathf.Min(firstBlood ? 20 : 6,
                            Mathf.Max(0, 54 - shotBlood));
                        if (drops > 0)
                        {
                            BloodFx2D.Burst(hitPos, facing, drops, 1.3f,
                                            splatter: firstBlood);
                            shotBlood += drops;
                        }
                        OnHit?.Invoke(bestBoss.gameObject, dmg, 1);
                        anyHit = true;
                    }
                }
                GunFx2D.Shot(muzzle, end, facing, flashScale);
            }
            if (Camera.main != null)
                DirectionalShake.On(Camera.main).Shake(
                    HitFeelProfile.DefaultParams(
                        id == "shotgun" ? HitTier.Heavy : HitTier.Light,
                        ShakeDirection.Horizontal), -facing);
            if (anyHit) { nextHitMul = 1f; ComboCount++; }
            OnComboChanged?.Invoke(ComboCount);
        }
    }
}
