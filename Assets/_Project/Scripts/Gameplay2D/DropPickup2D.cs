using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Small supply dropped by a smashed prop: pops out in an arc,
    /// lands with one small bounce, then bobs until the active
    /// hero walks over it (radius 0.55, no button, no text).
    public class DropPickup2D : MonoBehaviour
    {
        public Sprite glowSprite, ringSprite;
        public float healAmount = 12f;
        public bool Active { get; private set; }
        public bool Landed { get; private set; }
        public event Action<DropPickup2D, int> OnLanded; // bounce #
        public event Action<DropPickup2D> OnPicked;

        SpriteRenderer glowSr, ringSr;
        Vector2 vel;
        float groundY, age;
        int bounces;

        void Awake()
        {
            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(transform, false);
            glowSr = glowGo.AddComponent<SpriteRenderer>();
            glowSr.sortingOrder = 65;
            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(transform, false);
            ringSr = ringGo.AddComponent<SpriteRenderer>();
            ringSr.sortingOrder = 66;
            gameObject.SetActive(false);
        }

        public void Launch(Vector3 from, int dir, float floorY)
        {
            glowSr.sprite = glowSprite;
            glowSr.color = new Color(0.55f, 1f, 0.6f, 0.9f);
            glowSr.transform.localScale = Vector3.one * 0.85f;
            ringSr.sprite = ringSprite;
            ringSr.color = new Color(0.75f, 1f, 0.75f, 1f);
            ringSr.transform.localScale = Vector3.one * 0.5f;
            transform.position = from;
            vel = new Vector2(dir * 1.2f, 3.2f);   // manifest pop arc
            groundY = floorY + 0.38f;
            bounces = 0;
            age = 0f;
            Landed = false;
            Active = true;
            gameObject.SetActive(true);
        }

        void Update()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            age += dt;
            if (!Landed)
            {
                vel.y -= 14f * dt;
                var p = transform.position + (Vector3)(vel * dt);
                if (p.y <= groundY && vel.y < 0f)
                {
                    p.y = groundY;
                    bounces++;
                    OnLanded?.Invoke(this, bounces);
                    if (bounces == 1)
                        vel = new Vector2(vel.x * 0.4f,
                                          -vel.y * 0.35f);
                    else { Landed = true; vel = Vector2.zero; }
                }
                transform.position = p;
            }
            else
            {
                var p = transform.position;
                p.y = groundY + Mathf.Sin(age * 3.9f) * 0.06f;
                transform.position = p;
            }
            ringSr.transform.Rotate(0f, 0f, 90f * dt);
            // walk-over pickup, active hero only (buddy must not
            // vacuum it up, same rule as weapon pickups)
            foreach (var motor in HeroFinder2D.Motors)
            {
                if (!motor.isActive) continue;
                if (Vector2.Distance(motor.transform.position
                                     + Vector3.up * 0.8f,
                                     transform.position) < 0.85f)
                {
                    Active = false;
                    gameObject.SetActive(false);
                    OnPicked?.Invoke(this);
                    break;
                }
            }
        }
    }

}
