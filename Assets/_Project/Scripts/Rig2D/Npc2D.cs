using System.Collections;
using UnityEngine;

namespace Luo2.Rig2D
{
    /// Which controlled villager this is. Each kind asks the player a
    /// different question (archetype, not palette swap):
    /// Guard = shield, denies the front; Dancer = support, buffs allies;
    /// Delivery = ranged kiter; Cleaner = slow wide sweep that pushes.
    public enum VillagerKind { Guard, Dancer, Delivery, Cleaner,
        HoeFarmer, LanternPatrol }

    public enum VillagerHitResult { Landed, Blocked, PostureHit }

    /// Whole-game telegraph semantics (Q01): Yellow = interruptible
    /// by hitting (stun cancels the strike); Red = hyper-armour,
    /// dodge it (only a poise break interrupts). Shape differs too
    /// (yellow single diamond, red spiked diamond) so it reads at
    /// small size / without colour.
    public enum TelegraphKind { None, Yellow, Red }

    public static class TelegraphBadge2D
    {
        static Sprite yellow, red;
        public static Sprite SpriteFor(TelegraphKind kind)
        {
            if (kind == TelegraphKind.Yellow)
                return yellow ??= Make(false);
            if (kind == TelegraphKind.Red)
                return red ??= Make(true);
            return null;
        }
        static Sprite Make(bool isRed)
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var fill = isRed ? new Color(0.92f, 0.16f, 0.12f)
                             : new Color(1f, 0.78f, 0.10f);
            var ink = new Color(0.14f, 0.11f, 0.16f);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float nx = (x - 63.5f) / 63.5f, ny = (y - 63.5f) / 63.5f;
                float d = Mathf.Abs(nx) + Mathf.Abs(ny); // diamond
                // red gets four spikes past the diamond corners
                float spike = isRed
                    ? Mathf.Max(Mathf.Abs(nx) * 1.9f + Mathf.Abs(ny) * 5f,
                                Mathf.Abs(ny) * 1.9f + Mathf.Abs(nx) * 5f)
                    : 99f;
                Color c = Color.clear;
                if (d < 0.98f || spike < 1.55f) c = ink;
                if (d < 0.84f) c = fill;
                // exclamation: bar + dot, ink on yellow, white on red
                var mark = isRed ? Color.white : ink;
                if (Mathf.Abs(nx) < 0.10f && ny > -0.08f && ny < 0.46f)
                    c = mark;
                if (nx * nx + (ny + 0.34f) * (ny + 0.34f) < 0.016f)
                    c = mark;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, N, N),
                                 new Vector2(0.5f, 0.5f), 128f);
        }
    }

    /// Controlled villager NPC on the 2D skeletal rig. Movement and
    /// defence live here; attack execution (damage, projectiles, aura)
    /// lives in VillagerAttack2D, which reads kind/state from here.
    /// Down = copper bell breaks, villager wakes up.
    [RequireComponent(typeof(Rigidbody2D))]
    public class Npc2D : MonoBehaviour
    {
        public VillagerKind kind = VillagerKind.Guard;
        /// Catalog id (EnemyCatalog2D.Id, e.g. "JarThrower").
        /// Plain string on purpose: Rig2D must not reference the
        /// gameplay catalog (no circular dependency). The scene
        /// builder sets this before activation; VillagerAttack2D
        /// resolves it and only IsNew kinds use catalog mechanics
        /// (the original six keep their hardcoded behaviour).
        public string enemyId;
        public float hp = 40f;
        /// Heal cap. Builder sets it from the catalog def; if left
        /// 0, Awake snapshots the authored hp as the cap.
        public float maxHp;
        /// Front-block stance (pot-lid blocker): frontal hits chip
        /// and chew poise exactly like the guard's shield. Set by
        /// the builder or by the catalog mechanic on strike.
        public bool frontBlock;
        public float speed = 1.6f;
        public float aggroRange = 6f;
        public Animator animator;
        public Transform visual;
        public Transform target;
        public float patrolRange = 2.2f;

        // --- village enemy face swap (HoeFarmer / LanternPatrol) ---
        // Same-size heads, bones never move: controlled / warn /
        // hurt / awake faces + glowing bell-rune overlay + head
        // telegraph icon. Awake = bell broken, rune out, weapon
        // dropped, wave (Awake bool clip) instead of lying flat.
        public SpriteRenderer headRenderer;
        public Sprite headControlled, headWarn, headHurt, headAwake;
        public SpriteRenderer runeRenderer;
        public Sprite telegraphSprite;
        public Sprite weaponDropSprite;
        public int TelegraphShownCount { get; private set; }
        public int WarnFaceCount { get; private set; }
        public TelegraphKind TelegraphKindCurrent { get; private set; }
        public int TelegraphShownFrame { get; private set; } = -1;
        public int TelegraphHiddenFrame { get; private set; } = -1;
        public bool TelegraphVisible =>
            (badgeSr != null && badgeSr.enabled)
            || (telegraphSr != null && telegraphSr.enabled);
        /// Red-telegraph hyper-armour: hits damage/chew poise but
        /// do not flinch or cancel the strike.
        public bool HyperArmour => Time.time < hyperArmourUntil;
        public void SetHyperArmour(float seconds) =>
            hyperArmourUntil = Mathf.Max(hyperArmourUntil,
                                         Time.time + seconds);
        public float ShieldFlash01 =>
            Mathf.Clamp01(shieldFlash / 0.18f);
        public bool HeadIsAwake => headRenderer != null
            && headAwake != null && headRenderer.sprite == headAwake;
        public bool HeadIsWarn => headRenderer != null
            && headWarn != null && headRenderer.sprite == headWarn;
        public bool RuneVisible => runeRenderer != null
            && runeRenderer.enabled;
        SpriteRenderer telegraphSr, badgeSr;
        float hyperArmourUntil = -99f;
        GameObject weaponDrop;
        float faceRestoreAt = -1f, attackLock;
        bool warnFace;

        // --- soft lock (Day 2) ---
        // Counter hero is faster, nobody is ever immune: guard frontal
        // hits chip 25% HP for BOTH heroes and chew shield poise
        // (Luo at 2.5x, Xia slowly); shield empty = broken 2.5s with
        // 1.5x vulnerability; back hits always land full. Other
        // villagers have poise too: empty poise = interrupted/stunned
        // 1.2s, which is how fast hits stop the dancer's fan, pin the
        // delivery rider, etc. Stats come from SoftLockTuning via the
        // scene builder (hp/poiseMax/speed fields below).
        public float poiseMax = 30f;
        public float Poise { get; private set; }
        public float postureMax { get => poiseMax; set => poiseMax = value; }
        public float Posture => Poise;
        public bool GuardBroken => brokenTimer > 0f;
        /// ZZZ-style Daze: poise/shield break opens a chain
        /// window (enemy cannot act, takes the chain hit).
        public bool IsDazed => !down && Time.time < dazedUntil;
        public float DazedRemaining =>
            Mathf.Max(0f, dazedUntil - Time.time);
        float dazedUntil = -99f;
        /// Parry assist lands: attack cancelled, big Daze build.
        public void ApplyParry(float poiseDamage)
        {
            if (down) return;
            ShowTelegraph(false); SetWarnFace(false);
            hyperArmourUntil = -99f;
            attackLock = Mathf.Max(attackLock, 0.9f);
            stun = Mathf.Max(stun, 0.9f);
            lastPostureHitAt = Time.time;
            Poise -= poiseDamage;
            if (Poise <= 0f && hp > 0f)
            {
                if (BlocksFront)
                { Poise = 0f; brokenTimer = 2.5f; OnShieldBroken?.Invoke(this); }
                else { Poise = poiseMax; OnPoiseBroken?.Invoke(this); }
                dazedUntil = Time.time + 3f;
                stun = Mathf.Max(stun, 1.6f);
            }
            if (rb != null) rb.linearVelocity =
                new Vector2(-FacingDir * 3.5f, 2.5f);
        }
        public bool Enraged => enrageTimer > 0f;
        public event System.Action<Npc2D> OnDownEvent;
        public event System.Action<Npc2D> OnShieldBroken;
        public event System.Action<Npc2D> OnPoiseBroken;
        public event System.Action<Npc2D, VillagerHitResult> OnHitLanded;
        public bool IsDown => down;
        public bool Buffed => Time.time < buffUntil;
        public int FacingDir => dir >= 0f ? 1 : -1;
        public bool CanAttack => !down && stun <= 0f && !GuardBroken;
        public bool IsStunned => !down && stun > 0f;
        public float StunLeft => Mathf.Max(0f, stun);
        /// Elite = the heavy kinds (guard shield / hoe farmer):
        /// firecracker stuns them 2s instead of waking outright.
        public bool IsElite => kind == VillagerKind.Guard
                               || kind == VillagerKind.HoeFarmer;
        /// Pinned by a nail-gun shot: rooted + cannot attack.
        public bool IsPinned => !down && Time.time < pinnedUntil;
        float pinnedUntil = -99f;

        /// Nail-gun pin: short root that opens a window for the
        /// other hero (manifest: 钉住定身,给罗想破盾窗口).
        float slowUntil = -99f;
        public bool IsSlowed => Time.time < slowUntil;
        public void ApplySlow(float duration)
        { if (!down) slowUntil = Mathf.Max(slowUntil, Time.time + duration); }
        public void ApplyPin(float duration)
        {
            if (down) return;
            pinnedUntil = Mathf.Max(pinnedUntil, Time.time + duration);
            stun = Mathf.Max(stun, duration);
            attackLock = Mathf.Max(attackLock, duration);
            if (rb != null)
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }

        Rigidbody2D rb;
        float homeX, dir = 1f, stun, buffUntil = -99f;
        /// Spawn x (chapter placement checks use this, not the
        /// live position, which drifts as the villager hunts).
        /// Dormant village enemies are inactive in the scene, so
        /// Awake (which records homeX) has not run yet - fall back
        /// to the authored scene position for them.
        public float HomeX => homeX != 0f ? homeX
                                             : transform.position.x;
        float brokenTimer, enrageTimer, lastPostureHitAt = -99f;
        float retreatTimer, turnTimer; int desiredDir = 1;
        bool down, tintDirty;
        SpriteRenderer[] renderers;
        SpriteRenderer shieldSr;
        SpriteRenderer[] posturePips;
        float shieldFlash;

        float StopDist => kind switch
        {
            VillagerKind.Dancer => 1.55f,   // fan reach
            VillagerKind.Cleaner => 1.9f,   // broom reach
            VillagerKind.HoeFarmer => 1.85f,    // hoe chop reach
            VillagerKind.LanternPatrol => 1.65f, // lantern sweep
            _ => 1.15f,
        };

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual == null) visual = transform;
            renderers = GetComponentsInChildren<SpriteRenderer>();
            homeX = transform.position.x;
            if (maxHp <= 0f) maxHp = hp;
            Poise = poiseMax;
            if (BlocksFront) BuildGuardTells();
            if (telegraphSprite != null)
            {
                var go = new GameObject("TelegraphWarn");
                go.transform.SetParent(transform, false);
                // kind icon sits beside the universal badge so the
                // yellow/red read is never covered by it
                go.transform.localPosition = new Vector3(0.52f, 2.28f, 0f);
                go.transform.localScale = Vector3.one * 0.72f;
                telegraphSr = go.AddComponent<SpriteRenderer>();
                telegraphSr.sprite = telegraphSprite;
                telegraphSr.sortingOrder = 90;
                telegraphSr.enabled = false;
            }
            {
                var go = new GameObject("TelegraphBadge");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(
                    telegraphSprite != null ? -0.34f : 0f, 2.34f, 0f);
                go.transform.localScale = Vector3.one * 0.58f;
                badgeSr = go.AddComponent<SpriteRenderer>();
                badgeSr.sortingOrder = 92;
                badgeSr.enabled = false;
            }
        }

        void Update()
        {
            if (TelegraphVisible)
            {
                // flash inside the windup; badge pulses in size too
                float a = 0.72f + 0.28f * Mathf.Sin(Time.time * 22f);
                if (telegraphSr != null && telegraphSr.enabled)
                {
                    var tint = TelegraphKindCurrent == TelegraphKind.Yellow
                        ? new Color(1f, 0.82f, 0.30f) : Color.white;
                    telegraphSr.color = new Color(tint.r, tint.g, tint.b, a);
                }
                if (badgeSr != null && badgeSr.enabled)
                {
                    badgeSr.color = new Color(1f, 1f, 1f, a);
                    float pulse = 0.58f
                        * (1f + 0.13f * Mathf.Sin(Time.time * 22f));
                    badgeSr.transform.localScale = Vector3.one * pulse;
                }
            }
            if (runeRenderer != null && runeRenderer.enabled && !down)
            {
                float pulse = warnFace ? 1.25f
                    : 1f + 0.12f * Mathf.Sin(Time.time * 3.2f);
                runeRenderer.transform.localScale =
                    Vector3.one * 0.42f * pulse;
            }
            if (faceRestoreAt > 0f && Time.time >= faceRestoreAt
                && !down)
            {
                faceRestoreAt = -1f;
                if (headRenderer != null && !warnFace)
                    headRenderer.sprite = headControlled;
            }
            if (down) { rb.linearVelocity = new Vector2(0, rb.linearVelocity.y); return; }
            attackLock -= Time.deltaTime;
            stun -= Time.deltaTime;
            shieldFlash -= Time.deltaTime;
            float vx = 0f;
            float effSpeed = speed * (Buffed ? 1.4f : 1f)
                             * (IsSlowed ? 0.45f : 1f);

            if (GuardBroken)
            {
                brokenTimer -= Time.deltaTime;
                if (brokenTimer <= 0f)
                {
                    // window missed: shield comes back, no punishment
                    // spiral - the soft lock must stay finishable
                    Poise = poiseMax;
                    Debug.Log("[Rig2D] guard shield restored");
                }
            }
            else if (Poise < poiseMax
                     && Time.time - lastPostureHitAt > 4f)
                Poise = Mathf.Min(poiseMax,
                                  Poise + poiseMax * 0.5f * Time.deltaTime);
            retreatTimer -= Time.deltaTime;

            if (stun <= 0f && !GuardBroken && attackLock <= 0f)
            {
                float dist = target != null ? target.position.x - transform.position.x : 999f;
                float adist = Mathf.Abs(dist);
                if (adist < aggroRange)
                {
                    // facing turns with a reaction delay, so dashing
                    // or sliding behind the guard really opens his
                    // back for a few hits before he turns
                    int want = dist >= 0 ? 1 : -1;
                    if (want != desiredDir) { desiredDir = want; turnTimer = 0f; }
                    turnTimer += Time.deltaTime;
                    float turnDelay = kind == VillagerKind.Guard ? 0.45f : 0.2f;
                    if (turnTimer >= turnDelay) dir = desiredDir;
                    if (kind == VillagerKind.Delivery && retreatTimer > 0f)
                        vx = -dir * effSpeed * 1.7f;   // hit-and-run retreat
                    else
                    if (kind == VillagerKind.Delivery)
                    {
                        // kiter: hold the 3.2-4.6m band, throw from there
                        if (adist < 2.6f) vx = -dir * effSpeed * 1.25f;
                        else if (adist > 4.6f) vx = dir * effSpeed * 1.15f;
                    }
                    else if (adist > StopDist)
                    {
                        float mul = kind switch
                        {
                            VillagerKind.Guard => Enraged ? 1.9f : 1.15f, // shield advance
                            VillagerKind.Dancer => 1.5f,
                            VillagerKind.HoeFarmer => 1.0f,      // slow, heavy
                            VillagerKind.LanternPatrol => 1.25f, // patrol pace
                            _ => 1.35f,
                        };
                        vx = dir * effSpeed * mul;
                    }
                }
                else
                {
                    if (Mathf.Abs(transform.position.x - homeX) > patrolRange)
                        dir = Mathf.Sign(homeX - transform.position.x);
                    vx = dir * effSpeed * (kind == VillagerKind.Delivery ? 0.7f : 1f);
                }
            }
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
            visual.localScale = new Vector3(dir >= 0 ? 1 : -1, 1, 1);
            animator?.SetBool("IsRunning", Mathf.Abs(vx) > 0.2f);
            UpdateGuardTells();
            if (Buffed && !down) TintAll(new Color(1.25f, 1.05f, 0.75f));
            else if (!down && tintDirty) { TintAll(Color.white); tintDirty = false; }
        }

        public void PlayAttack() => animator?.SetTrigger("Attack");

        /// Dancer's drum-beat aura: move/attack faster for a while.
        public void ApplyBuff(float duration)
        {
            if (down) return;
            buffUntil = Time.time + duration;
        }

        /// Ally heal (bell-ringer / chief). Never revives a downed
        /// villager; capped at maxHp. Returns hp actually restored.
        public float Heal(float amount)
        {
            if (down || amount <= 0f) return 0f;
            float cap = maxHp > 0f ? maxHp : hp + amount;
            float healed = Mathf.Min(amount, Mathf.Max(0f, cap - hp));
            hp += healed;
            return healed;
        }

        /// Ally shield = poise refill. Restoring poise to a broken
        /// guard / front-blocker also ends the broken window (the
        /// shield is back up), capped at poiseMax.
        public void ApplyShield(float poiseAmount)
        {
            if (down || poiseAmount <= 0f) return;
            if (GuardBroken) brokenTimer = 0f;
            Poise = Mathf.Min(poiseMax, Poise + poiseAmount);
        }

        /// Enter/leave the front-block stance; builds the shield
        /// tell on first use if Awake already ran without it.
        public void SetFrontBlock(bool on)
        {
            frontBlock = on;
            if (on && shieldSr == null && rb != null) BuildGuardTells();
        }

        bool BlocksFront => kind == VillagerKind.Guard || frontBlock;

        public VillagerHitResult TakeHit(float damage, int fromDir)
            => TakeHit(damage, fromDir, false, 0, 6f);

        public VillagerHitResult TakeHit(float damage, int fromDir,
                                         bool attackerHeavy, int comboStep)
            => TakeHit(damage, fromDir, attackerHeavy, comboStep,
                       attackerHeavy ? 25f : 6f);

        /// Soft lock hit resolution. attackerHeavy = Luo.
        /// Guard frontal: 25% HP chip for everyone (never 0/immune),
        /// shield poise chewed at Luo 2.5x / Xia 0.35x; broken =
        /// 2.5s stun + 1.5x vulnerability. Everyone else: poise
        /// empty = 1.2s interrupt stun. Heavy hits scatter the
        /// villager (chase cost), light hits pin him in place -
        /// that knockback split is part of the soft lock.
        public VillagerHitResult TakeHit(float damage, int fromDir,
                                         bool attackerHeavy, int comboStep,
                                         float poiseDamage)
        {
            if (down) return VillagerHitResult.Landed;
            lastPostureHitAt = Time.time;
            bool finisher = comboStep >= 2;
            float poi = poiseDamage * (finisher ? 1.3f : 1f);
            bool frontal = FacingDir == -fromDir;
            if (BlocksFront && !GuardBroken && frontal)
            {
                shieldFlash = 0.18f;
                hp -= damage * 0.25f;              // chip, never immune
                Poise -= poi * (attackerHeavy ? 2.5f : 0.35f);
                rb.linearVelocity = new Vector2(
                    fromDir * (attackerHeavy ? 2.2f : 0.8f),
                    rb.linearVelocity.y);
                if (Poise <= 0f && hp > 0f)
                {
                    Poise = 0f;
                    brokenTimer = 2.5f;
                    dazedUntil = Time.time + 3f;
                    stun = 0f;
                    Debug.Log("[Rig2D] guard shield BROKEN");
                    OnShieldBroken?.Invoke(this);
                }
                if (hp <= 0f) GoDown();
                OnHitLanded?.Invoke(this, VillagerHitResult.PostureHit);
                return VillagerHitResult.PostureHit;
            }

            float mul = GuardBroken ? 1.5f : 1f;
            hp -= damage * mul;
            Poise -= poi;
            bool poiseBroke = false;
            if (!BlocksFront && Poise <= 0f && hp > 0f)
            {
                poiseBroke = true;
                Poise = poiseMax;                  // refills for next cycle
                stun = 1.6f;                       // dazed window
                dazedUntil = Time.time + 3f;
                rb.linearVelocity = new Vector2(fromDir * 2.0f, 2.0f);
                Debug.Log($"[Rig2D] {kind} poise broken, interrupted");
                OnPoiseBroken?.Invoke(this);
            }
            else if (!Enraged && !HyperArmour)
            {
                stun = attackerHeavy ? 0.35f : 0.16f;
                // heavy scatter vs light pin
                rb.linearVelocity = attackerHeavy
                    ? new Vector2(fromDir * (finisher ? 5.5f : 4.5f), 3.5f)
                    : new Vector2(fromDir * (finisher ? 2.4f : 1.4f), 0.9f);
            }
            if (kind == VillagerKind.Delivery && !poiseBroke && hp > 0f)
                retreatTimer = 0.7f;   // breaks away unless poise-pinned
            if (headRenderer != null && headHurt != null && hp > 0f)
            {
                headRenderer.sprite = headHurt;
                faceRestoreAt = Time.time + 0.35f;
            }
            if (HasParam("Hurt")) animator.SetTrigger("Hurt");
            if (hp <= 0f) GoDown();
            OnHitLanded?.Invoke(this, VillagerHitResult.Landed);
            return VillagerHitResult.Landed;
        }

        /// Firecracker string burst (Q06): the bang breaks the
        /// guard's shield, clears hyper-armour, and clarity
        /// surges (hp is the control meter - down = wakes up).
        /// Low-hp villagers wake outright; elites are stunned
        /// 2s. Heroes are never touched by this path.
        /// Returns true if this burst woke the villager.
        public bool ApplyFirecracker(float clarityDamage)
        {
            if (down) return false;
            hyperArmourUntil = -99f;      // clear hyper-armour
            ShowTelegraph(false);
            if (BlocksFront && !GuardBroken)
            {
                Poise = 0f;
                brokenTimer = 2.5f;       // shield broken window
                Debug.Log("[Rig2D] firecracker broke guard shield");
                OnShieldBroken?.Invoke(this);
            }
            else if (!BlocksFront)
                Poise = 0f;
            hp -= clarityDamage;
            stun = Mathf.Max(stun, IsElite ? 2f : 1.2f);
            attackLock = Mathf.Max(attackLock, stun);
            var rb2 = GetComponent<Rigidbody2D>();
            if (rb2 != null)
                rb2.linearVelocity = new Vector2(
                    rb2.linearVelocity.x * 0.2f, rb2.linearVelocity.y);
            if (headRenderer != null && headHurt != null && hp > 0f)
            {
                headRenderer.sprite = headHurt;
                faceRestoreAt = Time.time + 0.5f;
            }
            if (hp <= 0f) { GoDown(); return true; }
            OnHitLanded?.Invoke(this, VillagerHitResult.Landed);
            return false;
        }

        /// Q12 clear-heart bell: full-screen 2s daze, no damage,
        /// no shield break - windups/hyper-armour are cancelled
        /// so the ring never lies about a strike still coming.
        public void ApplyBellStun(float duration)
        {
            if (down) return;
            hyperArmourUntil = -99f;
            ShowTelegraph(false);
            SetWarnFace(false);
            stun = Mathf.Max(stun, duration);
            attackLock = Mathf.Max(attackLock, duration);
            var rb2 = GetComponent<Rigidbody2D>();
            if (rb2 != null)
                rb2.linearVelocity =
                    new Vector2(rb2.linearVelocity.x * 0.2f,
                                rb2.linearVelocity.y);
        }

        void GoDown()
        {
            down = true;
            brokenTimer = 0f; enrageTimer = 0f;
            animator?.SetBool("IsRunning", false);
            warnFace = false;
            ShowTelegraph(false);
            if (runeRenderer != null) runeRenderer.enabled = false;
            if (headRenderer != null && headAwake != null)
                headRenderer.sprite = headAwake;
            DropWeapon();
            // bell breaks: village enemies wake and wave (Awake
            // clip); street villagers fall back and stay down
            // (Down clip); old controllers get the plain tip-over
            if (HasParam("Awake")) animator.SetBool("Awake", true);
            else if (HasParam("Down")) animator.SetBool("Down", true);
            else visual.localRotation = Quaternion.Euler(0, 0, -82f);
            TintAll(new Color(0.85f, 0.9f, 1f));
            if (shieldSr != null) shieldSr.enabled = false;
            if (posturePips != null)
                foreach (var p in posturePips) p.enabled = false;
            Debug.Log("[Rig2D] villager woke up");
            OnDownEvent?.Invoke(this);
        }

        /// Wake a downed villager back up (respawn / scripted tests).
        public void Revive(float newHp)
        {
            hp = newHp; maxHp = Mathf.Max(maxHp, newHp); down = false; stun = 0f; attackLock = 0f;
            Poise = poiseMax; brokenTimer = 0f; enrageTimer = 0f; retreatTimer = 0f;
            dazedUntil = -99f;
            warnFace = false;
            ShowTelegraph(false);
            if (runeRenderer != null) runeRenderer.enabled = true;
            if (headRenderer != null && headControlled != null)
                headRenderer.sprite = headControlled;
            if (weaponDrop != null) { Destroy(weaponDrop); weaponDrop = null; }
            var sock = GetComponentInChildren<WeaponSocket2D>(true);
            if (sock != null) sock.Apply();
            if (HasParam("Awake")) animator.SetBool("Awake", false);
            if (HasParam("Down")) animator.SetBool("Down", false);
            visual.localRotation = Quaternion.identity;
            TintAll(Color.white);
            if (shieldSr != null) shieldSr.enabled = true;
        }

        /// Windup face + rune flare (attack execution drives this).
        public void SetWarnFace(bool on)
        {
            warnFace = on;
            if (headRenderer == null) return;
            if (on && headWarn != null)
            {
                headRenderer.sprite = headWarn;
                WarnFaceCount++;
            }
            else if (!on && !down && headControlled != null
                     && faceRestoreAt < 0f)
                headRenderer.sprite = headControlled;
        }

        public void ShowTelegraph(bool on) => ShowTelegraph(on,
            kind == VillagerKind.HoeFarmer
            || kind == VillagerKind.Cleaner
                ? TelegraphKind.Red : TelegraphKind.Yellow);

        public void ShowTelegraph(bool on, TelegraphKind tKind)
        {
            if (on)
            {
                if (!TelegraphVisible)
                {
                    TelegraphShownCount++;
                    TelegraphShownFrame = Time.frameCount;
                }
                TelegraphKindCurrent = tKind;
                if (badgeSr != null)
                {
                    badgeSr.sprite =
                        TelegraphBadge2D.SpriteFor(tKind);
                    badgeSr.enabled = badgeSr.sprite != null;
                }
                if (telegraphSr != null) telegraphSr.enabled = true;
            }
            else
            {
                if (TelegraphVisible)
                    TelegraphHiddenFrame = Time.frameCount;
                TelegraphKindCurrent = TelegraphKind.None;
                hyperArmourUntil = -99f;
                if (badgeSr != null) badgeSr.enabled = false;
                if (telegraphSr != null) telegraphSr.enabled = false;
            }
        }

        /// Plant feet for windup + recovery (hoe stuck in ground,
        /// lantern recoil): movement AI holds still, facing locked.
        public void LockMovement(float seconds) =>
            attackLock = Mathf.Max(attackLock, seconds);

        void DropWeapon()
        {
            var sock = GetComponentInChildren<WeaponSocket2D>(true);
            if (sock != null)
            {
                var sr = sock.GetComponent<SpriteRenderer>();
                if (sr != null) sr.enabled = false;
            }
            if (weaponDropSprite == null || weaponDrop != null) return;
            weaponDrop = new GameObject("DroppedWeapon");
            weaponDrop.transform.position = transform.position
                + new Vector3(FacingDir * 0.75f, 0.16f, 0f);
            weaponDrop.transform.rotation =
                Quaternion.Euler(0, 0, FacingDir * -72f);
            weaponDrop.transform.localScale = Vector3.one * 0.85f;
            var dsr = weaponDrop.AddComponent<SpriteRenderer>();
            dsr.sprite = weaponDropSprite;
            dsr.sortingOrder = 5;
        }

        // ---- guard tells: shield arc in front + posture pips ----
        // Icons only, no floating text.
        void BuildGuardTells()
        {
            if (shieldSr != null) return;
            var shield = new GameObject("ShieldTell");
            shield.transform.SetParent(transform, false);
            shieldSr = shield.AddComponent<SpriteRenderer>();
            shieldSr.sprite = ShieldSprite();
            shieldSr.sortingOrder = 66;
            posturePips = new SpriteRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                var pip = new GameObject("PosturePip" + i);
                pip.transform.SetParent(transform, false);
                pip.transform.localPosition = new Vector3((i - 1) * 0.27f, 2.22f, 0f);
                pip.transform.localScale = Vector3.one * 0.72f;
                var sr = pip.AddComponent<SpriteRenderer>();
                sr.sprite = PipSprite();
                sr.sortingOrder = 67;
                posturePips[i] = sr;
            }
        }

        void UpdateGuardTells()
        {
            if (shieldSr == null) return;
            shieldSr.enabled = !down && !GuardBroken;
            shieldSr.transform.localPosition = new Vector3(dir * 0.62f, 1.05f, 0f);
            shieldSr.color = shieldFlash > 0f
                ? new Color(1f, 0.95f, 0.6f, 0.95f)
                : new Color(0.75f, 0.85f, 1f, Enraged ? 0.85f : 0.55f);
            float frac = poiseMax > 0f ? Poise / poiseMax : 0f;
            for (int i = 0; i < posturePips.Length; i++)
            {
                posturePips[i].enabled = !down;
                bool lit = frac > i / 3f;
                posturePips[i].color = GuardBroken
                    ? new Color(1f, 0.4f, 0.3f, 0.9f)
                    : lit ? new Color(1f, 0.72f, 0.25f, 0.95f)
                          : new Color(0.25f, 0.25f, 0.3f, 0.7f);
            }
        }

        static Sprite shieldSprite, pipSprite;
        static Sprite ShieldSprite()
        {
            if (shieldSprite != null) return shieldSprite;
            var tex = new Texture2D(48, 96);
            for (int y = 0; y < 96; y++)
            for (int x = 0; x < 48; x++)
            {
                float nx = (x - 23.5f) / 23.5f, ny = (y - 47.5f) / 47.5f;
                float d = nx * nx + ny * ny;
                tex.SetPixel(x, y, d > 1f ? Color.clear
                    : d > 0.72f ? Color.white
                    : new Color(1f, 1f, 1f, 0.35f));
            }
            tex.Apply();
            shieldSprite = Sprite.Create(tex, new Rect(0, 0, 48, 96),
                new Vector2(0.5f, 0.5f), 64f);
            return shieldSprite;
        }
        static Sprite PipSprite()
        {
            if (pipSprite != null) return pipSprite;
            var tex = new Texture2D(16, 16);
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                tex.SetPixel(x, y,
                    x == 0 || y == 0 || x == 15 || y == 15
                        ? new Color(0.15f, 0.15f, 0.18f) : Color.white);
            tex.Apply();
            pipSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16),
                new Vector2(0.5f, 0.5f), 64f);
            return pipSprite;
        }

        bool HasParam(string name)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return false;
            foreach (var par in animator.parameters)
                if (par.name == name) return true;
            return false;
        }

        void TintAll(Color c)
        {
            tintDirty = c != Color.white;
            foreach (var r in renderers)
                if (r != null && r != shieldSr) r.color = c;
        }

    }

    /// Walk-over weapon pickup: unlocks + equips, big feedback moment.
    public class WeaponPickup2D : MonoBehaviour
    {
        public string weaponId = "pipe";
        public string label = "Steel Pipe";
        bool taken;
        void OnTriggerEnter2D(Collider2D other)
        {
            if (taken) return;
            var hero = other.GetComponentInParent<Hero2DController>();
            if (hero == null || hero.weaponSocket == null) return;
            if (hero.weaponSocket.Unlock(weaponId))
            {
                taken = true;
                Debug.Log($"[Rig2D] NEW WEAPON unlocked: {label} (Q to swap)");
                gameObject.SetActive(false);
            }
        }
        void Update() => transform.position += Vector3.up * Mathf.Sin(Time.time * 3f) * 0.0015f;
    }
}
