using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Violent hit feedback: pooled blood droplets (burst away from
    /// impact, gravity, fade) + ground splatter decals that linger.
    /// One shared instance, no per-hit allocation after warm-up.
    /// Standard approach: short burst at contact point, direction
    /// follows the blow, 0.3-0.6s life (search-verified VFX practice).
    public class BloodFx2D : MonoBehaviour
    {
        static BloodFx2D instance;
        public static BloodFx2D Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("BloodFx2D");
                    instance = go.AddComponent<BloodFx2D>();
                    DontDestroyOnLoad(go);
                }
                return instance;
            }
        }
        public static int TotalBursts { get; private set; }
        public static int TotalDroplets { get; private set; }
        public static int ActiveSplatters
        {
            get
            {
                if (instance == null) return 0;
                int n = 0;
                foreach (var s in instance.splatters)
                    if (s.life > 0f) n++;
                return n;
            }
        }

        class Drop
        {
            public SpriteRenderer sr; public Vector2 vel;
            public float life, maxLife, size;
        }
        class Splatter
        {
            public SpriteRenderer sr; public float life;
        }
        readonly List<Drop> drops = new List<Drop>();
        readonly List<Splatter> splatters = new List<Splatter>();
        Sprite dropSprite, splatSprite;
        int dropCursor, splatCursor;

        void Awake()
        {
            instance = this;
            dropSprite = MakeBlob(32, new Color(0.72f, 0.05f, 0.08f, 1f),
                                  new Color(0.45f, 0.02f, 0.05f, 1f));
            splatSprite = MakeBlob(64, new Color(0.55f, 0.04f, 0.06f, 0.85f),
                                   new Color(0.38f, 0.02f, 0.04f, 0.85f));
            for (int i = 0; i < 160; i++)
            {
                var go = new GameObject("blood_drop");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = dropSprite; sr.sortingOrder = 90;
                go.SetActive(false);
                drops.Add(new Drop { sr = sr });
            }
            for (int i = 0; i < 40; i++)
            {
                var go = new GameObject("blood_splat");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = splatSprite; sr.sortingOrder = 6; // on floor, under feet
                go.SetActive(false);
                splatters.Add(new Splatter { sr = sr });
            }
        }

        static Sprite MakeBlob(int n, Color core, Color edge)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var rng = new System.Random(n * 7);
            var blobs = new Vector3[7];
            for (int i = 0; i < blobs.Length; i++)
                blobs[i] = new Vector3(n * (0.3f + 0.4f * (float)rng.NextDouble()),
                                       n * (0.3f + 0.4f * (float)rng.NextDouble()),
                                       n * (0.12f + 0.2f * (float)rng.NextDouble()));
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = 1e9f;
                foreach (var b in blobs)
                    d = Mathf.Min(d, Vector2.Distance(new Vector2(x, y),
                                  new Vector2(b.x, b.y)) / b.z);
                float a = Mathf.Clamp01(1.15f - d);
                var c = Color.Lerp(edge, core, Mathf.Clamp01(1f - d));
                c.a *= a;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n),
                                 new Vector2(0.5f, 0.5f), n);
        }

        /// Blood burst at hit point. dir = blow direction (facing).
        public static void Burst(Vector3 pos, int dir, int amount = 14,
                                 float power = 1f, bool splatter = true)
        {
            var fx = Instance;
            TotalBursts++;
            for (int i = 0; i < amount; i++)
            {
                var d = fx.drops[fx.dropCursor];
                fx.dropCursor = (fx.dropCursor + 1) % fx.drops.Count;
                d.sr.gameObject.SetActive(true);
                d.sr.transform.position = pos + new Vector3(
                    Random.Range(-0.12f, 0.12f), Random.Range(-0.2f, 0.25f), 0f);
                float ang = Random.Range(-0.9f, 0.9f);
                float spd = Random.Range(1.6f, 4.6f) * power;
                d.vel = new Vector2(dir * Mathf.Cos(ang) * spd,
                                    Mathf.Sin(ang) * spd + Random.Range(0.8f, 2.4f));
                d.maxLife = d.life = Random.Range(0.3f, 0.65f);
                d.size = Random.Range(0.1f, 0.3f) * (power > 1.2f ? 1.35f : 1f);
                d.sr.transform.localScale = Vector3.one * d.size;
                d.sr.color = new Color(1f, Random.Range(0.75f, 1f),
                                       Random.Range(0.75f, 1f), 1f);
                TotalDroplets++;
            }
            if (!splatter) return;
            // QA #6: merge into a fresh nearby splatter instead of
            // stacking a new one (refresh + grow slightly), so
            // rapid fire doesn't burn the 40-splatter pool and the
            // 6s linger actually holds.
            foreach (var old in fx.splatters)
            {
                if (old.life <= 4.5f) continue;   // only fresh ones
                if (Mathf.Abs(old.sr.transform.position.x - pos.x)
                    > 0.9f) continue;
                old.life = 6f;
                var sc = old.sr.transform.localScale;
                sc.x = Mathf.Min(sc.x * 1.15f, 2.2f);
                old.sr.transform.localScale = sc;
                old.sr.color = Color.white;
                return;
            }
            // ground splatter under the victim
            var s = fx.splatters[fx.splatCursor];
            fx.splatCursor = (fx.splatCursor + 1) % fx.splatters.Count;
            s.sr.gameObject.SetActive(true);
            s.sr.transform.position = new Vector3(
                pos.x + dir * Random.Range(0.1f, 0.7f), 0.07f, 0f);
            s.sr.transform.localScale = new Vector3(
                Random.Range(0.7f, 1.5f) * power, Random.Range(0.22f, 0.4f), 1f);
            s.sr.flipX = Random.value < 0.5f;
            s.life = 6f;
            s.sr.color = Color.white;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var d in drops)
            {
                if (d.life <= 0f) continue;
                d.life -= dt;
                if (d.life <= 0f) { d.sr.gameObject.SetActive(false); continue; }
                d.vel.y -= 11f * dt;
                d.sr.transform.position += (Vector3)(d.vel * dt);
                if (d.sr.transform.position.y < 0.06f)
                {
                    var p = d.sr.transform.position; p.y = 0.06f;
                    d.sr.transform.position = p; d.vel = Vector2.zero;
                }
                var c = d.sr.color;
                c.a = Mathf.Clamp01(d.life / (d.maxLife * 0.5f));
                d.sr.color = c;
            }
            foreach (var s in splatters)
            {
                if (s.life <= 0f) continue;
                s.life -= dt;
                if (s.life <= 0f) { s.sr.gameObject.SetActive(false); continue; }
                if (s.life < 1.5f)
                {
                    var c = s.sr.color; c.a = s.life / 1.5f; s.sr.color = c;
                }
            }
        }
    }

    /// Gun feedback: pooled tracer lines + muzzle flash sprites.
    /// Muzzle flash <0.1s, tracer fakes the bullet path (standard).
    public class GunFx2D : MonoBehaviour
    {
        static GunFx2D instance;
        public static GunFx2D Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("GunFx2D");
                    instance = go.AddComponent<GunFx2D>();
                    DontDestroyOnLoad(go);
                }
                return instance;
            }
        }
        public static int TotalShots { get; private set; }
        class Tracer { public LineRenderer lr; public float life; }
        class Flash { public SpriteRenderer sr; public float life; }
        readonly List<Tracer> tracers = new List<Tracer>();
        readonly List<Flash> flashes = new List<Flash>();
        int tCursor, fCursor;

        void Awake()
        {
            instance = this;
            var mat = new Material(Shader.Find("Sprites/Default"));
            for (int i = 0; i < 24; i++)
            {
                var go = new GameObject("tracer");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.material = mat; lr.positionCount = 2;
                lr.startWidth = 0.045f; lr.endWidth = 0.012f;
                lr.sortingOrder = 95; go.SetActive(false);
                tracers.Add(new Tracer { lr = lr });
            }
            // star flash sprite
            int n = 64; var tex = new Texture2D(n, n);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - n / 2f) / (n / 2f), dy = (y - n / 2f) / (n / 2f);
                float star = Mathf.Max(0f, 1f - Mathf.Abs(dy) * 6f) *
                             Mathf.Max(0f, 1f - Mathf.Abs(dx))
                           + Mathf.Max(0f, 1f - Mathf.Abs(dx) * 6f) *
                             Mathf.Max(0f, 1f - Mathf.Abs(dy));
                float core = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2.2f);
                float a = Mathf.Clamp01(star + core);
                tex.SetPixel(x, y, new Color(1f, 0.82f, 0.35f, a));
            }
            tex.Apply();
            var flashSprite = Sprite.Create(tex, new Rect(0, 0, n, n),
                                            new Vector2(0.5f, 0.5f), n);
            for (int i = 0; i < 12; i++)
            {
                var go = new GameObject("muzzle_flash");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = flashSprite; sr.sortingOrder = 96;
                go.SetActive(false);
                flashes.Add(new Flash { sr = sr });
            }
        }

        public static void Shot(Vector3 muzzle, Vector3 hitPoint, int dir,
                                float flashScale = 1f)
        {
            var fx = Instance;
            TotalShots++;
            var t = fx.tracers[fx.tCursor];
            fx.tCursor = (fx.tCursor + 1) % fx.tracers.Count;
            t.lr.gameObject.SetActive(true);
            t.lr.SetPosition(0, muzzle);
            t.lr.SetPosition(1, hitPoint);
            t.lr.startColor = new Color(1f, 0.9f, 0.55f, 0.95f);
            t.lr.endColor = new Color(1f, 0.6f, 0.2f, 0.25f);
            t.life = 0.07f;
            var f = fx.flashes[fx.fCursor];
            fx.fCursor = (fx.fCursor + 1) % fx.flashes.Count;
            f.sr.gameObject.SetActive(true);
            f.sr.transform.position = muzzle;
            f.sr.transform.localScale = Vector3.one *
                Random.Range(0.55f, 0.8f) * flashScale;
            f.sr.transform.rotation = Quaternion.Euler(0, 0,
                Random.Range(-25f, 25f));
            f.sr.flipX = dir < 0;
            f.sr.color = Color.white;
            f.life = 0.06f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var t in tracers)
            {
                if (t.life <= 0f) continue;
                t.life -= dt;
                if (t.life <= 0f) t.lr.gameObject.SetActive(false);
            }
            foreach (var f in flashes)
            {
                if (f.life <= 0f) continue;
                f.life -= dt;
                if (f.life <= 0f) f.sr.gameObject.SetActive(false);
            }
        }
    }
}
