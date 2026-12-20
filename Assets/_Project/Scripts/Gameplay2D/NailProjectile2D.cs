using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Nail-gun projectile (Xia's ranged weapon, earned by pickup
    /// on the inner-village roof, never owned at start). Manual
    /// straight flight like the delivery meal box, but fast and
    /// flat: it pins villagers in place (NailStuck visual + stun
    /// window for Luo to cash in), chips the boss, cracks props,
    /// and sticks into walls/platforms as a temporary one-way
    /// foothold. Sprites: Art2D/Weapons/NailProjectile + NailStuck.
    public class NailProjectile2D : MonoBehaviour
    {
        public MeleeCombat2D owner;
        public Sprite stuckSprite;
        public float damage = 13f;
        public float poiseDamage = 8f;
        public int comboStep;
        public Vector2 velocity = new Vector2(17f, 0f);
        public float maxRange = 7.5f;
        public float pinDuration = 1.1f;

        static readonly Collider2D[] HitBuffer = new Collider2D[16];
        float travelled;
        bool done;

        void Update()
        {
            if (done) return;
            float dt = Time.deltaTime;
            Vector3 step = (Vector3)(velocity * dt);
            transform.position += step;
            travelled += step.magnitude;
            if (velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Euler(0f, 0f,
                    Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
            if (travelled >= maxRange || transform.position.y < 0.05f)
            {
                Stick(transform.position, null, foothold: false);
                return;
            }
            int n = Physics2D.OverlapCircleNonAlloc(
                transform.position, 0.3f, HitBuffer);
            for (int i = 0; i < n; i++)
            {
                var col = HitBuffer[i];
                if (col == null || col.isTrigger) continue;
                // never hit either hero (shooter or buddy)
                if (col.GetComponentInParent<HeroMotor2D>() != null)
                    continue;
                int dir = velocity.x >= 0f ? 1 : -1;
                var npc = col.GetComponentInParent<Npc2D>();
                if (npc != null)
                {
                    if (npc.IsDown) continue;
                    var result = npc.TakeHit(damage, dir, false,
                                             comboStep, poiseDamage);
                    bool pinned = !npc.IsDown;
                    if (pinned) npc.ApplyPin(pinDuration);
                    Stick(transform.position, npc.transform,
                          foothold: false, pinDuration);
                    owner?.NotifyNailHit(npc.gameObject, damage,
                                         result, transform.position,
                                         pinned);
                    return;
                }
                var boss = col.GetComponentInParent<BossHeShangSheng2D>();
                if (boss != null)
                {
                    if (boss.IsDown || !boss.IsActive) continue;
                    boss.TakeHit(damage, dir, false, comboStep,
                                 poiseDamage);
                    // boss is too heavy to pin: poise still chews
                    Stick(transform.position, boss.transform,
                          foothold: false, pinDuration);
                    owner?.NotifyNailHit(boss.gameObject, damage,
                        VillagerHitResult.Landed, transform.position,
                        pinned: false);
                    return;
                }
                var prop = col.GetComponentInParent<Breakable2D>();
                if (prop != null)
                {
                    if (prop.IsBroken) continue;
                    prop.TakeHit(damage, dir);
                    Stick(transform.position, null, foothold: false,
                          1.2f);
                    SfxPlayer2D.Instance?.Play(SfxKind.NailGunPinWall);
                    owner?.NotifyNailHit(prop.gameObject, damage,
                        VillagerHitResult.Landed, transform.position,
                        pinned: false);
                    return;
                }
                // wall / platform / ground: stick as a foothold
                Stick(transform.position, null,
                      foothold: transform.position.y > 0.35f, 2.5f);
                SfxPlayer2D.Instance?.Play(SfxKind.NailGunPinWall);
                return;
            }
        }

        /// Leave the NailStuck visual behind (parented to a pinned
        /// villager so it rides him), then remove the projectile.
        void Stick(Vector3 pos, Transform parent, bool foothold,
                   float life = 2.5f)
        {
            if (done) return;
            done = true;
            if (stuckSprite != null)
            {
                var go = new GameObject("NailStuck");
                go.transform.position = pos;
                if (parent != null) go.transform.SetParent(parent, true);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = stuckSprite;
                sr.sortingOrder = 66;
                go.transform.localScale = Vector3.one * 0.55f;
                if (foothold && parent == null)
                {
                    // temporary one-way foothold: jump up through,
                    // land on the nail (manifest: 钉墙当临时落脚)
                    var col = go.AddComponent<BoxCollider2D>();
                    col.size = new Vector2(1.1f, 0.14f);
                    col.offset = new Vector2(0f, -0.1f);
                    var eff = go.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    col.usedByEffector = true;
                }
                Destroy(go, life);
            }
            Destroy(gameObject);
        }
    }
}
