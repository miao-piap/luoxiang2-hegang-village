using System;
using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// He Shangsheng, street-end mini-boss (2D skeletal rig).
    /// Design (searched first: telegraph -> commit -> recover loop):
    /// every attack announces itself (bell icon over the head, then a
    /// direction / ground-range tell), locks its target at windup so
    /// the tell is honest, and ends in a clear punish window.
    /// - Sonic bell: windup, then ground sound rings expand from his
    ///   feet; jump / double-jump / dash i-frames avoid them.
    /// - Bell slam: windup with a ground target circle locked on the
    ///   landing spot, leap, ground shockwave, long recovery.
    /// Poise: hits chew poise even through windup hyper-armour;
    /// empty poise interrupts the windup and staggers him (hurt face,
    /// bonus damage) - Luo breaks it fast, Xia needs a full string.
    /// Phase 2 at half HP: roar, shorter windups/cooldowns, faster
    /// feet, one extra sonic ring. No floating text anywhere; the
    /// boss bar is a bell icon + graphic bar + poise pips.
    [RequireComponent(typeof(Rigidbody2D))]
    public class BossHeShangSheng2D : MonoBehaviour
    {
        public enum BossState
        {
            Dormant, Entrance, Chase, WindupSonic, Sonic,
            WindupSlam, SlamLeap, Recover, Stagger, PhaseRoar, Down
        }

        [Header("Panel (villagers are 80-140 HP; Luo ~30/hit, Xia ~12)")]
        public float maxHp = 360f;
        public float poiseMax = 70f;
        public float walkSpeed = 2.0f;
        public float sonicDamage = 12f;
        public float slamDamage = 16f;

        [Header("Wiring (BossRig2DBuilder)")]
        public Animator animator;
        public Transform visual;
        public SpriteRenderer headRenderer;
        public Sprite headSmug, headHurt, headDown;
        public Sprite telegraphBell, telegraphSonic;
        public Transform target;          // active hero, set by bootstrap

        public BossState State { get; private set; } = BossState.Dormant;
        public float Hp { get; private set; }
        public float Poise { get; private set; }
        public bool IsDown => State == BossState.Down;
        public bool IsActive => State != BossState.Dormant;
        public bool Phase2 { get; private set; }
        public int FacingDir => dir;
        // counters for the scripted slice test / tuning telemetry
        public int EntranceCount { get; private set; }
        public int SonicCount { get; private set; }
        public int SlamCount { get; private set; }
        public int TelegraphCount { get; private set; }
        public int StaggerCount { get; private set; }
        public int HurtFaceCount { get; private set; }
        public bool TelegraphVisible =>
            bellWarn != null && bellWarn.enabled
            || sonicWarn != null && sonicWarn.enabled;
        /// Boss moves are RED telegraphs (hyper-armour windups).
        public bool RedBadgeVisible =>
            badgeWarn != null && badgeWarn.enabled;
        public int TelegraphShownFrame { get; private set; } = -1;
        public int TelegraphHiddenFrame { get; private set; } = -1;
        public float GroundTellWidth { get; private set; }
        public int RingPoolSize => rings.Count;
        public bool HeadIsHurt =>
            headRenderer != null && headRenderer.sprite == headHurt;
        public bool HeadIsDown =>
            headRenderer != null && headRenderer.sprite == headDown;

        public event Action<BossHeShangSheng2D> OnEntrance;
        public event Action<BossHeShangSheng2D> OnSonicWindup;
        public event Action<BossHeShangSheng2D> OnSlamWindup;
        public event Action<BossHeShangSheng2D> OnHurt;
        public event Action<BossHeShangSheng2D> OnSonic;
        public event Action<BossHeShangSheng2D> OnSlamLand;
        public event Action<BossHeShangSheng2D> OnPhase2;
        public event Action<BossHeShangSheng2D> OnDefeated;
        public event Action<BossHeShangSheng2D> OnStaggered;

        Rigidbody2D rb;
        SpriteRenderer bellWarn, sonicWarn, badgeWarn;
        GameObject groundTell;
        int dir = -1;                     // enters facing the street
        float stateT, attackCd = 0.8f, lastHitAt = -99f;
        float faceRestoreAt = -1f, turnTimer;
        int desiredDir = -1, lastAttack = -1, sameAttackRun;
        bool phasePending;
        Vector3 leapFrom, leapTo;
        float leapDur = 0.45f;
        readonly List<Ring> rings = new List<Ring>();

        class Ring
        {
            public GameObject go;
            public SpriteRenderer sr;
            public float radius, speed, maxRadius;
            public bool hitDone, harmless;
        }

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual == null) visual = transform.Find("Visual");
            Hp = maxHp;
            Poise = poiseMax;
            bellWarn = MakeWarn("TelegraphBellWarn", telegraphBell, 90);
            sonicWarn = MakeWarn("TelegraphSonicWarn", telegraphSonic, 91);
            badgeWarn = MakeWarn("TelegraphBadge",
                TelegraphBadge2D.SpriteFor(TelegraphKind.Red), 92);
            badgeWarn.transform.localPosition =
                new Vector3(-0.55f, 2.34f, 0f);
            badgeWarn.transform.localScale = Vector3.one * 0.58f;
            // pooled ground tell + sonic rings (zero combat
            // Instantiate/Destroy, Q02)
            groundTell = new GameObject("BossGroundTell");
            var gsr = groundTell.AddComponent<SpriteRenderer>();
            gsr.sprite = EllipseSprite();
            gsr.color = new Color(1f, 0.35f, 0.2f, 0.85f);
            gsr.sortingOrder = 46;
            groundTell.SetActive(false);
            for (int i = 0; i < 8; i++)
            {
                var go = new GameObject("BossSonicRing_" + i);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = EllipseSprite();
                sr.color = new Color(1f, 0.72f, 0.25f, 0.9f);
                sr.sortingOrder = 47;
                go.SetActive(false);
                rings.Add(new Ring { go = go, sr = sr, radius = -99f,
                                     maxRadius = 1f, hitDone = true,
                                     harmless = true });
            }
            ApplyFacing();
        }

        SpriteRenderer MakeWarn(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            // ~0.28 x body height (1.61u), above the head
            go.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            go.transform.localScale = Vector3.one * 0.9f;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        /// Street cleared: drop in at the street end, bell first.
        public void ActivateEntrance(Transform hero)
        {
            if (State != BossState.Dormant) return;
            target = hero;
            gameObject.SetActive(true);
            EntranceCount++;
            transform.position = new Vector3(35.2f, 3.4f, 0f);
            dir = desiredDir = -1;
            ApplyFacing();
            rb.simulated = false;
            SetState(BossState.Entrance, 0.85f);
            ShowBellWarn(true);
            OnEntrance?.Invoke(this);
            Debug.Log("[Boss] He Shangsheng entrance");
        }

        /// Q12 clear-heart bell: 2s stagger, windup tells hide
        /// with it (never mid-leap/entrance - those finish).
        public bool ApplyBellStun(float duration)
        {
            if (!IsActive || IsDown
                || State == BossState.Entrance
                || State == BossState.SlamLeap
                || State == BossState.PhaseRoar) return false;
            ShowBellWarn(false);
            if (sonicWarn != null) sonicWarn.enabled = false;
            if (badgeWarn != null) badgeWarn.enabled = false;
            if (groundTell != null) groundTell.SetActive(false);
            StaggerCount++;
            SetState(BossState.Stagger, duration);
            return true;
        }

        void SetState(BossState s, float duration = 0f)
        {
            State = s;
            stateT = duration;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            TickRings(dt);
            if (faceRestoreAt > 0f && Time.time >= faceRestoreAt
                && State != BossState.Down)
            {
                faceRestoreAt = -1f;
                SetFace(headSmug);
            }
            // poise regens only if left alone
            if (IsActive && !IsDown && Poise < poiseMax
                && Time.time - lastHitAt > 4f
                && State != BossState.Stagger)
                Poise = Mathf.Min(poiseMax,
                                  Poise + poiseMax * 0.25f * dt);

            switch (State)
            {
                case BossState.Dormant:
                case BossState.Down:
                    return;
                case BossState.Entrance:
                {
                    float k = 1f - Mathf.Clamp01(stateT / 0.85f);
                    var p = transform.position;
                    p.y = Mathf.Lerp(3.4f, 0.05f, k * k);
                    transform.position = p;
                    FlashWarn(bellWarn);
                    stateT -= dt;
                    if (stateT <= 0f)
                    {
                        transform.position =
                            new Vector3(transform.position.x, 0.05f, 0f);
                        rb.simulated = true;
                        ShowBellWarn(false);
                        SpawnRing(4.5f, 2.6f, harmless: true);
                        attackCd = 0.9f;
                        SetState(BossState.Chase);
                    }
                    return;
                }
                case BossState.Chase:
                    TickChase(dt);
                    return;
                case BossState.WindupSonic:
                    StopX();
                    FlashWarn(bellWarn);
                    FlashWarn(badgeWarn);
                    // sonic-direction tell for the last stretch
                    if (stateT < 0.42f && !sonicWarn.enabled)
                    {
                        sonicWarn.flipX = dir < 0;
                        sonicWarn.enabled = true;
                        TelegraphCount++;
                    }
                    stateT -= dt;
                    if (stateT <= 0f) FireSonic();
                    return;
                case BossState.Sonic:
                    StopX();
                    stateT -= dt;
                    if (stateT <= 0f) EnterRecover(Phase2 ? 0.85f : 1.05f);
                    return;
                case BossState.WindupSlam:
                    StopX();
                    FlashWarn(bellWarn);
                    FlashWarn(badgeWarn);
                    if (groundTell != null && groundTell.activeSelf)
                    {
                        // alpha pulses; width NEVER does - the edge
                        // is the 1.7u slam radius, exactly
                        var sr = groundTell.GetComponent<SpriteRenderer>();
                        var c = sr.color;
                        c.a = 0.68f + 0.27f * Mathf.Sin(Time.time * 18f);
                        sr.color = c;
                    }
                    stateT -= dt;
                    if (stateT <= 0f) StartLeap();
                    return;
                case BossState.SlamLeap:
                {
                    stateT -= dt;
                    float k = 1f - Mathf.Clamp01(stateT / leapDur);
                    var p = Vector3.Lerp(leapFrom, leapTo, k);
                    p.y += Mathf.Sin(k * Mathf.PI) * 1.5f;
                    transform.position = p;
                    if (stateT <= 0f) LandSlam();
                    return;
                }
                case BossState.Recover:
                case BossState.Stagger:
                case BossState.PhaseRoar:
                    StopX();
                    if (State == BossState.PhaseRoar) FlashWarn(bellWarn);
                    stateT -= dt;
                    if (stateT <= 0f)
                    {
                        ShowBellWarn(false);
                        if (State == BossState.Stagger)
                            Poise = poiseMax;
                        attackCd = Phase2 ? 0.75f : 1.05f;
                        SetState(BossState.Chase);
                    }
                    return;
            }
        }

        void TickChase(float dt)
        {
            if (target == null) { StopX(); return; }
            float dx = target.position.x - transform.position.x;
            float adx = Mathf.Abs(dx);
            // facing turns with a small delay: dashing behind him
            // really opens his back for a beat
            int want = dx >= 0f ? 1 : -1;
            if (want != desiredDir) { desiredDir = want; turnTimer = 0f; }
            turnTimer += dt;
            if (turnTimer >= 0.22f && dir != desiredDir)
            {
                dir = desiredDir;
                ApplyFacing();
            }
            float speed = walkSpeed * (Phase2 ? 1.3f : 1f);
            float vx = 0f;
            if (adx > 2.7f) vx = dir * speed;
            else if (adx < 1.5f) vx = -dir * speed * 0.8f;  // keep bell room
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
            animator?.SetBool("IsRunning", Mathf.Abs(vx) > 0.2f);

            if (debugHoldAttacks) return;
            attackCd -= dt;
            if (attackCd > 0f) return;
            // pick by distance, never the same move three times
            int pick;
            if (adx > 3.4f) pick = UnityEngine.Random.value < 0.75f ? 0 : 1;
            else if (adx < 1.6f) pick = UnityEngine.Random.value < 0.5f ? 1 : 0;
            else pick = UnityEngine.Random.value < 0.65f ? 1 : 0;
            if (pick == lastAttack && sameAttackRun >= 2) pick = 1 - pick;
            StartAttack(pick);
        }

        void StartAttack(int pick)
        {
            sameAttackRun = pick == lastAttack ? sameAttackRun + 1 : 1;
            lastAttack = pick;
            animator?.SetBool("IsRunning", false);
            if (pick == 0)
            {
                SetState(BossState.WindupSonic, Phase2 ? 0.62f : 0.78f);
                animator?.SetTrigger("AttackBell");
                ShowBellWarn(true);
                ShowRedBadge(true);
                TelegraphCount++;
                OnSonicWindup?.Invoke(this);
                Debug.Log("[Boss] sonic windup");
            }
            else
            {
                // landing spot locks NOW: the ground tell is honest
                float tx = target != null ? target.position.x
                                          : transform.position.x + dir * 2f;
                tx = Mathf.Clamp(tx, -0.5f, 36.6f);
                leapTo = new Vector3(tx, 0.05f, 0f);
                if (Mathf.Abs(leapTo.x - transform.position.x) < 1.2f)
                    leapTo.x = Mathf.Clamp(
                        transform.position.x + dir * 1.2f, -0.5f, 36.6f);
                ShowGroundTell(leapTo);
                SetState(BossState.WindupSlam, Phase2 ? 0.55f : 0.68f);
                animator?.SetTrigger("AttackSlam");
                ShowBellWarn(true);
                ShowRedBadge(true);
                TelegraphCount++;
                OnSlamWindup?.Invoke(this);
                Debug.Log("[Boss] slam windup");
            }
        }

        /// Scripted-test hook: force the next move through the same
        /// real windup/telegraph/damage path a player would see.
        public void DebugForceAttack(bool sonic)
        {
            if (State == BossState.Chase) StartAttack(sonic ? 0 : 1);
        }

        /// Scripted-test hook: hold the attack decision so forced
        /// moves are deterministic (real windup/damage still runs).
        public bool debugHoldAttacks;

        void FireSonic()
        {
            ShowBellWarn(false);
            ShowRedBadge(false);   // hides on the strike frame
            sonicWarn.enabled = false;
            SonicCount++;
            int count = Phase2 ? 4 : 3;
            for (int i = 0; i < count; i++)
                SpawnRing(5.2f, 4.6f, harmless: false, delay: i * 0.34f);
            SetState(BossState.Sonic, 0.55f);
            OnSonic?.Invoke(this);
            Debug.Log("[Boss] sonic rings out");
        }

        void StartLeap()
        {
            ShowBellWarn(false);
            ShowRedBadge(false);   // hides on the commit frame
            HideGroundTell();
            leapFrom = transform.position;
            leapDur = Mathf.Clamp(
                Mathf.Abs(leapTo.x - leapFrom.x) / 9f, 0.34f, 0.55f);
            rb.simulated = false;
            SetState(BossState.SlamLeap, leapDur);
        }

        void LandSlam()
        {
            transform.position = leapTo;
            rb.simulated = true;
            rb.linearVelocity = Vector2.zero;
            SlamCount++;
            SpawnRing(7f, 1.9f, harmless: true);
            OnSlamLand?.Invoke(this);
            Debug.Log("[Boss] bell slam lands");
            if (target != null)
            {
                float dx = target.position.x - transform.position.x;
                if (Mathf.Abs(dx) < 1.7f && target.position.y < 1.0f)
                    target.GetComponent<HeroHealth2D>()
                          ?.TakeHit(slamDamage, dx >= 0f ? 1 : -1, 1.6f);
            }
            if (phasePending) { EnterPhase2(); return; }
            EnterRecover(Phase2 ? 1.1f : 1.4f);   // the punish window
        }

        void EnterRecover(float duration)
        {
            animator?.SetBool("IsRunning", false);
            SetState(BossState.Recover, duration);
        }

        void EnterPhase2()
        {
            phasePending = false;
            Phase2 = true;
            HideGroundTell();
            sonicWarn.enabled = false;
            animator?.SetTrigger("AttackBell");
            ShowBellWarn(true);
            SpawnRing(5f, 3f, harmless: true);
            SetState(BossState.PhaseRoar, 0.9f);
            OnPhase2?.Invoke(this);
            Debug.Log("[Boss] phase 2 - bell frenzy");
        }

        /// Hero hit resolution. Hyper-armour during windups (he does
        /// not flinch out of a telegraphed move), but poise always
        /// chews down; empty poise interrupts + staggers.
        public bool TakeHit(float damage, int fromDir, bool attackerHeavy,
                            int comboStep, float poiseDamage)
        {
            if (State == BossState.Dormant || IsDown) return false;
            lastHitAt = Time.time;
            float mul = State == BossState.Stagger ? 1.3f : 1f;
            Hp = Mathf.Max(0f, Hp - damage * mul);
            Poise -= poiseDamage * (comboStep >= 2 ? 1.3f : 1f);
            SetFace(headHurt);
            HurtFaceCount++;
            if (Hp > 0f) OnHurt?.Invoke(this);
            faceRestoreAt = Time.time + 0.38f;

            if (Hp <= 0f) { GoDown(); return true; }

            if (!Phase2 && Hp <= maxHp * 0.5f)
            {
                if (State == BossState.SlamLeap
                    || State == BossState.Entrance)
                    phasePending = true;
                else { EnterPhase2(); return true; }
            }

            bool canStagger = State == BossState.Chase
                || State == BossState.WindupSonic
                || State == BossState.WindupSlam
                || State == BossState.Recover;
            if (Poise <= 0f && canStagger)
            {
                Poise = 0f;
                StaggerCount++;
                ShowBellWarn(false);
                ShowRedBadge(false);
                sonicWarn.enabled = false;
                HideGroundTell();
                animator?.SetTrigger("Hurt");
                SetState(BossState.Stagger, 1.6f);
                OnStaggered?.Invoke(this);
                Debug.Log("[Boss] poise broken - staggered");
                return true;
            }
            // light knockback only outside committed moves
            if (State == BossState.Chase || State == BossState.Recover)
                rb.linearVelocity = new Vector2(
                    fromDir * (attackerHeavy ? 1.6f : 0.7f),
                    rb.linearVelocity.y);
            return true;
        }

        void GoDown()
        {
            HideGroundTell();
            ShowBellWarn(false);
            ShowRedBadge(false);
            sonicWarn.enabled = false;
            SetFace(headDown);
            faceRestoreAt = -1f;
            animator?.SetBool("IsRunning", false);
            animator?.SetBool("Down", true);
            rb.linearVelocity = Vector2.zero;
            SetState(BossState.Down);
            OnDefeated?.Invoke(this);
            Debug.Log("[Boss] He Shangsheng down");
        }

        /// Test / respawn reset.
        public void ReviveForTest(float hp)
        {
            Hp = hp;
            Poise = poiseMax;
            Phase2 = hp <= maxHp * 0.5f;
            phasePending = false;
            SetFace(headSmug);
            animator?.SetBool("Down", false);
            rb.simulated = true;
            attackCd = 0.8f;
            SetState(BossState.Chase);
        }

        // ---------- tells / rings (icons + ground shapes, no text) --
        void ShowBellWarn(bool on)
        {
            if (bellWarn == null) return;
            bellWarn.enabled = on;
            if (on) bellWarn.color = Color.white;
        }

        void ShowRedBadge(bool on)
        {
            if (badgeWarn == null) return;
            if (on && !badgeWarn.enabled)
                TelegraphShownFrame = Time.frameCount;
            if (!on && badgeWarn.enabled)
                TelegraphHiddenFrame = Time.frameCount;
            badgeWarn.enabled = on;
            if (on) badgeWarn.color = Color.white;
        }

        void FlashWarn(SpriteRenderer sr)
        {
            if (sr == null || !sr.enabled) return;
            float a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 14f));
            sr.color = new Color(1f, 1f, 1f, a);
        }

        void ShowGroundTell(Vector3 at)
        {
            if (groundTell == null) return;
            groundTell.transform.position =
                new Vector3(at.x, 0.16f, 0f);
            // slam hits |dx| < 1.7: tell diameter is exactly 3.4
            GroundTellWidth = 3.4f;
            groundTell.transform.localScale =
                new Vector3(GroundTellWidth, 0.85f, 1f);
            groundTell.SetActive(true);
        }

        void HideGroundTell()
        {
            if (groundTell != null) groundTell.SetActive(false);
        }

        void SpawnRing(float speed, float maxRadius, bool harmless,
                       float delay = 0f)
        {
            Ring slot = null;
            foreach (var r in rings)
                if (!r.go.activeSelf) { slot = r; break; }
            if (slot == null) slot = rings[0];  // cap: reuse oldest
            slot.go.transform.position =
                new Vector3(transform.position.x, 0.2f, 0f);
            slot.sr.color = new Color(1f, 0.72f, 0.25f, 0.9f);
            slot.radius = -speed * delay;
            slot.speed = speed;
            slot.maxRadius = maxRadius;
            slot.harmless = harmless;
            slot.hitDone = harmless;
            slot.go.SetActive(true);
        }

        void TickRings(float dt)
        {
            foreach (var r in rings)
            {
                if (!r.go.activeSelf) continue;
                float prevRadius = r.radius;
                r.radius += r.speed * dt;
                if (r.radius < 0f) { r.sr.enabled = false; continue; }
                r.sr.enabled = true;
                float rad = Mathf.Max(r.radius, 0.05f);
                r.go.transform.localScale = new Vector3(
                    rad * 2f, 0.4f + rad * 0.22f, 1f);
                var c = r.sr.color;
                c.a = 0.9f * (1f - rad / r.maxRadius) + 0.15f;
                r.sr.color = c;
                // grounded hero caught by the expanding ring front;
                // jumping / dashing through it is the answer.
                // Swept test over this frame's radius interval:
                // a plain |dx|-radius band is jumped clean over
                // whenever one frame lasts >~0.15s (low-end phone,
                // screenshot stall), and the ring then never hits.
                if (!r.hitDone && target != null)
                {
                    float dx = target.position.x - r.go.transform.position.x;
                    float dist = Mathf.Abs(dx);
                    if (dist >= prevRadius - 0.38f
                        && dist <= rad + 0.38f
                        && target.position.y < 0.6f)
                    {
                        r.hitDone = true;
                        target.GetComponent<HeroHealth2D>()
                              ?.TakeHit(sonicDamage, dx >= 0f ? 1 : -1, 1.1f);
                    }
                }
                if (r.radius >= r.maxRadius)
                    r.go.SetActive(false);   // back to pool
            }
        }

        static Sprite ellipseSprite;
        static Sprite EllipseSprite()
        {
            if (ellipseSprite != null) return ellipseSprite;
            const int W = 256, H = 256;
            var tex = new Texture2D(W, H);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float nx = (x - W / 2f) / (W / 2f);
                float ny = (y - H / 2f) / (H / 2f);
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                tex.SetPixel(x, y,
                    d > 1f ? Color.clear
                    : d > 0.86f ? Color.white
                    : new Color(1f, 1f, 1f, 0.22f));
            }
            tex.Apply();
            ellipseSprite = Sprite.Create(tex, new Rect(0, 0, W, H),
                                          new Vector2(0.5f, 0.5f), 256f);
            return ellipseSprite;
        }

        void SetFace(Sprite face)
        {
            if (headRenderer != null && face != null)
                headRenderer.sprite = face;
        }

        void ApplyFacing()
        {
            if (visual == null) return;
            var s = visual.localScale;
            s.x = Mathf.Abs(s.x) * dir;
            visual.localScale = s;
        }

        void StopX()
        {
            if (rb.simulated)
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            animator?.SetBool("IsRunning", false);
        }

        // ---------- boss bar: bell icon + bar + poise pips, no words -
        static Texture2D whiteTex;
        void OnGUI()
        {
            if (!IsActive || IsDown) return;
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1);
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply();
            }
            float k = Screen.width / 1280f;
            float w = 540f * k, h = 20f * k;
            float x = (Screen.width - w) / 2f, y = 26f * k;
            // bell icon left of the bar
            if (telegraphBell != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(x - 58f * k, y - 14f * k,
                                         48f * k, 48f * k),
                                telegraphBell.texture);
            }
            GUI.color = new Color(0.08f, 0.07f, 0.12f, 0.85f);
            GUI.DrawTexture(new Rect(x - 4f * k, y - 4f * k,
                                     w + 8f * k, h + 8f * k), whiteTex);
            GUI.color = new Color(0.35f, 0.12f, 0.1f, 1f);
            GUI.DrawTexture(new Rect(x, y, w, h), whiteTex);
            GUI.color = Phase2 ? new Color(1f, 0.35f, 0.2f)
                               : new Color(1f, 0.72f, 0.25f);
            GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(Hp / maxHp), h),
                            whiteTex);
            // half-HP phase tick
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x + w / 2f - 1.5f * k, y - 3f * k,
                                     3f * k, h + 6f * k), whiteTex);
            // poise pips under the bar
            float pipW = (w / 5f) - 6f * k;
            for (int i = 0; i < 5; i++)
            {
                bool lit = Poise / poiseMax > i / 5f;
                GUI.color = lit ? new Color(0.55f, 0.85f, 1f, 0.95f)
                                : new Color(0.25f, 0.25f, 0.3f, 0.7f);
                GUI.DrawTexture(new Rect(x + i * (w / 5f), y + h + 8f * k,
                                         pipW, 7f * k), whiteTex);
            }
            GUI.color = Color.white;
        }
    }
}
