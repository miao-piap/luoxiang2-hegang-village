using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Strike patterns for catalog (IsNew) enemies. One pattern is
    /// an execution shape; what makes two mechanics genuinely
    /// different is the spec row (count / speed / spread / zone /
    /// slow / push / ally effect), not a per-kind code branch.
    public enum MechanicPattern
    {
        Melee,          // facing swing (+ optional ring / front zone)
        Beam,           // instant facing beam (scan)
        ProjectileArc,  // ballistic throw(s) onto the hero's spot
        FanProjectiles, // spread of fast, flat projectiles
        GroundZone,     // pooled ground zone(s) that tick
        ConePush,       // facing cone: damage + shove (+ ally fx)
        LeapPounce,     // jump onto / over the hero, landing blast
        AuraBuff,       // buff (and maybe heal) nearby allies
        HealShield,     // heal + poise-shield nearby allies
        SummonDecoy,    // decoy visuals (+ ally fx / retreat)
        ShockwaveRing,  // both-sides ground ring, jump clears it
        OrbitStrike,    // projectiles orbit the attacker, then launch
        FrontBlock,     // melee bash + enter front-block stance
    }

    public enum ZonePlacement { Hero, Front, FrontFan, Between }

    /// One mechanic's tuning row. Defaults are inert; each table
    /// entry only sets what makes it distinct.
    public class MechanicSpec
    {
        public MechanicPattern Pattern;
        public int Count = 1;            // projectiles / zones / decoys
        public float Speed = 7f;         // projectile speed
        public float SpreadDeg;          // fan spread / target offsets
        public float GravityMul = 1f;
        public float Knock = 1f;
        public bool BothSides;
        public float HeightTol = 1.4f;   // trigger + strike height band
        public float Radius;             // zone/blast/ring radius (0 = def.Range)
        public float ZoneSec;            // zone lifetime
        public float ZoneTickDmg = -1f;  // per tick (-1 = 35% of def.Damage)
        public ZonePlacement Zones = ZonePlacement.Hero;
        public float RingRadius;         // extra ground ring on melee
        public float FrontZoneRadius;    // lingering zone in front on strike
        public float FrontZoneSec;
        public float LandBlastRadius;    // projectile landing blast
        public float LandZoneSec;        // projectile landing zone (Radius wide)
        public int Bounce;               // projectile ground bounces
        public float SlowMul = 1f;       // hero slow on hit / in zone
        public float SlowSec;
        public float Push;               // hero shove velocity on hit
        public float AllyBuffSec;
        public float AllyHeal;
        public float AllyShield;
        public float AllyRadius = 5.5f;
        public bool IncludeSelf;
        public int DecoyCount;
        public float Retreat;            // attacker hops back this far
        public float LeapOver;           // >0: land this far past the hero
        public float ProjScale = 1f;
        public Color Tint = Color.white;
    }

    /// Catalog-driven enemy mechanics: the 25 IsNew kinds dispatch
    /// through the table below. VillagerAttack2D owns windup /
    /// telegraph / cooldown / attack tokens and calls Strike() on
    /// the strike frame; this class owns execution only.
    /// Projectiles, zones and decoy/beam visuals are pooled and
    /// capped (no per-strike Instantiate once warm), ticked by a
    /// lazily created runner. The original six villager kinds
    /// never enter here.
    public static class EnemyMechanic2D
    {
        // counters for scripted tests / tuning telemetry
        public static int ProjectilesSpawned;
        public static int ZonesSpawned;
        public static int DecoysSpawned;
        public static int AlliesBuffed;
        public static int AlliesHealed;
        public static int HeroSlowsApplied;

        const float Gravity = 14f;       // matches VillagerProjectile2D
        const int MaxProjectiles = 48;
        const int MaxZones = 24;
        const int MaxVisuals = 32;

        static Color C(float r, float g, float b) => new Color(r, g, b);

        /// Mechanic string (EnemyCatalog2D) -> spec. Every IsNew
        /// mechanic must have exactly one row (ValidateCoverage).
        public static readonly Dictionary<string, MechanicSpec> Specs =
            new Dictionary<string, MechanicSpec>
        {
            // chapter 1: street
            ["scan_beam_stun"] = new MechanicSpec { Pattern = MechanicPattern.Beam, HeightTol = 1.6f, SlowMul = 0.12f, SlowSec = 0.9f, Knock = 0.3f, Tint = C(0.4f, 0.9f, 1f) },
            ["whistle_stop_zone"] = new MechanicSpec { Pattern = MechanicPattern.GroundZone, Radius = 1.7f, ZoneSec = 2.6f, ZoneTickDmg = 0f, SlowMul = 0.25f, SlowSec = 0.35f, Tint = C(1f, 0.85f, 0.3f) },
            ["dumbbell_throw_buff"] = new MechanicSpec { Pattern = MechanicPattern.ProjectileArc, Speed = 5.2f, Knock = 1.7f, ProjScale = 1.3f, AllyBuffSec = 3f, IncludeSelf = true, Tint = C(0.35f, 0.35f, 0.4f) },
            ["skewer_fan_projectiles"] = new MechanicSpec { Pattern = MechanicPattern.FanProjectiles, Count = 5, Speed = 10.5f, SpreadDeg = 36f, GravityMul = 0.25f, Knock = 0.6f, ProjScale = 0.55f, Tint = C(0.95f, 0.6f, 0.25f) },
            ["megaphone_cone_summon"] = new MechanicSpec { Pattern = MechanicPattern.ConePush, HeightTol = 1.7f, Push = 3.2f, Knock = 0.8f, AllyBuffSec = 2.6f, DecoyCount = 1, Tint = C(1f, 0.45f, 0.35f) },
            ["spark_trap_wrench"] = new MechanicSpec { Pattern = MechanicPattern.Melee, Knock = 1.1f, FrontZoneRadius = 1.1f, FrontZoneSec = 2.2f, SlowMul = 0.35f, SlowSec = 0.4f, Tint = C(1f, 0.8f, 0.25f) },
            // chapter 2: alley / rooftop
            ["live_wire_trap"] = new MechanicSpec { Pattern = MechanicPattern.GroundZone, Count = 2, Zones = ZonePlacement.Between, Radius = 1.15f, ZoneSec = 3f, SlowMul = 0.15f, SlowSec = 0.45f, Tint = C(0.45f, 0.75f, 1f) },
            ["rooftop_leap_pounce"] = new MechanicSpec { Pattern = MechanicPattern.LeapPounce, Radius = 1.25f, SlowMul = 0.2f, SlowSec = 0.7f, Knock = 1.4f, Tint = C(0.85f, 0.5f, 0.3f) },
            ["ember_zone_fan"] = new MechanicSpec { Pattern = MechanicPattern.GroundZone, Count = 3, Zones = ZonePlacement.FrontFan, Radius = 1.05f, ZoneSec = 2.8f, Tint = C(1f, 0.42f, 0.15f) },
            ["bouncing_parcel"] = new MechanicSpec { Pattern = MechanicPattern.ProjectileArc, Speed = 6f, Bounce = 2, LandBlastRadius = 1f, ProjScale = 1.15f, Tint = C(0.8f, 0.62f, 0.4f) },
            ["fan_gust_push"] = new MechanicSpec { Pattern = MechanicPattern.ConePush, HeightTol = 1.9f, Push = 7.5f, Knock = 0.4f, SlowMul = 0.6f, SlowSec = 0.5f, Tint = C(0.75f, 0.95f, 1f) },
            ["pigeon_flock_dive"] = new MechanicSpec { Pattern = MechanicPattern.FanProjectiles, Count = 4, Speed = 8.5f, SpreadDeg = 44f, GravityMul = 0.35f, Knock = 0.7f, ProjScale = 0.8f, Tint = C(0.92f, 0.92f, 0.95f) },
            // chapter 3: village
            ["arcing_jar_splash"] = new MechanicSpec { Pattern = MechanicPattern.ProjectileArc, Speed = 5.6f, Radius = 1.5f, LandZoneSec = 2.4f, LandBlastRadius = 1.3f, SlowMul = 0.45f, SlowSec = 1.1f, ProjScale = 1.25f, Tint = C(0.55f, 0.35f, 0.2f) },
            ["potlid_front_block"] = new MechanicSpec { Pattern = MechanicPattern.FrontBlock, Knock = 1.3f, AllyShield = 18f, Tint = C(0.8f, 0.82f, 0.85f) },
            ["stove_fire_breath"] = new MechanicSpec { Pattern = MechanicPattern.ConePush, HeightTol = 1.5f, Push = 2.4f, Knock = 1.2f, FrontZoneRadius = 1.6f, FrontZoneSec = 2f, Tint = C(1f, 0.35f, 0.1f) },
            ["sack_overhead_slam"] = new MechanicSpec { Pattern = MechanicPattern.Melee, Knock = 2f, RingRadius = 2.2f, Tint = C(0.85f, 0.75f, 0.5f) },
            ["bamboo_pole_vault"] = new MechanicSpec { Pattern = MechanicPattern.LeapPounce, LeapOver = 1.7f, Radius = 1.35f, Knock = 1.2f, Tint = C(0.45f, 0.8f, 0.4f) },
            ["bucket_splash_slow"] = new MechanicSpec { Pattern = MechanicPattern.ProjectileArc, Speed = 6.4f, Radius = 1.3f, LandZoneSec = 1.8f, SlowMul = 0.35f, SlowSec = 1.6f, Knock = 0.5f, Tint = C(0.35f, 0.65f, 1f) },
            ["paper_decoy_clone"] = new MechanicSpec { Pattern = MechanicPattern.SummonDecoy, Count = 2, Retreat = 2.2f, Tint = C(0.96f, 0.93f, 0.85f) },
            ["bell_heal_shield_allies"] = new MechanicSpec { Pattern = MechanicPattern.HealShield, AllyHeal = 18f, AllyShield = 20f, IncludeSelf = true, Tint = C(1f, 0.8f, 0.35f) },
            ["firecracker_chain_kite"] = new MechanicSpec { Pattern = MechanicPattern.ProjectileArc, Count = 3, Speed = 6.8f, SpreadDeg = 2.4f, LandBlastRadius = 1.15f, Retreat = 1.8f, Knock = 1.1f, ProjScale = 0.7f, Tint = C(0.95f, 0.2f, 0.15f) },
            // chapter 4: final elites
            ["big_bell_shockwave"] = new MechanicSpec { Pattern = MechanicPattern.ShockwaveRing, BothSides = true, Push = 6f, Knock = 1.8f, Tint = C(1f, 0.72f, 0.25f) },
            ["chief_command_waves"] = new MechanicSpec { Pattern = MechanicPattern.AuraBuff, AllyBuffSec = 4f, AllyHeal = 10f, AllyRadius = 7f, IncludeSelf = true, DecoyCount = 1, Tint = C(0.9f, 0.3f, 0.25f) },
            ["twin_lantern_orbit"] = new MechanicSpec { Pattern = MechanicPattern.OrbitStrike, Count = 2, Speed = 9f, GravityMul = 0.15f, ProjScale = 0.95f, Tint = C(1f, 0.55f, 0.2f) },
            ["ancestral_tablet_summon"] = new MechanicSpec { Pattern = MechanicPattern.SummonDecoy, Count = 2, AllyShield = 24f, AllyRadius = 6.5f, Tint = C(0.6f, 0.45f, 0.3f) },
        };

        public static bool TryGetSpec(string mechanic, out MechanicSpec spec)
        {
            spec = null;
            return mechanic != null && Specs.TryGetValue(mechanic, out spec);
        }

        /// Every IsNew catalog mechanic has a spec, and the table
        /// has no stale rows. Mirrors EnemyCatalog2D.Validate().
        public static bool ValidateCoverage(out string error)
        {
            int expected = 0;
            foreach (var def in EnemyCatalog2D.All)
            {
                if (!def.IsNew) continue;
                expected++;
                if (!Specs.ContainsKey(def.Mechanic))
                { error = "no spec for " + def.Mechanic; return false; }
            }
            if (Specs.Count != expected)
            { error = $"spec rows {Specs.Count} != new kinds {expected}"; return false; }
            error = null; return true;
        }

        /// May this enemy start a windup now? Support patterns act
        /// when the fight is near (range + 2), not only point-blank.
        public static bool CanTrigger(MechanicSpec spec, EnemyDef def,
            Npc2D npc, float dx, float adx, float dy)
        {
            float reach = spec.Pattern == MechanicPattern.AuraBuff
                || spec.Pattern == MechanicPattern.HealShield
                || spec.Pattern == MechanicPattern.SummonDecoy
                ? def.Range + 2f : def.Range;
            if (adx > reach || dy >= spec.HeightTol + 0.9f) return false;
            bool facing = spec.BothSides || adx < 0.6f
                || Mathf.Sign(dx) == npc.FacingDir;
            switch (spec.Pattern)
            {
                case MechanicPattern.Melee:
                case MechanicPattern.FrontBlock:
                case MechanicPattern.Beam:
                case MechanicPattern.ConePush:
                    return facing && dy < spec.HeightTol + 0.4f;
                default:
                    return true;
            }
        }

        /// Ground-warning strip for the windup (width 0 = none:
        /// projectiles and support casts warn by badge + pose).
        public static void GroundWarn(MechanicSpec spec, EnemyDef def,
            Npc2D npc, out float width, out float centreOffset)
        {
            float reach = def.Range + 0.35f;
            switch (spec.Pattern)
            {
                case MechanicPattern.Melee:
                case MechanicPattern.FrontBlock:
                case MechanicPattern.ConePush:
                    width = reach + 0.6f;
                    centreOffset = npc.FacingDir * (reach - 0.6f) * 0.5f;
                    break;
                case MechanicPattern.ShockwaveRing:
                    width = (spec.Radius > 0f ? spec.Radius : def.Range) * 2f;
                    centreOffset = 0f;
                    break;
                case MechanicPattern.GroundZone:
                    width = spec.Zones == ZonePlacement.FrontFan
                        ? def.Range + 1.6f : spec.Radius * 2f;
                    centreOffset = spec.Zones == ZonePlacement.Hero
                        ? 0f : npc.FacingDir * width * 0.32f;
                    break;
                case MechanicPattern.LeapPounce:
                    width = spec.Radius * 2f; centreOffset = 0f; break;
                default:
                    width = 0f; centreOffset = 0f; break;
            }
        }

        /// Execute one strike. Returns zones spawned (test counter).
        public static int Strike(Npc2D npc, EnemyDef def, Transform target)
        {
            if (npc == null || target == null
                || !TryGetSpec(def.Mechanic, out var spec))
                return 0;
            EnsureRunner();
            int zonesBefore = ZonesSpawned;
            Vector3 pos = npc.transform.position;
            float dx = target.position.x - pos.x;
            float adx = Mathf.Abs(dx);
            float dy = Mathf.Abs(target.position.y - pos.y);
            int dir = npc.FacingDir;
            bool facing = spec.BothSides || adx < 0.6f
                || Mathf.Sign(dx) == dir;

            switch (spec.Pattern)
            {
                case MechanicPattern.Melee:
                case MechanicPattern.FrontBlock:
                    if (spec.Pattern == MechanicPattern.FrontBlock)
                    {
                        npc.SetFrontBlock(true);      // stance stays up
                        npc.ApplyShield(spec.AllyShield);
                        SpawnVisual(RingSprite(), pos + Vector3.up * 1f,
                            1.6f, 0.45f, spec.Tint, 1.35f, 0f);
                    }
                    if (facing && adx <= def.Range + 0.35f && dy < spec.HeightTol)
                        HitHero(target, def.Damage, dir, spec);
                    if (spec.RingRadius > 0f)
                        RingHit(npc, def, target, spec, spec.RingRadius);
                    if (spec.FrontZoneRadius > 0f)
                        SpawnZone(pos.x + dir * (def.Range * 0.75f), pos.y,
                            spec.FrontZoneRadius, spec.FrontZoneSec,
                            def, spec, target);
                    break;

                case MechanicPattern.Beam:
                    if (facing && adx <= def.Range + 0.3f && dy < spec.HeightTol)
                    {
                        SpawnBeam(pos + new Vector3(dir * 0.5f, 1.35f, 0f),
                            target.position + Vector3.up * 0.9f, spec.Tint);
                        HitHero(target, def.Damage, dir, spec);
                    }
                    break;

                case MechanicPattern.ConePush:
                    SpawnVisual(CircleSprite(),
                        pos + new Vector3(dir * def.Range * 0.5f, 1f, 0f),
                        def.Range, 0.35f, spec.Tint, 1.3f, 0f);
                    if (facing && adx <= def.Range + 0.3f && dy < spec.HeightTol)
                        HitHero(target, def.Damage, dir, spec);
                    ApplyAllyFx(npc, spec);
                    SpawnDecoys(npc, spec);
                    if (spec.FrontZoneRadius > 0f)
                        SpawnZone(pos.x + dir * (def.Range * 0.7f), pos.y,
                            spec.FrontZoneRadius, spec.FrontZoneSec,
                            def, spec, target);
                    break;

                case MechanicPattern.ProjectileArc:
                    for (int i = 0; i < spec.Count; i++)
                    {
                        float offset = spec.Count > 1
                            ? (i - (spec.Count - 1) * 0.5f) * spec.SpreadDeg
                            : 0f;
                        ThrowArc(npc, def, spec, target,
                            target.position.x + offset);
                    }
                    ApplyAllyFx(npc, spec);
                    Retreat(npc, spec);
                    break;

                case MechanicPattern.FanProjectiles:
                    for (int i = 0; i < spec.Count; i++)
                    {
                        float t = spec.Count > 1
                            ? i / (float)(spec.Count - 1) - 0.5f : 0f;
                        float ang = t * spec.SpreadDeg * Mathf.Deg2Rad;
                        // pigeons start high and dive; skewers fly flat
                        float startY = spec.GravityMul > 0.3f ? 2.3f : 1.45f;
                        var from = pos + new Vector3(dir * 0.5f, startY, 0f);
                        var vel = new Vector2(
                            dir * Mathf.Cos(ang),
                            Mathf.Sin(ang) - (startY > 2f ? 0.45f : 0f))
                            * spec.Speed;
                        SpawnProjectile(from, vel, npc, def, spec, target);
                    }
                    break;

                case MechanicPattern.GroundZone:
                    for (int i = 0; i < spec.Count; i++)
                    {
                        float zx;
                        switch (spec.Zones)
                        {
                            case ZonePlacement.FrontFan:
                                zx = pos.x + dir * (1.2f + i * 1.15f); break;
                            case ZonePlacement.Between:
                                zx = pos.x + dx * (0.4f + 0.35f * i); break;
                            case ZonePlacement.Front:
                                zx = pos.x + dir * def.Range * 0.75f; break;
                            default:
                                zx = target.position.x; break;
                        }
                        SpawnZone(zx, pos.y, spec.Radius, spec.ZoneSec,
                            def, spec, target);
                    }
                    break;

                case MechanicPattern.LeapPounce:
                {
                    float landX = spec.LeapOver > 0f
                        ? target.position.x + dir * spec.LeapOver
                        : target.position.x;
                    float flight = 0.38f;
                    var rb = npc.GetComponent<Rigidbody2D>();
                    if (rb != null)
                        rb.linearVelocity = new Vector2(
                            Mathf.Clamp((landX - pos.x) / flight, -9f, 9f),
                            spec.LeapOver > 0f ? 7.5f : 6.5f);
                    // landing marker: dodgeable, blast checks the
                    // hero against the marked spot, not the attacker
                    SpawnVisual(RingSprite(),
                        new Vector3(landX, pos.y + 0.12f, 0f),
                        spec.Radius * 2f, flight, spec.Tint, 1f, 0f,
                        squashY: 0.35f);
                    ScheduleBlast(Time.time + flight,
                        new Vector3(landX, pos.y, 0f), spec.Radius,
                        def, spec, target, dir);
                    break;
                }

                case MechanicPattern.AuraBuff:
                case MechanicPattern.HealShield:
                    SpawnVisual(RingSprite(), pos + Vector3.up * 0.15f,
                        spec.AllyRadius * 2f, 0.7f, spec.Tint, 1f, 0f,
                        squashY: 0.4f);
                    ApplyAllyFx(npc, spec);
                    SpawnDecoys(npc, spec);
                    break;

                case MechanicPattern.SummonDecoy:
                    SpawnDecoys(npc, spec, spec.Count);
                    ApplyAllyFx(npc, spec);
                    Retreat(npc, spec);
                    break;

                case MechanicPattern.ShockwaveRing:
                    RingHit(npc, def, target, spec,
                        spec.Radius > 0f ? spec.Radius : def.Range);
                    break;

                case MechanicPattern.OrbitStrike:
                    for (int i = 0; i < spec.Count; i++)
                    {
                        var p = SpawnProjectile(
                            pos + Vector3.up * 1.1f, Vector2.zero,
                            npc, def, spec, target);
                        if (p == null) continue;
                        p.OrbitCentre = npc.transform;
                        p.OrbitAngle = i * Mathf.PI;
                        p.OrbitUntil = Time.time + 0.75f + i * 0.18f;
                    }
                    break;
            }
            return ZonesSpawned - zonesBefore;
        }

        // ---------- shared effects ----------

        /// Damage + slow/push, effects only if the hit landed
        /// (dash i-frames negate the whole strike, pin included).
        static bool HitHero(Transform target, float damage, int dir,
            MechanicSpec spec)
        {
            var health = target.GetComponent<HeroHealth2D>();
            if (health == null
                || !health.TakeHit(damage, dir, spec.Knock))
                return false;
            var motor = target.GetComponent<HeroMotor2D>();
            if (motor != null)
            {
                if (spec.SlowSec > 0f && spec.SlowMul < 1f)
                {
                    motor.ApplySlow(spec.SlowMul, spec.SlowSec);
                    HeroSlowsApplied++;
                }
                if (spec.Push > 0f)
                    motor.ApplyPush(new Vector2(dir * spec.Push, 2.2f));
            }
            return true;
        }

        /// Both-sides ground ring: jumping clears it.
        static void RingHit(Npc2D npc, EnemyDef def, Transform target,
            MechanicSpec spec, float radius)
        {
            Vector3 pos = npc.transform.position;
            SpawnVisual(RingSprite(), pos + Vector3.up * 0.12f,
                radius * 2f, 0.45f, spec.Tint, 1f, 0f, squashY: 0.35f);
            float dx = target.position.x - pos.x;
            bool grounded = target.position.y - pos.y < 0.85f;
            if (grounded && Mathf.Abs(dx) <= radius)
                HitHero(target, def.Damage, dx >= 0f ? 1 : -1, spec);
        }

        static void ApplyAllyFx(Npc2D npc, MechanicSpec spec)
        {
            if (spec.AllyBuffSec <= 0f && spec.AllyHeal <= 0f
                && spec.AllyShield <= 0f)
                return;
            foreach (var ally in Object.FindObjectsByType<Npc2D>(
                         FindObjectsSortMode.None))
            {
                if (ally.IsDown) continue;
                if (ally == npc && !spec.IncludeSelf) continue;
                if (Mathf.Abs(ally.transform.position.x
                              - npc.transform.position.x)
                    > spec.AllyRadius) continue;
                if (spec.AllyBuffSec > 0f)
                { ally.ApplyBuff(spec.AllyBuffSec); AlliesBuffed++; }
                if (spec.AllyHeal > 0f && ally.Heal(spec.AllyHeal) > 0f)
                    AlliesHealed++;
                if (spec.AllyShield > 0f) ally.ApplyShield(spec.AllyShield);
            }
        }

        static void SpawnDecoys(Npc2D npc, MechanicSpec spec, int count = -1)
        {
            int n = count >= 0 ? count : spec.DecoyCount;
            Vector3 pos = npc.transform.position;
            for (int i = 0; i < n; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var at = pos + new Vector3(
                    npc.FacingDir * side * (1.3f + i * 0.7f), 0.95f, 0f);
                // paper/tablet silhouette: tall capsule, translucent,
                // bobbing; not targetable (no Npc2D, no collider)
                var tint = spec.Tint; tint.a = 0.75f;
                SpawnVisual(CapsuleSprite(), at, 0.95f, 3.6f, tint,
                    1f, 0.08f, squashY: 1.9f);
                DecoysSpawned++;
            }
        }

        static void Retreat(Npc2D npc, MechanicSpec spec)
        {
            if (spec.Retreat <= 0f) return;
            var rb = npc.GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.linearVelocity = new Vector2(
                    -npc.FacingDir * spec.Retreat * 2.2f, 3.2f);
        }

        static void ThrowArc(Npc2D npc, EnemyDef def, MechanicSpec spec,
            Transform target, float landX)
        {
            Vector3 pos = npc.transform.position;
            var from = pos + new Vector3(npc.FacingDir * 0.5f, 1.5f, 0f);
            var to = new Vector2(landX, target.position.y + 0.9f);
            float flight = Mathf.Clamp(
                Mathf.Abs(to.x - from.x) / spec.Speed, 0.45f, 1.15f);
            float g = Gravity * spec.GravityMul;
            var vel = new Vector2((to.x - from.x) / flight,
                (to.y - from.y) / flight + 0.5f * g * flight);
            SpawnProjectile(from, vel, npc, def, spec, target);
        }

        // ---------- pooled entities (ticked by the runner) ----------

        class Projectile
        {
            public GameObject Go; public SpriteRenderer Sr;
            public Vector2 Vel; public float Life, GroundY;
            public int Bounce;
            public EnemyDef Def; public MechanicSpec Spec;
            public Transform Target;
            public Transform OrbitCentre;
            public float OrbitAngle, OrbitUntil;
        }
        class Zone
        {
            public GameObject Go; public SpriteRenderer Sr;
            public float X, Y, Radius, Until, NextTick;
            public EnemyDef Def; public MechanicSpec Spec;
            public Transform Target;
        }
        class Visual
        {
            public GameObject Go; public SpriteRenderer Sr;
            public float Until, MaxLife, BaseScale, GrowTo, BobAmp;
            public float BaseY, SquashY; public Color Tint;
        }
        class PendingBlast
        {
            public float At, Radius; public Vector3 Pos; public int Dir;
            public EnemyDef Def; public MechanicSpec Spec;
            public Transform Target;
        }

        static readonly List<Projectile> projectiles = new List<Projectile>();
        static readonly List<Zone> zones = new List<Zone>();
        static readonly List<Visual> visuals = new List<Visual>();
        static readonly List<PendingBlast> blasts = new List<PendingBlast>();
        static EnemyMechanicRunner2D runner;

        static void EnsureRunner()
        {
            if (runner != null) return;
            var go = new GameObject("EnemyMechanicRunner2D");
            runner = go.AddComponent<EnemyMechanicRunner2D>();
        }

        /// Runner destroyed (scene unload): pooled objects die with
        /// the scene, so drop every reference.
        internal static void OnRunnerDestroyed()
        {
            runner = null;
            projectiles.Clear(); zones.Clear();
            visuals.Clear(); blasts.Clear();
        }

        static Projectile SpawnProjectile(Vector3 from, Vector2 vel,
            Npc2D npc, EnemyDef def, MechanicSpec spec, Transform target)
        {
            Projectile p = null;
            foreach (var q in projectiles)
                if (!q.Go.activeSelf) { p = q; break; }
            if (p == null)
            {
                if (projectiles.Count >= MaxProjectiles)
                    p = projectiles[0];          // cap: reuse oldest
                else
                {
                    var go = new GameObject("MechanicProjectile");
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sortingOrder = 65;
                    p = new Projectile { Go = go, Sr = sr };
                    projectiles.Add(p);
                }
            }
            p.Go.transform.position = from;
            p.Go.transform.rotation = Quaternion.identity;
            p.Go.transform.localScale =
                Vector3.one * 0.42f * spec.ProjScale;
            p.Sr.sprite = CircleSprite();
            p.Sr.color = spec.Tint;
            p.Vel = vel; p.Life = 3.2f;
            p.GroundY = npc.transform.position.y + 0.12f;
            p.Bounce = spec.Bounce;
            p.Def = def; p.Spec = spec; p.Target = target;
            p.OrbitCentre = null; p.OrbitUntil = 0f;
            p.Go.SetActive(true);
            ProjectilesSpawned++;
            return p;
        }

        static void SpawnZone(float x, float groundY, float radius,
            float seconds, EnemyDef def, MechanicSpec spec, Transform target)
        {
            if (radius <= 0f || seconds <= 0f) return;
            Zone z = null;
            foreach (var q in zones)
                if (!q.Go.activeSelf) { z = q; break; }
            if (z == null)
            {
                if (zones.Count >= MaxZones) z = zones[0];
                else
                {
                    var go = new GameObject("MechanicZone");
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = CircleSprite();
                    sr.sortingOrder = 8;         // under characters
                    z = new Zone { Go = go, Sr = sr };
                    zones.Add(z);
                }
            }
            z.X = x; z.Y = groundY; z.Radius = radius;
            z.Until = Time.time + seconds; z.NextTick = Time.time + 0.25f;
            z.Def = def; z.Spec = spec; z.Target = target;
            z.Go.transform.position = new Vector3(x, groundY + 0.12f, 0f);
            z.Go.transform.localScale =
                new Vector3(radius * 2f, radius * 0.7f, 1f);
            var tint = spec.Tint; tint.a = 0.45f;
            z.Sr.color = tint;
            z.Go.SetActive(true);
            ZonesSpawned++;
        }

        static Visual SpawnVisual(Sprite sprite, Vector3 at, float scale,
            float life, Color tint, float growTo, float bobAmp,
            float squashY = 1f)
        {
            Visual v = null;
            foreach (var q in visuals)
                if (!q.Go.activeSelf) { v = q; break; }
            if (v == null)
            {
                if (visuals.Count >= MaxVisuals) v = visuals[0];
                else
                {
                    var go = new GameObject("MechanicVisual");
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sortingOrder = 64;
                    v = new Visual { Go = go, Sr = sr };
                    visuals.Add(v);
                }
            }
            v.Sr.sprite = sprite;
            v.Tint = tint; v.Sr.color = tint;
            v.Go.transform.position = at;
            v.Go.transform.rotation = Quaternion.identity;
            v.BaseScale = scale; v.GrowTo = growTo; v.BobAmp = bobAmp;
            v.BaseY = at.y; v.SquashY = squashY;
            v.MaxLife = life; v.Until = Time.time + life;
            v.Go.transform.localScale =
                new Vector3(scale, scale * squashY, 1f);
            v.Go.SetActive(true);
            return v;
        }

        static void SpawnBeam(Vector3 from, Vector3 to, Color tint)
        {
            Vector3 mid = (from + to) * 0.5f;
            float len = Vector3.Distance(from, to);
            var v = SpawnVisual(QuadSprite(), mid, len, 0.28f, tint,
                1f, 0f, squashY: 0.09f / Mathf.Max(len, 0.01f));
            v.Go.transform.rotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(to.y - from.y, to.x - from.x)
                * Mathf.Rad2Deg);
        }

        static void ScheduleBlast(float at, Vector3 pos, float radius,
            EnemyDef def, MechanicSpec spec, Transform target, int dir)
        {
            blasts.Add(new PendingBlast
            {
                At = at, Pos = pos, Radius = radius, Def = def,
                Spec = spec, Target = target, Dir = dir,
            });
        }

        internal static void Tick(float dt)
        {
            float now = Time.time;

            foreach (var p in projectiles)
            {
                if (!p.Go.activeSelf) continue;
                p.Life -= dt;
                if (p.OrbitCentre != null && now < p.OrbitUntil)
                {
                    // orbit the attacker, then launch at the hero
                    p.OrbitAngle += dt * 7f;
                    Vector3 c = p.OrbitCentre.position + Vector3.up * 1.1f;
                    p.Go.transform.position = c + new Vector3(
                        Mathf.Cos(p.OrbitAngle) * 0.85f,
                        Mathf.Sin(p.OrbitAngle) * 0.55f, 0f);
                    continue;
                }
                if (p.OrbitCentre != null)
                {
                    p.OrbitCentre = null;
                    if (p.Target != null)
                    {
                        Vector2 to = (Vector2)p.Target.position
                            + new Vector2(0f, 0.9f)
                            - (Vector2)p.Go.transform.position;
                        p.Vel = to.normalized * p.Spec.Speed;
                    }
                }
                p.Vel.y -= Gravity * p.Spec.GravityMul * dt;
                p.Go.transform.position += (Vector3)(p.Vel * dt);
                p.Go.transform.Rotate(0f, 0f,
                    -540f * dt * Mathf.Sign(p.Vel.x));
                if (p.Target != null)
                {
                    Vector2 c = (Vector2)p.Target.position
                        + new Vector2(0f, 0.9f);
                    if (Vector2.Distance(p.Go.transform.position, c) < 0.6f)
                    {
                        HitHero(p.Target, p.Def.Damage,
                            p.Vel.x >= 0f ? 1 : -1, p.Spec);
                        p.Go.SetActive(false);
                        continue;
                    }
                }
                if (p.Go.transform.position.y <= p.GroundY || p.Life <= 0f)
                {
                    if (p.Bounce > 0 && p.Life > 0f)
                    {
                        p.Bounce--;
                        var pos = p.Go.transform.position;
                        pos.y = p.GroundY;
                        p.Go.transform.position = pos;
                        p.Vel = new Vector2(p.Vel.x * 0.75f,
                            Mathf.Abs(p.Vel.y) * 0.55f);
                        continue;
                    }
                    LandProjectile(p);
                    p.Go.SetActive(false);
                }
            }

            foreach (var z in zones)
            {
                if (!z.Go.activeSelf) continue;
                if (now >= z.Until) { z.Go.SetActive(false); continue; }
                // pulse so the zone reads as live, not a decal
                var tint = z.Spec.Tint;
                tint.a = 0.36f + 0.14f * Mathf.Sin(now * 9f);
                z.Sr.color = tint;
                if (now < z.NextTick || z.Target == null) continue;
                z.NextTick = now + 0.5f;
                float dx = z.Target.position.x - z.X;
                bool inside = Mathf.Abs(dx) <= z.Radius
                    && z.Target.position.y - z.Y < 1.0f;
                if (!inside) continue;
                // standing in the zone slows even during i-frames;
                // damage still respects them via TakeHit
                if (z.Spec.SlowSec > 0f && z.Spec.SlowMul < 1f)
                {
                    var motor = z.Target.GetComponent<HeroMotor2D>();
                    if (motor != null)
                    {
                        motor.ApplySlow(z.Spec.SlowMul, z.Spec.SlowSec);
                        HeroSlowsApplied++;
                    }
                }
                float tickDmg = z.Spec.ZoneTickDmg >= 0f
                    ? z.Spec.ZoneTickDmg : z.Def.Damage * 0.35f;
                if (tickDmg > 0f)
                    HitHero(z.Target, tickDmg, dx >= 0f ? 1 : -1, z.Spec);
            }

            foreach (var v in visuals)
            {
                if (!v.Go.activeSelf) continue;
                float left = v.Until - now;
                if (left <= 0f) { v.Go.SetActive(false); continue; }
                float t = 1f - left / Mathf.Max(v.MaxLife, 0.01f);
                float s = v.BaseScale * Mathf.Lerp(1f, v.GrowTo, t);
                v.Go.transform.localScale =
                    new Vector3(s, s * v.SquashY, 1f);
                if (v.BobAmp > 0f)
                {
                    var pos = v.Go.transform.position;
                    pos.y = v.BaseY + Mathf.Sin(now * 3.4f) * v.BobAmp;
                    v.Go.transform.position = pos;
                }
                var tint = v.Tint;
                tint.a = v.Tint.a * Mathf.Clamp01(left / 0.25f);
                v.Sr.color = tint;
            }

            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                var b = blasts[i];
                if (now < b.At) continue;
                blasts.RemoveAt(i);
                if (b.Target == null) continue;
                float dx = b.Target.position.x - b.Pos.x;
                bool grounded = b.Target.position.y - b.Pos.y < 0.85f;
                if (grounded && Mathf.Abs(dx) <= b.Radius)
                    HitHero(b.Target, b.Def.Damage, b.Dir, b.Spec);
                SpawnVisual(CircleSprite(),
                    b.Pos + Vector3.up * 0.3f, b.Radius * 1.6f, 0.3f,
                    b.Spec.Tint, 1.4f, 0f, squashY: 0.5f);
            }
        }

        static void LandProjectile(Projectile p)
        {
            Vector3 at = p.Go.transform.position;
            if (p.Spec.LandBlastRadius > 0f && p.Target != null)
            {
                float dx = p.Target.position.x - at.x;
                bool grounded = p.Target.position.y - (p.GroundY - 0.12f) < 0.85f;
                if (grounded && Mathf.Abs(dx) <= p.Spec.LandBlastRadius)
                    HitHero(p.Target, p.Def.Damage * 0.8f,
                        dx >= 0f ? 1 : -1, p.Spec);
                SpawnVisual(CircleSprite(), at + Vector3.up * 0.2f,
                    p.Spec.LandBlastRadius * 1.5f, 0.3f, p.Spec.Tint,
                    1.4f, 0f, squashY: 0.5f);
            }
            if (p.Spec.LandZoneSec > 0f)
                SpawnZone(at.x, p.GroundY - 0.12f, p.Spec.Radius,
                    p.Spec.LandZoneSec, p.Def, p.Spec, p.Target);
        }

        // ---------- procedural sprites (shared, generated once) ----------
        static Sprite circle, ring, quad, capsule;
        static Sprite CircleSprite() => circle ??= MakeSprite(64,
            (nx, ny) => nx * nx + ny * ny < 0.92f);
        static Sprite RingSprite() => ring ??= MakeSprite(96, (nx, ny) =>
        {
            float d = nx * nx + ny * ny;
            return d < 0.95f && d > 0.62f;
        });
        static Sprite QuadSprite() => quad ??= MakeSprite(32,
            (nx, ny) => true);
        static Sprite CapsuleSprite() => capsule ??= MakeSprite(64,
            (nx, ny) => Mathf.Abs(nx) < 0.55f
                && Mathf.Abs(ny) < 0.95f
                && (Mathf.Abs(ny) < 0.55f
                    || nx * nx + (Mathf.Abs(ny) - 0.55f)
                       * (Mathf.Abs(ny) - 0.55f) < 0.3f));

        static Sprite MakeSprite(int n,
            System.Func<float, float, bool> inside)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float nx = (x - (n - 1) * 0.5f) / (n * 0.5f);
                float ny = (y - (n - 1) * 0.5f) / (n * 0.5f);
                tex.SetPixel(x, y, inside(nx, ny)
                    ? Color.white : Color.clear);
            }
            tex.Apply();
            // 64px per unit: a scale-1 sprite is ~1-1.5u across,
            // matching the scale arguments at the call sites
            return Sprite.Create(tex, new Rect(0, 0, n, n),
                new Vector2(0.5f, 0.5f), 64f);
        }
    }

    /// Ticks the mechanic pools. Created lazily on first catalog
    /// strike; dies with the scene (pools clear in OnDestroy).
    internal class EnemyMechanicRunner2D : MonoBehaviour
    {
        void Update() => EnemyMechanic2D.Tick(Time.deltaTime);
        void OnDestroy() => EnemyMechanic2D.OnRunnerDestroyed();
    }
}
