using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Attack execution per villager kind (Npc2D owns movement/defence):
    /// - Guard:    shield-bash range, faster while enraged.
    /// - Dancer:   fan sweep hits BOTH sides + drum-beat aura that
    ///             speeds up nearby allies (kill her first).
    /// - Delivery: keeps his distance and throws meal boxes in an arc;
    ///             only swings weakly when cornered.
    /// - Cleaner:  long-telegraph broom arc, big push + dust cloud.
    /// Every attack has a windup tell (anim) before contact.
    /// Catalog (IsNew) kinds instead read stats from
    /// EnemyCatalog2D and dispatch the strike to
    /// EnemyMechanic2D; the six kinds above never change.
    [RequireComponent(typeof(Npc2D))]
    public class VillagerAttack2D : MonoBehaviour
    {
        public Transform target;       // active hero, set by bootstrap

        // counters for the scripted slice test / tuning telemetry
        public static int ProjectilesThrown;
        public static int AuraPulses;
        public static int PushesLanded;
        public static int SweepsLanded;
        public static int HoeChopsLanded;
        public static int LanternSweepsLanded;
        public static int MechanicStrikes;   // catalog strikes dispatched
        public static int ZonesSpawned;      // zones from those strikes
        /// Attack token (planning book): at most 2 catalog/new
        /// enemies wind up at once; ForceTelegraph bypasses it.
        public const int MaxCatalogWindups = 2;
        static int catalogWindups;
        public static int CatalogWindupsActive => catalogWindups;
        // village audio interface: worker 2 village SFX not out
        // yet, bootstrap hooks these and can swap clips later
        // without touching attack code.
        public event System.Action<VillagerAttack2D> OnWindup;
        public event System.Action<VillagerAttack2D> OnStrike;
        public event System.Action<VillagerAttack2D> OnStrikeHit;

        Npc2D npc;
        float cd, strikeAt = -1f, auraCd = 1.2f;
        int groundWarnHandle = -1;
        // Q01/Q02 telegraph bookkeeping for tests + tuning
        public bool IsWindingUp => strikeAt > 0f;
        public float WindupRemaining =>
            strikeAt > 0f ? Mathf.Max(0f, strikeAt - Time.time) : 0f;
        /// Parry/dodge assist: the incoming hero cancels the swing.
        /// Scripted-test / tutorial hook: start a telegraph now.
        public void ForceTelegraph(TelegraphKind kind, float seconds)
        {
            if (npc == null) npc = GetComponent<Npc2D>();
            ReleaseToken();   // scripted telegraphs bypass the cap
            TelegraphKindCurrent = kind;
            WindupDuration = seconds;
            strikeAt = Time.time + seconds;
            npc?.ShowTelegraph(true, kind);
            if (kind == TelegraphKind.Red) npc?.SetHyperArmour(seconds);
        }
        public void CancelAttack()
        {
            ReleaseToken();
            strikeAt = -1f;
            if (npc != null) { npc.SetWarnFace(false); npc.ShowTelegraph(false); }
            VfxPlayer2D.Instance?.HideGroundWarn(groundWarnHandle);
            groundWarnHandle = -1;
            TelegraphKindCurrent = TelegraphKind.None;
        }
        public TelegraphKind TelegraphKindCurrent { get; private set; }
        public float WindupDuration { get; private set; }
        public int WindupStartedFrame { get; private set; } = -1;
        public int StrikeFrame { get; private set; } = -1;
        public float StrikeReach =>
            !useCatalog && npc != null
            && npc.kind == VillagerKind.Delivery && !isThrow
                ? 1.6f : range + 0.35f;
        public float GroundWarnWidth { get; private set; }

        /// Yellow = interruptible, Red = hyper-armour (see Npc2D).
        TelegraphKind KindForMove() => useCatalog
            ? catalogDef.Telegraph
            : npc.kind switch
        {
            VillagerKind.Cleaner => TelegraphKind.Red,
            VillagerKind.HoeFarmer => TelegraphKind.Red,
            VillagerKind.Guard when npc.Enraged => TelegraphKind.Red,
            _ => TelegraphKind.Yellow,
        };
        float damage, range, cooldown, windup, knockMul, recover;
        bool bothSides, isThrow;

        // catalog dispatch state (IsNew kinds only)
        EnemyDef catalogDef;
        MechanicSpec catalogSpec;
        bool useCatalog, holdsToken;
        public bool UsesCatalogMechanic => useCatalog;
        public string CatalogEnemyId => useCatalog ? catalogDef.Id : null;
        public string CatalogMechanic =>
            useCatalog ? catalogDef.Mechanic : null;

        /// Resolve npc.enemyId against the catalog. Called in
        /// Awake; the builder may also set enemyId after
        /// activation and call this before combat starts.
        /// Only IsNew kinds switch to catalog stats/mechanics -
        /// an original-six id (or none) keeps hardcoded behaviour.
        public bool RefreshCatalog()
        {
            if (npc == null) npc = GetComponent<Npc2D>();
            useCatalog = npc != null
                && EnemyCatalog2D.TryGet(npc.enemyId, out catalogDef)
                && catalogDef.IsNew
                && EnemyMechanic2D.TryGetSpec(catalogDef.Mechanic,
                                              out catalogSpec);
            if (!useCatalog) return false;
            damage = catalogDef.Damage; range = catalogDef.Range;
            cooldown = catalogDef.Cooldown; windup = catalogDef.Windup;
            knockMul = catalogSpec.Knock; bothSides = catalogSpec.BothSides;
            recover = 0f; isThrow = false;
            if (catalogSpec.Pattern == MechanicPattern.FrontBlock)
                npc.SetFrontBlock(true);
            return true;
        }

        bool TryAcquireToken()
        {
            if (holdsToken) return true;
            if (catalogWindups >= MaxCatalogWindups) return false;
            catalogWindups++; holdsToken = true; return true;
        }
        void ReleaseToken()
        {
            if (!holdsToken) return;
            holdsToken = false;
            catalogWindups = Mathf.Max(0, catalogWindups - 1);
        }
        void OnDisable()
        {
            // a disabled attacker must not hold a token or strike
            // the frame it comes back
            ReleaseToken();
            if (strikeAt > 0f && npc != null && gameObject.scene.isLoaded)
                CancelWindup(false);
            strikeAt = -1f;
        }

        void Awake()
        {
            npc = GetComponent<Npc2D>();
            // same-frame interrupt feedback: the hit that stuns /
            // breaks / downs a yellow windup cuts its warning
            // sound and plays the interrupt sting right there,
            // not a frame later in Update
            npc.OnHitLanded += (_, __) => CheckInterrupted();
            npc.OnShieldBroken += _ => CheckInterrupted();
            npc.OnDownEvent += _ => CheckInterrupted();
            if (RefreshCatalog()) { /* stats from the catalog */ }
            else switch (npc.kind)
            {
                case VillagerKind.Dancer:
                    damage = 8f; range = 2.05f; cooldown = 1.9f;
                    windup = 0.5f; knockMul = 1.1f; bothSides = true; break;
                case VillagerKind.Delivery:
                    damage = 7f; range = 7.5f; cooldown = 2.3f;
                    windup = 0.45f; knockMul = 0.9f; break;
                case VillagerKind.Cleaner:
                    damage = 10f; range = 2.35f; cooldown = 2.4f;
                    windup = 0.55f; knockMul = 2.3f; break;
                case VillagerKind.HoeFarmer:
                    // slow heavy chop: 0.7s raise, hoe sticks in
                    // the ground 0.6s = punish window (manifest)
                    damage = 14f; range = 2.15f; cooldown = 2.6f;
                    windup = 0.7f; knockMul = 1.6f; recover = 0.6f; break;
                case VillagerKind.LanternPatrol:
                    // 0.5s raise, low lantern sweep: jump over it,
                    // 0.5s recoil (manifest)
                    damage = 9f; range = 2.0f; cooldown = 2.0f;
                    windup = 0.5f; knockMul = 1.2f; recover = 0.5f; break;
                default: // Guard
                    damage = 9f; range = 1.45f; cooldown = 1.5f;
                    windup = 0.38f; knockMul = 1.2f; break;
            }
            if (!useCatalog && npc.kind == VillagerKind.Delivery)
                for (int i = 0; i < 3; i++)   // pooled, zero combat Instantiate
                {
                    var go = new GameObject("MealBox_" + i);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = MealBoxSprite();
                    sr.sortingOrder = 65;
                    var proj = go.AddComponent<VillagerProjectile2D>();
                    proj.damage = damage;
                    go.SetActive(false);
                    mealBoxes.Add(proj);
                }
        }
        readonly System.Collections.Generic.List<VillagerProjectile2D>
            mealBoxes = new System.Collections.Generic.List<VillagerProjectile2D>();
        public int MealBoxPoolSize => mealBoxes.Count;

        // npc is null until first activation (village enemies start
        // dormant behind the gate)
        public bool IsDown => npc != null && npc.IsDown;

        void Update()
        {
            if (npc.IsDown || target == null || !npc.CanAttack)
            {
                if (strikeAt > 0f)
                    // interrupted (or target lost in test staging):
                    // every tell hides together; the sting only
                    // for a real interrupt, not a lost target
                    CancelWindup(npc.IsDown || !npc.CanAttack);
                strikeAt = -1f; return;
            }
            float dt = Time.deltaTime;
            cd -= dt;
            float dx = target.position.x - transform.position.x;
            float adx = Mathf.Abs(dx);
            float dy = Mathf.Abs(target.position.y - transform.position.y);

            if (!useCatalog && npc.kind == VillagerKind.Dancer)
                TickAura(dt, adx);

            if (cd <= 0f && strikeAt < 0f && dy < 2.2f)
            {
                bool start = false;
                isThrow = false;
                if (useCatalog)
                    start = EnemyMechanic2D.CanTrigger(catalogSpec,
                        catalogDef, npc, dx, adx, dy);
                else if (npc.kind == VillagerKind.Delivery)
                {
                    if (adx > 2.4f && adx <= range && dy < 2.5f)
                    { start = true; isThrow = true; }
                    else if (adx <= 1.25f && dy < 1.2f)
                    { start = true; }   // cornered: weak swing
                }
                else if (adx <= range && dy < 1.3f
                         && (bothSides || Mathf.Sign(dx) == npc.FacingDir || adx < 0.6f))
                    start = true;

                if (start && useCatalog && !TryAcquireToken())
                {
                    start = false;   // token cap: retry shortly
                    cd = Mathf.Max(cd, 0.12f);
                }
                if (start)
                {
                    // Q01/Q02: badge + kind icon + ground edge +
                    // warn sfx + windup pose all appear THIS frame;
                    // everything hides on the strike frame below.
                    float effWindup = Mathf.Max(0.35f,
                        windup * (npc.Enraged ? 0.65f : 1f));
                    WindupDuration = effWindup;
                    WindupStartedFrame = Time.frameCount;
                    var tKind = KindForMove();
                    TelegraphKindCurrent = tKind;
                    bool red = tKind == TelegraphKind.Red;
                    npc.ShowTelegraph(true, tKind);
                    if (red) npc.SetHyperArmour(effWindup);
                    if (useCatalog)
                    {
                        // plant feet for the cast/throw; red kinds
                        // get the warn face, all get the generic
                        // telegraph sfx (never stacked with kind sfx)
                        if (red) npc.SetWarnFace(true);
                        npc.LockMovement(effWindup);
                        SfxPlayer2D.Instance?.PlayTelegraph(this, red,
                            (SfxKind?)null);
                    }
                    else if (npc.kind == VillagerKind.HoeFarmer
                        || npc.kind == VillagerKind.LanternPatrol)
                    {
                        npc.SetWarnFace(true);
                        npc.LockMovement(effWindup + recover);
                    }
                    else
                        // dedicated street warning same frame as
                        // badge/ground edge; dancer fan / delivery
                        // horn ride as half-volume character layer.
                        // Hoe/lantern keep their own telegraph sfx
                        // (VillageEnemyAudio2D) - never stacked.
                        SfxPlayer2D.Instance?.PlayTelegraph(this, red,
                            npc.kind == VillagerKind.Dancer
                                ? SfxKind.DancerFanFlash
                            : npc.kind == VillagerKind.Delivery
                                ? SfxKind.DeliveryHornWarn
                            : (SfxKind?)null);
                    // ground edge = real strike reach (both-sides
                    // dancer spans both ways; others span from the
                    // 0.6u behind-hit allowance to full reach)
                    float warnWidth = -1f, warnCentre = 0f;
                    if (useCatalog)
                        EnemyMechanic2D.GroundWarn(catalogSpec,
                            catalogDef, npc, out warnWidth, out warnCentre);
                    if (!isThrow && VfxPlayer2D.Instance != null
                        && warnWidth != 0f)
                    {
                        float reach = StrikeReach;
                        float width = useCatalog ? warnWidth
                            : bothSides ? reach * 2f : reach + 0.6f;
                        float centre = useCatalog ? warnCentre
                            : bothSides ? 0f
                            : npc.FacingDir * (reach - 0.6f) * 0.5f;
                        GroundWarnWidth = width;
                        groundWarnHandle = VfxPlayer2D.Instance
                            .PlayGroundWarn(transform.position
                                + new Vector3(centre, 0.12f, 0f),
                                width, red);
                    }
                    // kind tells from the authored asset set
                    if (!useCatalog && VfxPlayer2D.Instance != null)
                    {
                        var head = transform.position
                            + new Vector3(npc.FacingDir * 0.55f, 1.85f, 0f);
                        if (npc.kind == VillagerKind.Dancer)
                            VfxPlayer2D.Instance.PlayTimed(
                                VfxKind.FanFlash, head, effWindup,
                                npc.FacingDir < 0);
                        else if (npc.kind == VillagerKind.Delivery)
                            VfxPlayer2D.Instance.PlayTimed(
                                VfxKind.HornWarn, head, effWindup,
                                npc.FacingDir < 0);
                    }
                    OnWindup?.Invoke(this);
                    float mul = (npc.Buffed ? 0.7f : 1f)
                                * (npc.Enraged ? 0.55f : 1f);
                    cd = cooldown * mul;
                    strikeAt = Time.time + effWindup;
                    npc.PlayAttack();   // windup pose, same frame
                }
            }

            if (strikeAt > 0f && Time.time >= strikeAt)
            {
                strikeAt = -1f;
                StrikeFrame = Time.frameCount;
                npc.SetWarnFace(false);
                npc.ShowTelegraph(false);   // hides on strike frame
                VfxPlayer2D.Instance?.HideGroundWarn(groundWarnHandle);
                groundWarnHandle = -1;
                TelegraphKindCurrent = TelegraphKind.None;
                ReleaseToken();   // windup over, token frees
                if (useCatalog)
                {
                    MechanicStrikes++;
                    ZonesSpawned += EnemyMechanic2D.Strike(
                        npc, catalogDef, target);
                }
                else if (isThrow) ThrowMealBox();
                else StrikeMelee();
                OnStrike?.Invoke(this);
            }
        }

        // A hit just landed: if it stunned / shield-broke /
        // downed us mid-yellow-windup, the strike is interrupted
        // this frame. Red hyper-armour hits do not cancel (only
        // a poise break does, and red never gets the sting).
        void CheckInterrupted()
        {
            if (strikeAt <= 0f) return;
            if (!npc.IsDown && npc.CanAttack) return;
            CancelWindup(true);
            strikeAt = -1f;
        }

        void CancelWindup(bool interrupted)
        {
            ReleaseToken();
            bool yellow = TelegraphKindCurrent
                          == TelegraphKind.Yellow;
            npc.SetWarnFace(false); npc.ShowTelegraph(false);
            VfxPlayer2D.Instance?.HideGroundWarn(groundWarnHandle);
            groundWarnHandle = -1;
            TelegraphKindCurrent = TelegraphKind.None;
            if (interrupted && yellow)
                SfxPlayer2D.Instance?.InterruptTelegraph(this);
        }

        void StrikeMelee()
        {
            float dx = target.position.x - transform.position.x;
            float adx = Mathf.Abs(dx);
            float dy = Mathf.Abs(target.position.y - transform.position.y);
            float reach = npc.kind == VillagerKind.Delivery ? 1.6f : range + 0.35f;
            if (npc.kind == VillagerKind.HoeFarmer)
            {
                // hoe bites the ground: crack + dust + heavy swing
                VfxPlayer2D.Instance?.Play(VfxKind.SlamCrack,
                    transform.position + new Vector3(
                        npc.FacingDir * 1.55f, 0.06f, 0f));
                VfxPlayer2D.Instance?.Play(VfxKind.DustLand,
                    transform.position + new Vector3(
                        npc.FacingDir * 1.55f, 0.25f, 0f),
                    npc.FacingDir < 0, 1.2f);
                SfxPlayer2D.Instance?.Play(SfxKind.SwingHeavy);
            }
            if (npc.kind == VillagerKind.LanternPatrol)
                SfxPlayer2D.Instance?.Play(SfxKind.SwingLight);
            if (npc.kind == VillagerKind.Cleaner)
            {
                SpawnDust();
                VfxPlayer2D.Instance?.Play(VfxKind.DustLand,
                    transform.position + new Vector3(
                        npc.FacingDir * 1.6f, 0.25f, 0f),
                    npc.FacingDir < 0, 1.3f);
                SfxPlayer2D.Instance?.Play(SfxKind.SwingHeavy);
            }
            if (adx > reach || dy >= 1.4f) return;
            // lantern sweep is low: a jump clears it
            if (npc.kind == VillagerKind.LanternPatrol
                && target.position.y - transform.position.y > 0.85f)
                return;
            if (!bothSides && adx >= 0.6f && Mathf.Sign(dx) != npc.FacingDir)
                return;
            var health = target.GetComponent<HeroHealth2D>();
            if (health == null) return;
            float dmg = npc.kind == VillagerKind.Delivery ? 6f : damage;
            if (health.TakeHit(dmg, dx >= 0f ? 1 : -1, knockMul))
            {
                OnStrikeHit?.Invoke(this);
                if (npc.kind == VillagerKind.Cleaner) PushesLanded++;
                if (npc.kind == VillagerKind.Dancer) SweepsLanded++;
                if (npc.kind == VillagerKind.HoeFarmer) HoeChopsLanded++;
                if (npc.kind == VillagerKind.LanternPatrol)
                    LanternSweepsLanded++;
            }
        }

        void ThrowMealBox()
        {
            VillagerProjectile2D proj = null;
            foreach (var b in mealBoxes)
                if (!b.gameObject.activeSelf) { proj = b; break; }
            if (proj == null && mealBoxes.Count > 0)
                proj = mealBoxes[0];   // cap: reuse, never grow
            if (proj == null) return;
            var go = proj.gameObject;
            go.transform.position = transform.position
                + new Vector3(npc.FacingDir * 0.5f, 1.5f, 0f);
            go.transform.rotation = Quaternion.identity;
            proj.target = target;
            proj.damage = damage;
            proj.life = 3f;
            // ballistic arc onto the hero's current spot: dodgeable
            Vector2 from = go.transform.position;
            Vector2 to = (Vector2)target.position + new Vector2(0f, 0.9f);
            float flight = Mathf.Clamp(Mathf.Abs(to.x - from.x) / 6.5f, 0.45f, 1.1f);
            proj.velocity = new Vector2(
                (to.x - from.x) / flight,
                (to.y - from.y) / flight + 0.5f * VillagerProjectile2D.Gravity * flight);
            go.SetActive(true);
            ProjectilesThrown++;
            // brake smoke + sweat as he skids to a stop to throw
            VfxPlayer2D.Instance?.Play(VfxKind.BrakeSmoke,
                transform.position + new Vector3(
                    -npc.FacingDir * 0.5f, 0.35f, 0f),
                npc.FacingDir < 0);
            VfxPlayer2D.Instance?.Play(VfxKind.SweatDrop,
                transform.position + new Vector3(
                    -npc.FacingDir * 0.45f, 1.95f, 0f),
                npc.FacingDir < 0);
            SfxPlayer2D.Instance?.Play(SfxKind.SwingLight);
            // brake sweat-drop: "hit him now" cue, same frame as
            // the SweatDrop icon (never during the windup)
            SfxPlayer2D.Instance?.Play(SfxKind.DeliverySweatDrop);
        }

        void TickAura(float dt, float heroDist)
        {
            auraCd -= dt;
            if (auraCd > 0f || heroDist > 6.5f) return;
            auraCd = 4.5f;
            int buffed = 0;
            foreach (var ally in FindObjectsByType<Npc2D>(FindObjectsSortMode.None))
            {
                if (ally == npc || ally.IsDown) continue;
                if (Mathf.Abs(ally.transform.position.x - transform.position.x) <= 5.5f)
                { ally.ApplyBuff(3.2f); buffed++; }
            }
            if (buffed > 0)
            {
                AuraPulses++;
                npc.PlayAttack();   // dance spin = aura tell
                // authored sound ring: dashed edge = 5.5u buff
                // radius (11u wide), ground ellipse squash 0.55;
                // body wave marks the beat, offset half a phase
                VfxPlayer2D.Instance?.PlaySized(VfxKind.DancerRing,
                    transform.position + Vector3.up * 0.15f,
                    11f / 0.93f, 0.9f, 0.55f);
                VfxPlayer2D.Instance?.Play(VfxKind.DancerWave,
                    transform.position + Vector3.up * 1.05f);
                Debug.Log($"[Slice] dancer aura buffed {buffed} allies");
            }
        }

        void SpawnDust()
        {
            // pooled dust flipbooks along the sweep (was 4 runtime
            // Instantiate/Destroy puffs per sweep)
            for (int i = 0; i < 3; i++)
                VfxPlayer2D.Instance?.Play(VfxKind.DustLand,
                    transform.position + new Vector3(
                        npc.FacingDir * (0.9f + i * 0.8f), 0.3f, 0f),
                    npc.FacingDir < 0, 1.1f);
        }

        static Sprite mealBoxSprite;
        static Sprite MealBoxSprite()
        {
            if (mealBoxSprite != null) return mealBoxSprite;
            var tex = new Texture2D(32, 32);
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                Color c = Color.clear;
                if (x >= 4 && x < 28 && y >= 4 && y < 20)
                    c = new Color(0.95f, 0.5f, 0.12f);          // orange box
                if (x >= 2 && x < 30 && y >= 20 && y < 26)
                    c = new Color(0.97f, 0.96f, 0.93f);         // white lid
                if (x >= 12 && x < 20 && y >= 26 && y < 30)
                    c = new Color(0.2f, 0.2f, 0.22f);           // handle
                if (x >= 13 && x < 19 && y >= 8 && y < 16)
                    c = new Color(0.98f, 0.85f, 0.3f);          // label
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            mealBoxSprite = Sprite.Create(tex, new Rect(0, 0, 32, 32),
                new Vector2(0.5f, 0.5f), 64f);
            return mealBoxSprite;
        }
    }

    /// Thrown meal box: manual ballistic flight, spins, splashes on
    /// the ground. Hits only the hero it was thrown at.
    public class VillagerProjectile2D : MonoBehaviour
    {
        public const float Gravity = 14f;
        public Transform target;
        public float damage = 7f;
        public Vector2 velocity;
        public float life = 3f;

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            velocity.y -= Gravity * dt;
            transform.position += (Vector3)(velocity * dt);
            transform.Rotate(0f, 0f, -540f * dt * Mathf.Sign(velocity.x));
            if (target != null)
            {
                Vector2 c = (Vector2)target.position + new Vector2(0f, 0.9f);
                if (Vector2.Distance(transform.position, c) < 0.6f)
                {
                    var health = target.GetComponent<HeroHealth2D>();
                    health?.TakeHit(damage, velocity.x >= 0f ? 1 : -1, 0.9f);
                    gameObject.SetActive(false);   // back to pool
                    return;
                }
            }
            if (transform.position.y < 0.12f || life <= 0f)
                gameObject.SetActive(false);   // back to pool
        }
    }
}
