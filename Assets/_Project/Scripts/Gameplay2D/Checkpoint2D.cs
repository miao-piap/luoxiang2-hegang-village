using System;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Awake-bell checkpoint stand (CHECKPOINT-ART manifest):
    /// walk into the ground ring (trigger = 80% of the 2.0u ring,
    /// no button) to activate - body/ring swap to the Active art,
    /// the glow layer fades in and breathes (alpha 0.75-1, 1.6s).
    /// Save = one bool per checkpoint + last activated id
    /// (SaveService); a saved checkpoint shows Active on re-entry
    /// but only becomes the respawn point again when the hero
    /// walks through it this run (scene reload starts at x0, so
    /// arming a village respawn from the menu would skip the run).
    /// No floating text: state reads from lanterns / ribbon / ring.
    public class Checkpoint2D : MonoBehaviour
    {
        public string id;
        public Sprite bodyInactive, bodyActive, glowSprite;
        public Sprite ringInactive, ringActive;
        public float triggerHalfWidth = 0.8f;   // ring is 2.0u wide
        public float nearbyRadius = 7f;         // ~1 screen

        public bool Activated { get; private set; }
        public bool IsCurrent { get; set; }     // respawn point now
        public Vector3 RespawnPoint =>
            new Vector3(transform.position.x, 0.1f, 0f);
        public string BodySpriteName =>
            bodySr != null && bodySr.sprite != null
                ? bodySr.sprite.name : "";
        public string RingSpriteName =>
            ringSr != null && ringSr.sprite != null
                ? ringSr.sprite.name : "";
        public float GlowAlpha =>
            glowSr != null ? glowSr.color.a : 0f;
        public bool ArtAssigned =>
            bodyInactive != null && bodyActive != null
            && glowSprite != null && ringInactive != null
            && ringActive != null;

        /// First activation this save (director: sfx + VFX + arm).
        public event Action<Checkpoint2D> OnActivated;
        /// Walked through an already-active stand: re-arm silently
        /// (manifest: no repeat confirm sound when passing).
        public event Action<Checkpoint2D> OnTouched;
        /// First entry into the nearby radius while inactive.
        public event Action<Checkpoint2D> OnNearby;

        SpriteRenderer bodySr, glowSr, ringSr;
        float glowLevel;          // 0 inactive -> 1 active, faded
        bool heroInside, heroNearby;
        float lastNearbyAt = -99f;


        void Awake()
        {
            // ring < body < glow < heroes; scenery props sit at -15,
            // breakables at -5, so the stand reads behind the fight
            ringSr = MakeLayer("Ring", ringInactive, -14, 1f);
            ringSr.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            bodySr = MakeLayer("Body", bodyInactive, -12, 0.9f);
            glowSr = MakeLayer("Glow", glowSprite, -11, 0.9f);
            Activated = SaveService.CheckpointActivated(id);
            glowLevel = Activated ? 1f : 0f;
            ApplyArt();
        }

        SpriteRenderer MakeLayer(string name, Sprite sprite,
                                 int order, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        void ApplyArt()
        {
            bodySr.sprite = Activated ? bodyActive : bodyInactive;
            ringSr.sprite = Activated ? ringActive : ringInactive;
        }

        void Update()
        {
            // glow fade-in on activation, then breathe
            float goal = Activated ? 1f : 0f;
            glowLevel = Mathf.MoveTowards(glowLevel, goal,
                                          Time.deltaTime / 0.45f);
            float breathe = 0.875f
                + Mathf.Sin(Time.time * (Mathf.PI * 2f / 1.6f))
                  * 0.125f;   // alpha 0.75-1, period 1.6s
            var c = glowSr.color;
            c.a = glowLevel * breathe;
            glowSr.color = c;
            glowSr.enabled = glowLevel > 0.01f;

            if (Time.timeScale <= 0f) return;   // menu/pause: no arm
            HeroMotor2D hero = null;
            foreach (var m in HeroFinder2D.Motors)
                if (m.isActive) { hero = m; break; }
            if (hero == null) return;
            Vector3 p = hero.transform.position;
            float dx = Mathf.Abs(p.x - transform.position.x);

            bool nearby = dx <= nearbyRadius && p.y < 2.5f;
            if (nearby && !heroNearby && !Activated
                && Time.time - lastNearbyAt >= 20f)
            {
                lastNearbyAt = Time.time;
                OnNearby?.Invoke(this);
            }
            heroNearby = nearby;

            // ground ring only: jumping a platform above the stand
            // (platforms sit y>=1.25) must not arm it from the air
            bool inside = dx <= triggerHalfWidth && p.y < 1.1f;
            if (inside && !heroInside)
            {
                if (!Activated) Activate();
                else if (!IsCurrent) OnTouched?.Invoke(this);
            }
            heroInside = inside;
        }

        void Activate()
        {
            Activated = true;
            ApplyArt();
SaveService.ActivateCheckpoint(id);
            OnActivated?.Invoke(this);
        }

        /// Test staging: forget the save and show the dark stand.
        public void ClearSaveForTest()
        {
            SaveService.ClearCheckpointForTest(id);
            Activated = false;
            IsCurrent = false;
            glowLevel = 0f;
            heroInside = false;
            heroNearby = false;
            lastNearbyAt = -99f;
            ApplyArt();
        }
    }
}
