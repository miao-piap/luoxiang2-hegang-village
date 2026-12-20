using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Pooled flying shard (pre-authored fragment sprite, manual
    /// ballistic flight, one small ground bounce, fade out).
    public class BreakableShard2D : MonoBehaviour
    {
        SpriteRenderer sr;
        Vector2 vel;
        float spin, gravityMul, bounce, life, age, groundY;
        int bouncesLeft;
        public bool Active { get; private set; }

        void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            sr.sortingOrder = 60;
            gameObject.SetActive(false);
        }

        public void Launch(Sprite sprite, Vector3 from, Vector2 velocity,
                           float spinDeg, float gravity, float bounceMul,
                           float lifeSeconds, float floorY)
        {
            sr.sprite = sprite;
            sr.color = Color.white;
            transform.position = from;
            transform.localRotation = Quaternion.Euler(
                0f, 0f, UnityEngine.Random.Range(0f, 360f));
            vel = velocity;
            spin = spinDeg;
            gravityMul = gravity;
            bounce = bounceMul;
            life = lifeSeconds;
            groundY = floorY + 0.08f;
            bouncesLeft = bounceMul > 0f ? 2 : 0;
            age = 0f;
            Active = true;
            gameObject.SetActive(true);
        }

        void Update()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            age += dt;
            vel.y -= 14f * gravityMul * dt;
            var p = transform.position + (Vector3)(vel * dt);
            if (p.y < groundY && vel.y < 0f)
            {
                p.y = groundY;
                if (bouncesLeft > 0 && Mathf.Abs(vel.y) > 1.2f)
                {
                    vel.y = -vel.y * bounce;
                    vel.x *= 0.6f;
                    spin *= 0.5f;
                    bouncesLeft--;
                }
                else { vel = Vector2.zero; spin = 0f; }
            }
            transform.position = p;
            transform.Rotate(0f, 0f, spin * dt);
            float fade = life - age;
            if (fade < 0.35f)
                sr.color = new Color(1f, 1f, 1f,
                                     Mathf.Clamp01(fade / 0.35f));
            if (age >= life)
            {
                Active = false;
                gameObject.SetActive(false);
            }
        }
    }

}
