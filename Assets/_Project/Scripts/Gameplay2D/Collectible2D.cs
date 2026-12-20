using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Light collectible (COLLECTIBLES-ART manifest): key / flyer /
    /// awake-bell shard. Bobs with a breathing coloured glow,
    /// walk-over pickup radius 0.55, then the icon flies to the
    /// HUD slot (Hud2D) - no popup, no floating text. Some are
    /// hidden behind a breakable and revealed when it smashes.
    public class Collectible2D : MonoBehaviour
    {
        public CollectibleKind kind;
        public Sprite pickupSprite, glowSprite;
        public Breakable2D revealFrom;   // null = visible from start
        public bool Collected { get; private set; }
        public bool Revealed { get; private set; }
        public event Action<Collectible2D> OnCollected;

        SpriteRenderer sr, glowSr;
        Vector3 basePos;
        float phase;

        void Awake()
        {
            basePos = transform.position;
            phase = UnityEngine.Random.Range(0f, 6.28f);
            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(transform, false);
            glowSr = glowGo.AddComponent<SpriteRenderer>();
            glowSr.sprite = glowSprite;
            glowSr.sortingOrder = 64;
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = pickupSprite;
            sr.sortingOrder = 68;
            transform.localScale = Vector3.one * 0.62f;
            Revealed = revealFrom == null;
            sr.enabled = Revealed;
            glowSr.enabled = Revealed;
        }

        /// Pooled drop reuse (elite / water-jar shard): reset
        /// state at a new spot, revealed and collectable again.
        public void ResetForDrop(Vector3 pos)
        {
            Collected = false;
            Revealed = true;
            basePos = pos;
            transform.position = pos;
            if (sr != null) sr.enabled = true;
            if (glowSr != null) glowSr.enabled = true;
        }

        public void Reveal()
        {
            if (Revealed || Collected) return;
            Revealed = true;
            sr.enabled = true;
            glowSr.enabled = true;
        }

        void Update()
        {
            if (Collected || !Revealed) return;
            float t = Time.time + phase;
            transform.position = basePos
                + Vector3.up * (Mathf.Sin(t * 3.9f) * 0.06f);
            transform.localRotation = Quaternion.Euler(
                0f, 0f, Mathf.Sin(t * 2.2f)
                        * (kind == CollectibleKind.GoblinFlyer
                           ? 7f : 4f));
            float breathe = 1f + Mathf.Sin(t * 5.2f) * 0.07f;
            glowSr.transform.localScale = Vector3.one * breathe;
            var c = glowSr.color;
            c.a = 0.88f + Mathf.Sin(t * 5.2f) * 0.12f;
            glowSr.color = c;
            foreach (var motor in HeroFinder2D.Motors)
            {
                if (!motor.isActive) continue;
                if (Vector2.Distance(motor.transform.position
                                     + Vector3.up * 0.8f,
                                     transform.position) < 0.9f)
                {
                    Collected = true;
                    sr.enabled = false;
                    glowSr.enabled = false;
                    OnCollected?.Invoke(this);
                    break;
                }
            }
        }
    }

}
