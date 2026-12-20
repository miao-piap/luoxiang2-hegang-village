using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// One smashable prop (manifests BREAKABLES-ART /
    /// BREAKABLES-EXTRA-ART): pre-authored intact -> cracked ->
    /// debris sprites on the same ground pivot, swapped in place
    /// (standard authored-break approach, no runtime fracture).
    /// It takes hits through the same melee overlap query as
    /// enemies (MeleeCombat2D.Strike), never blocks the hero
    /// except the water barrier, and leaves debris on the ground
    /// so the player can see "already smashed here".
    [RequireComponent(typeof(SpriteRenderer))]
    [RequireComponent(typeof(BoxCollider2D))]
    public class Breakable2D : MonoBehaviour
    {
        public BreakableKind kind;
        public float maxHp = 15f;
        public Sprite intactSprite, crackedSprite, debrisSprite;
        public Sprite[] shardSprites;
        public Vector2 colliderSize = new Vector2(0.7f, 0.75f);
        public Vector2 colliderOffset = new Vector2(0f, 0.38f);
        public bool blocksMovement;          // water barrier only
        public float dropChance = 0.4f;      // small supply chance
        public bool guaranteedDrop;
        // shard flight per material (manifest table)
        public float shardSpeedMin = 3.2f, shardSpeedMax = 5f;
        public float shardGravityMul = 1f, shardSpin = 480f;
        public float shardBounce = 0.35f, shardLife = 1.2f;

        public float Hp { get; private set; }
        public BreakableState State { get; private set; }
        public bool IsBroken => State == BreakableState.Broken;
        /// (prop, hitDir, brokeNow) - director plays sfx / shards /
        /// drops; hit sfx only when not breaking (manifest).
        public event Action<Breakable2D, int, bool> OnDamaged;

        SpriteRenderer sr;
        BoxCollider2D col;
        float wobbleT = -1f;
        int wobbleDir = 1;
        float flashT;

        void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            col = GetComponent<BoxCollider2D>();
            Hp = maxHp;
            State = BreakableState.Intact;
            sr.sprite = intactSprite;
            sr.sortingOrder = -5;   // in front of scenery, behind heroes
            col.size = colliderSize;
            col.offset = colliderOffset;
            col.isTrigger = !blocksMovement;
        }

        /// Returns true when the hit landed (combo counts).
        public bool TakeHit(float damage, int hitDir)
        {
            if (IsBroken || damage <= 0f) return false;
            Hp -= damage;
            wobbleT = 0f;
            wobbleDir = hitDir >= 0 ? 1 : -1;
            flashT = 0.06f;         // manifest: 0.06s flash + wobble
            bool broke = Hp <= 0f;
            if (broke)
            {
                State = BreakableState.Broken;
                if (debrisSprite != null)
                {
                    sr.sprite = debrisSprite;
                }
                else if (crackedSprite != null)
                {
                    // cardboard / wood crate have no debris frame:
                    // flattened cracked remains stay on the ground
                    sr.sprite = crackedSprite;
                    transform.localScale = new Vector3(1.15f, 0.32f, 1f);
                }
                sr.sortingOrder = -10;  // debris under the fight
                col.enabled = false;    // debris never blocks
                transform.localRotation = Quaternion.identity;
            }
            else if (State == BreakableState.Intact
                     && Hp <= maxHp * 0.65f && crackedSprite != null)
            {
                State = BreakableState.Cracked;
                sr.sprite = crackedSprite;
            }
            OnDamaged?.Invoke(this, wobbleDir, broke);
            return true;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (flashT > 0f)
            {
                flashT -= dt;
                sr.color = flashT > 0f
                    ? new Color(1f, 0.82f, 0.55f) : Color.white;
            }
            if (wobbleT >= 0f && !IsBroken)
            {
                wobbleT += dt;
                float k = wobbleT / 0.12f;   // +-2deg, back in 0.12s
                if (k >= 1f)
                {
                    wobbleT = -1f;
                    transform.localRotation = Quaternion.identity;
                }
                else
                    transform.localRotation = Quaternion.Euler(
                        0f, 0f, -wobbleDir * 2f * Mathf.Sin(k * Mathf.PI));
            }
        }
    }

}
