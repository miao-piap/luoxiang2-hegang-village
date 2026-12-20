using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    public enum VfxKind
    {
        SlashLuo, SlashXia, SparkLight, SparkHeavy, ImpactRing,
        DustLand, DustDash, BellBurst, BellHalo, BrakeSmoke,
        SlamCrack, SweepWarn,
        // Q01 telegraph set (TelegraphHUD / VFX manifests)
        FanFlash, HornWarn, DancerRing, DancerWave, SweatDrop
    }

    /// Pooled flipbook VFX + shard particles (manifest parameters:
    /// slash 0.10s, sparks 24fps, ring 0.15s, dust 14-16fps, bell
    /// burst 0.20s + halo 0.375s; single burst <=15 particles,
    /// on-screen <=60, zero Instantiate/Destroy in combat).
    /// Sprites are drawn facing right; flipX for left. Heights are
    /// world units relative to a ~2u character. Also owns foot
    /// shadows (shrink/fade with jump height) and guard shield
    /// crack icons. Hit flash itself is material _FlashAmount
    /// (HitFlash), not a sprite.
    public class VfxPlayer2D : MonoBehaviour
    {
        [Header("Flipbook frames (assigned by scene builder)")]
        public Sprite[] slashLuo, slashXia, sparkLight, sparkHeavy, ring;
        public Sprite[] dustLand, dustDash, bellBurst, bellHalo, brakeSmoke;
        public Sprite[] bellShards, shieldShards;
        public Sprite shadowSprite, crackSprite, slamCrackSprite, sweepWarnSprite;
        public Sprite fanFlashSprite, hornWarnSprite, sweatSprite;
        public Sprite[] dancerRing, dancerWave;
        public Sprite guardArcSprite, guardArcHitSprite;

        public static VfxPlayer2D Instance { get; private set; }
        public Dictionary<VfxKind, int> PlayCounts { get; } =
            new Dictionary<VfxKind, int>();
        public int MaxBurstParticles { get; private set; }
        public int ShardBursts { get; private set; }
        public int ActiveShards
        {
            get { int n = 0; foreach (var s in shards) if (s.Active) n++; return n; }
        }
        public int ShadowCount => shadows.Count;
        public Dictionary<VfxKind, int> LastPlayFrame { get; } =
            new Dictionary<VfxKind, int>();
        public int PoolSteals { get; private set; }
        public int ActiveFlips
        {
            get { int n = 0;
                  foreach (var kv in pools)
                      foreach (var f in kv.Value) if (f.Active) n++;
                  return n; }
        }
        public int FlipPoolCapacity
        {
            get { int n = 0;
                  foreach (var kv in pools) n += kv.Value.Count;
                  return n; }
        }
        public int GroundWarnPoolSize => groundWarns.Count;
        public int ActiveGroundWarns
        {
            get { int n = 0;
                  foreach (var g in groundWarns) if (g.Active) n++;
                  return n; }
        }
        public float LastGroundWarnWidth { get; private set; }
        public int LastGroundWarnFrame { get; private set; } = -1;

        struct Cfg
        {
            public Sprite[] Frames; public float Fps, Height;
            public int Order, Pool; public bool FadeOut;
        }
        Dictionary<VfxKind, Cfg> configs;

        class Flip
        {
            public SpriteRenderer Sr; public Sprite[] Frames;
            public float Fps, T; public bool Active, FadeOut;
            public float BaseHeight, ScaleMul, Duration, SquashY = 1f;
            public Color Tint = Color.white;
        }
        class GroundWarn
        {
            public SpriteRenderer Sr; public bool Active;
            public int Generation; public float Width;
        }
        readonly List<GroundWarn> groundWarns = new List<GroundWarn>();
        const int GroundWarnPool = 4;   // manifest: 4 sets prewarmed
        // SweepWarnDash dashed edge sits at ~93.75% of canvas width
        const float SweepEdgeFrac = 0.9375f;
        readonly Dictionary<VfxKind, List<Flip>> pools =
            new Dictionary<VfxKind, List<Flip>>();

        class Shard
        {
            public SpriteRenderer Sr; public Vector2 Vel;
            public float Life, MaxLife, Spin; public bool Active;
        }
        readonly List<Shard> shards = new List<Shard>();
        const int ShardPoolSize = 60;          // on-screen cap
        const int MaxPerBurst = 15;            // single-burst cap

        class Shadow { public Transform Target; public SpriteRenderer Sr; public float Width; public GroundedLocomotion2D Ground; }
        readonly List<Shadow> shadows = new List<Shadow>();
        class Crack { public Npc2D Npc; public SpriteRenderer Sr; }
        readonly List<Crack> cracks = new List<Crack>();
        class GuardArc { public Npc2D Npc; public SpriteRenderer Sr; }
        readonly List<GuardArc> guardArcs = new List<GuardArc>();
        static readonly RaycastHit2D[] GroundHits = new RaycastHit2D[8];

        void Awake()
        {
            Instance = this;
            configs = new Dictionary<VfxKind, Cfg>
            {
                { VfxKind.SlashLuo,   new Cfg { Frames = slashLuo,   Fps = 30f, Height = 2.1f,  Order = 78, Pool = 4 } },
                { VfxKind.SlashXia,   new Cfg { Frames = slashXia,   Fps = 30f, Height = 1.5f,  Order = 78, Pool = 4 } },
                { VfxKind.SparkLight, new Cfg { Frames = sparkLight, Fps = 24f, Height = 0.9f,  Order = 79, Pool = 6 } },
                { VfxKind.SparkHeavy, new Cfg { Frames = sparkHeavy, Fps = 24f, Height = 1.1f,  Order = 79, Pool = 6 } },
                { VfxKind.ImpactRing, new Cfg { Frames = ring,       Fps = 20f, Height = 1.6f,  Order = 77, Pool = 4 } },
                { VfxKind.DustLand,   new Cfg { Frames = dustLand,   Fps = 14f, Height = 0.55f, Order = 62, Pool = 6 } },
                { VfxKind.DustDash,   new Cfg { Frames = dustDash,   Fps = 16f, Height = 0.5f,  Order = 62, Pool = 4 } },
                { VfxKind.BellBurst,  new Cfg { Frames = bellBurst,  Fps = 15f, Height = 1.5f,  Order = 80, Pool = 4 } },
                { VfxKind.BellHalo,   new Cfg { Frames = bellHalo,   Fps = 8f,  Height = 0.55f, Order = 80, Pool = 4 } },
                { VfxKind.BrakeSmoke, new Cfg { Frames = brakeSmoke, Fps = 12f, Height = 0.7f,  Order = 62, Pool = 3 } },
                { VfxKind.SlamCrack,  new Cfg { Frames = One(slamCrackSprite), Fps = 1.25f, Height = 0.5f, Order = 45, Pool = 2, FadeOut = true } },
                { VfxKind.SweepWarn,  new Cfg { Frames = One(sweepWarnSprite), Fps = 2f,    Height = 0.5f, Order = 45, Pool = 2, FadeOut = true } },
                { VfxKind.FanFlash,   new Cfg { Frames = One(fanFlashSprite),  Fps = 2f,    Height = 0.75f, Order = 88, Pool = 4 } },
                { VfxKind.HornWarn,   new Cfg { Frames = One(hornWarnSprite),  Fps = 2f,    Height = 0.55f, Order = 88, Pool = 4 } },
                { VfxKind.DancerRing, new Cfg { Frames = dancerRing,             Fps = 6.7f,  Height = 5.9f,  Order = 43, Pool = 4 } },
                { VfxKind.DancerWave, new Cfg { Frames = dancerWave,             Fps = 6.7f,  Height = 3.6f,  Order = 61, Pool = 4 } },
                { VfxKind.SweatDrop,  new Cfg { Frames = One(sweatSprite),     Fps = 1.4f,  Height = 0.42f, Order = 88, Pool = 4 } },
            };
            foreach (var kv in configs)
            {
                PlayCounts[kv.Key] = 0;
                LastPlayFrame[kv.Key] = -1;
                var list = new List<Flip>();
                for (int i = 0; i < kv.Value.Pool; i++)
                {
                    var go = new GameObject("Vfx_" + kv.Key + "_" + i);
                    go.transform.SetParent(transform, false);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sortingOrder = kv.Value.Order;
                    go.SetActive(false);
                    list.Add(new Flip { Sr = sr });
                }
                pools[kv.Key] = list;
            }
            for (int i = 0; i < ShardPoolSize; i++)
            {
                var go = new GameObject("Shard_" + i);
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 81;
                go.SetActive(false);
                shards.Add(new Shard { Sr = sr });
            }
            for (int i = 0; i < GroundWarnPool; i++)
            {
                var go = new GameObject("GroundWarn_" + i);
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sweepWarnSprite;
                sr.sortingOrder = 45;   // ground layer, under feet
                go.SetActive(false);
                groundWarns.Add(new GroundWarn { Sr = sr });
            }
        }

        static Sprite[] One(Sprite s) =>
            s != null ? new[] { s } : new Sprite[0];

        public void Play(VfxKind kind, Vector3 pos, bool flipX = false,
                         float scaleMul = 1f, float squashY = 1f) =>
            PlayTimed(kind, pos, 0f, flipX, scaleMul, squashY,
                      Color.white);

        /// duration > 0 overrides frames/fps (telegraph icons stay
        /// up for exactly the windup, then hide on the strike frame
        /// via the caller's timing). tint carries yellow/red.
        public void PlayTimed(VfxKind kind, Vector3 pos, float duration,
                              bool flipX = false, float scaleMul = 1f,
                              float squashY = 1f, Color tint = default)
        {
            if (!configs.TryGetValue(kind, out var cfg)
                || cfg.Frames == null || cfg.Frames.Length == 0) return;
            Flip flip = null;
            foreach (var f in pools[kind])
                if (!f.Active) { flip = f; break; }
            if (flip == null)
            { flip = pools[kind][0]; PoolSteals++; } // cap: reuse, never grow
            flip.Active = true;
            flip.Frames = cfg.Frames;
            flip.Fps = cfg.Fps;
            flip.T = 0f;
            flip.FadeOut = cfg.FadeOut;
            flip.BaseHeight = cfg.Height;
            flip.ScaleMul = scaleMul;
            flip.SquashY = squashY;
            flip.Duration = duration > 0f
                ? duration : cfg.Frames.Length / cfg.Fps;
            flip.Tint = tint == default ? Color.white : tint;
            var tr = flip.Sr.transform;
            tr.position = pos;
            tr.rotation = Quaternion.identity;
            flip.Sr.flipX = flipX;
            flip.Sr.color = flip.Tint;
            SetFrame(flip, 0, squashY);
            flip.Sr.gameObject.SetActive(true);
            PlayCounts[kind]++;
            LastPlayFrame[kind] = Time.frameCount;
        }

        /// Play sized by displayed width (ground rings whose edge
        /// must equal a real radius: dancer aura 5.5u -> 11u wide).
        public void PlaySized(VfxKind kind, Vector3 pos, float width,
                              float duration = 0f, float squashY = 1f,
                              Color tint = default)
        {
            if (!configs.TryGetValue(kind, out var cfg)
                || cfg.Frames == null || cfg.Frames.Length == 0
                || cfg.Frames[0] == null) return;
            var b = cfg.Frames[0].bounds.size;
            float scaleMul = b.x > 0.001f && cfg.Height > 0.001f
                ? width * b.y / (b.x * cfg.Height) : 1f;
            PlayTimed(kind, pos, duration, false, scaleMul, squashY,
                      tint);
        }

        /// Ground telegraph whose dashed edge IS the strike reach.
        /// Returns a handle (slot + generation); the attacker hides
        /// it on the strike frame, it never fades out early.
        public int PlayGroundWarn(Vector3 center, float width, bool red,
                                  float height = 0.5f)
        {
            if (sweepWarnSprite == null) return -1;
            GroundWarn slot = null;
            foreach (var g in groundWarns)
                if (!g.Active) { slot = g; break; }
            if (slot == null)
            { slot = groundWarns[0]; PoolSteals++; }
            slot.Active = true;
            slot.Generation++;
            slot.Width = width;
            var sr = slot.Sr;
            sr.sprite = sweepWarnSprite;
            var b = sweepWarnSprite.bounds.size;
            sr.transform.position = center;
            sr.transform.localScale = new Vector3(
                width / Mathf.Max(0.001f, b.x * SweepEdgeFrac),
                height / Mathf.Max(0.001f, b.y), 1f);
            sr.color = red ? new Color(1f, 0.30f, 0.22f, 0.95f)
                           : new Color(1f, 0.80f, 0.18f, 0.95f);
            sr.gameObject.SetActive(true);
            LastGroundWarnWidth = width;
            LastGroundWarnFrame = Time.frameCount;
            PlayCounts[VfxKind.SweepWarn]++;
            LastPlayFrame[VfxKind.SweepWarn] = Time.frameCount;
            return groundWarns.IndexOf(slot) * 1000 + slot.Generation % 1000;
        }

        public void HideGroundWarn(int handle)
        {
            if (handle < 0) return;
            int idx = handle / 1000, gen = handle % 1000;
            if (idx >= groundWarns.Count) return;
            var slot = groundWarns[idx];
            if (!slot.Active || slot.Generation % 1000 != gen) return;
            slot.Active = false;
            slot.Sr.gameObject.SetActive(false);
        }

        void SetFrame(Flip flip, int idx, float squashY = 1f)
        {
            var sprite = flip.Frames[Mathf.Clamp(idx, 0, flip.Frames.Length - 1)];
            flip.Sr.sprite = sprite;
            float h = sprite != null ? sprite.bounds.size.y : 1f;
            float scale = h > 0.001f
                ? flip.BaseHeight * flip.ScaleMul / h : 1f;
            flip.Sr.transform.localScale =
                new Vector3(scale, scale * squashY, 1f);
        }

        /// Shard burst (bell wake / shield break / heavy sparks).
        /// Count is hard-capped at 15; pool caps on-screen at 60.
        public void BurstShards(Vector3 pos, bool bell, int count,
                                float speed = 3.2f)
        {
            var sprites = bell ? bellShards : shieldShards;
            if (sprites == null || sprites.Length == 0) return;
            count = Mathf.Min(count, MaxPerBurst);
            MaxBurstParticles = Mathf.Max(MaxBurstParticles, count);
            ShardBursts++;
            int spawned = 0;
            foreach (var s in shards)
            {
                if (spawned >= count) break;
                if (s.Active) continue;
                s.Active = true;
                s.Sr.sprite = sprites[Random.Range(0, sprites.Length)];
                s.Sr.color = Color.white;
                s.Sr.transform.position = pos;
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float sp = speed * Random.Range(0.45f, 1f);
                s.Vel = new Vector2(Mathf.Cos(ang) * sp,
                                    Mathf.Abs(Mathf.Sin(ang)) * sp + 1.2f);
                s.MaxLife = s.Life = Random.Range(0.4f, 0.6f);
                s.Spin = Random.Range(-540f, 540f);
                float h = s.Sr.sprite.bounds.size.y;
                float scale = h > 0.001f ? 0.22f / h : 1f;
                s.Sr.transform.localScale = Vector3.one * scale;
                s.Sr.gameObject.SetActive(true);
                spawned++;
            }
        }

        public void AttachShadow(Transform target, float width = 1.1f)
        {
            if (shadowSprite == null || target == null) return;
            var go = new GameObject("FootShadow");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = shadowSprite;
            sr.sortingOrder = 44;    // ground layer, under characters
            shadows.Add(new Shadow { Target = target, Sr = sr, Width = width,
                Ground = target.GetComponent<GroundedLocomotion2D>() });
        }

        public void AttachCrackIcon(Npc2D npc)
        {
            if (crackSprite == null || npc == null) return;
            var go = new GameObject("ShieldCrackIcon");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = crackSprite;
            sr.sortingOrder = 82;
            sr.gameObject.SetActive(false);
            cracks.Add(new Crack { Npc = npc, Sr = sr });
        }

        /// Guard shield arc (TelegraphHUD): steel-blue arc on the
        /// shield face, amber arrows = protected +/-70deg sector;
        /// frontal hit swaps to the gold flash frame briefly.
        public void AttachGuardArc(Npc2D npc)
        {
            if (guardArcSprite == null || npc == null) return;
            var go = new GameObject("GuardShieldArc");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = guardArcSprite;
            sr.sortingOrder = 67;
            guardArcs.Add(new GuardArc { Npc = npc, Sr = sr });
        }

        void Update()
        {
            float dt = Time.deltaTime;   // VFX keep playing through hitstop
            foreach (var kv in pools)
                foreach (var flip in kv.Value)
                {
                    if (!flip.Active) continue;
                    flip.T += dt;
                    float dur = flip.Duration > 0f
                        ? flip.Duration
                        : flip.Frames.Length / flip.Fps;
                    if (flip.T >= dur)
                    {
                        flip.Active = false;
                        flip.Sr.gameObject.SetActive(false);
                        continue;
                    }
                    // timed plays stretch frames over the duration
                    float fps = flip.Duration > 0f
                        ? flip.Frames.Length / flip.Duration
                        : flip.Fps;
                    int idx = Mathf.Min(flip.Frames.Length - 1,
                                        (int)(flip.T * fps));
                    if (flip.Sr.sprite != flip.Frames[idx])
                        SetFrame(flip, idx,
                                 flip.Sr.transform.localScale.y
                                 / Mathf.Max(0.001f,
                                     flip.Sr.transform.localScale.x));
                    if (flip.FadeOut)
                    {
                        var c = flip.Tint;
                        c.a = flip.Tint.a * (1f - flip.T / dur);
                        flip.Sr.color = c;
                    }
                }
            foreach (var g in groundWarns)
            {
                if (!g.Active) continue;
                var c = g.Sr.color;
                c.a = 0.68f + 0.27f * Mathf.Sin(Time.time * 18f);
                g.Sr.color = c;   // pulse, never fade: edge stays true
            }
            foreach (var s in shards)
            {
                if (!s.Active) continue;
                s.Life -= dt;
                if (s.Life <= 0f)
                {
                    s.Active = false;
                    s.Sr.gameObject.SetActive(false);
                    continue;
                }
                s.Vel.y -= 9f * dt;
                s.Sr.transform.position += (Vector3)(s.Vel * dt);
                s.Sr.transform.Rotate(0f, 0f, s.Spin * dt);
                var c = s.Sr.color;
                c.a = Mathf.Clamp01(s.Life / s.MaxLife * 1.6f);
                s.Sr.color = c;
            }
        }

        void LateUpdate()
        {
            foreach (var sh in shadows)
            {
                if (sh.Target == null) { sh.Sr.enabled = false; continue; }
                Vector3 p = sh.Target.position;
                float groundY = 0.03f;
                int n = Physics2D.RaycastNonAlloc(
                    new Vector2(p.x, p.y + 0.4f), Vector2.down,
                    GroundHits, 6f);
                for (int i = 0; i < n; i++)
                    if (!GroundHits[i].collider.isTrigger
                        && GroundHits[i].collider is BoxCollider2D)
                    { groundY = GroundHits[i].point.y + 0.03f; break; }
                float height = Mathf.Max(0f, p.y - groundY);
                float k = Mathf.Clamp01(1f - height * 0.16f);
                sh.Sr.enabled = true;
                sh.Sr.transform.position = new Vector3(p.x, groundY, 0f);
                // stride sync: shadow widens/darkens on foot
                // plant, shrinks/fades in flight phase + jump
                float contact = sh.Ground != null
                    ? sh.Ground.Contact01 : 1f;
                float w = sh.Width * (0.55f + 0.45f * k)
                          * (0.88f + 0.16f * contact);
                float bw = shadowSprite.bounds.size.x;
                float bh = shadowSprite.bounds.size.y;
                sh.Sr.transform.localScale = new Vector3(
                    bw > 0.001f ? w / bw : 1f,
                    bh > 0.001f ? w * 0.28f / bh : 1f, 1f);
                sh.Sr.color = new Color(1f, 1f, 1f,
                    (0.22f + 0.5f * k) * (0.75f + 0.25f * contact));
            }
            foreach (var arc in guardArcs)
            {
                var npc = arc.Npc;
                bool show = npc != null && !npc.IsDown
                            && !npc.GuardBroken;
                arc.Sr.gameObject.SetActive(show);
                if (!show) continue;
                // manifest placement: arc radius = 0.344 x display
                // height; centre sits behind the shield face
                float h = 1.55f;
                arc.Sr.sprite = npc.ShieldFlash01 > 0f
                                && guardArcHitSprite != null
                    ? guardArcHitSprite : guardArcSprite;
                arc.Sr.flipX = npc.FacingDir < 0;
                float bh = arc.Sr.sprite.bounds.size.y;
                float scale = bh > 0.001f ? h / bh : 1f;
                arc.Sr.transform.localScale = Vector3.one * scale;
                arc.Sr.transform.position = npc.transform.position
                    + new Vector3(npc.FacingDir * (0.78f - 0.344f * h),
                                  1.05f, 0f);
            }
            foreach (var crack in cracks)
            {
                var npc = crack.Npc;
                bool show = npc != null && !npc.IsDown && !npc.GuardBroken
                            && npc.Poise < npc.poiseMax - 0.5f;
                crack.Sr.gameObject.SetActive(show);
                if (show)
                {
                    crack.Sr.transform.position = npc.transform.position
                        + new Vector3(npc.FacingDir * 0.55f, 2.05f, 0f);
                    float h = crackSprite.bounds.size.y;
                    float scale = h > 0.001f ? 0.42f / h : 1f;
                    crack.Sr.transform.localScale = Vector3.one * scale;
                }
            }
        }
    }
}
