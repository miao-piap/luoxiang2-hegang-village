using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Wires breakables + drops + bell shards together: material
    /// sfx with the audio manifest anti-noise rules (same-frame
    /// caps, per-prop 60ms hit cooldown, no flesh/metal stacking -
    /// melee simply never fires OnHitDetailed for props), shard
    /// pool, supply drops that heal both heroes a little, and the
    /// Q12 bell-shard loop: shard -> HUD fly -> slot lands; the
    /// 3rd landing starts the clear-heart chime and the stun /
    /// heal / ring land on its 0.36s big-bell point. Copper key
    /// and goblin flyer are scene decor now (builder-placed, no
    /// pickup, no count, no HUD slot).
    public class BreakablesDirector2D : MonoBehaviour
    {
        public Hud2D hud;
        public Sprite supplyGlow, supplyRing;
        [Header("Q12 bell shards (builder-assigned)")]
        public Sprite shardPickupSprite, shardGlowSprite;
        public Sprite[] bellRingFrames;      // AwakeBellFull_Ring 1-3
        public Sprite[] healSparkleFrames;   // HealSparkle 1-3
        public int decorCount;               // key/flyer decor placed

        public int BreakableCount { get; private set; }
        public int BrokenCount { get; private set; }
        public int SupplyDropped { get; private set; }
        public int SupplyPicked { get; private set; }
        public int CollectibleTotal { get; private set; }
        readonly Dictionary<CollectibleKind, int> collected =
            new Dictionary<CollectibleKind, int>();
        public int CollectedOf(CollectibleKind k) =>
            collected.TryGetValue(k, out int n) ? n : 0;
        /// Shards landed in the current 3-shard cycle (0-2;
        /// the 3rd triggers and resets to 0).
        public int BellCycle { get; private set; }
        public int BellFullCount { get; private set; }
        public float BellFullStartedAt { get; private set; } = -99f;
        public float BellFullAppliedAt { get; private set; } = -99f;
        public int EliteShardDrops { get; private set; }
        public int WaterJarShardDrops { get; private set; }
        public bool BellArtAssigned => shardPickupSprite != null
            && bellRingFrames != null && bellRingFrames.Length == 3
            && healSparkleFrames != null
            && healSparkleFrames.Length == 3;

        readonly List<BreakableShard2D> shardPool =
            new List<BreakableShard2D>();
        readonly List<DropPickup2D> dropPool =
            new List<DropPickup2D>();
        readonly Dictionary<Breakable2D, float> lastHitSfxAt =
            new Dictionary<Breakable2D, float>();
        HeroHealth2D[] heroes;
        readonly List<Collectible2D> shardDropPool =
            new List<Collectible2D>();
        SpriteRenderer ringSr;
        readonly SpriteRenderer[] healSrs = new SpriteRenderer[2];
        bool waterJarShardGiven;

        SpriteRenderer MakeFxRenderer(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }
        int frameBreakSfx, frameHitSfx, framePopSfx, frameLandSfx;
        int sfxFrame = -1;

        void Awake()
        {
            heroes = FindObjectsByType<HeroHealth2D>(
                FindObjectsSortMode.None);
            var props = FindObjectsByType<Breakable2D>(
                FindObjectsSortMode.None);
            BreakableCount = props.Length;
            foreach (var p in props) p.OnDamaged += HandleDamaged;
            var items = FindObjectsByType<Collectible2D>(
                FindObjectsSortMode.None);
            CollectibleTotal = items.Length;
            int keys = 0, flyers = 0, bells = 0;
            foreach (var c in items)
            {
                c.OnCollected += HandleCollected;
                if (c.kind == CollectibleKind.CopperKey) keys++;
                else if (c.kind == CollectibleKind.GoblinFlyer) flyers++;
                else bells++;
            }
            // Q12: HUD is exactly 3 shard slots; key/flyer decor
            // never counts (placed shards may exceed 3 over a run
            // via elite drops - the cycle resets on trigger)
            hud?.SetCollectTotals(0, 0, 3);
            if (hud != null) hud.OnCollectLanded += HandleSlotLanded;
            for (int i = 0; i < 40; i++)
            {
                var go = new GameObject("BreakShard" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<SpriteRenderer>();
                shardPool.Add(go.AddComponent<BreakableShard2D>());
            }
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("SupplyDrop" + i);
                go.transform.SetParent(transform, false);
                var drop = go.AddComponent<DropPickup2D>();
                drop.glowSprite = supplyGlow;
                drop.ringSprite = supplyRing;
                drop.OnLanded += HandleDropLanded;
                drop.OnPicked += HandleDropPicked;
                dropPool.Add(drop);
            }
            // pooled shard drops (elite / water-jar sources)
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("BellShardDrop" + i);
                go.transform.SetParent(transform, false);
                var item = go.AddComponent<Collectible2D>();
                item.kind = CollectibleKind.AwakeBellShard;
                item.pickupSprite = shardPickupSprite;
                item.glowSprite = shardGlowSprite;
                item.OnCollected += HandleCollected;
                go.SetActive(false);
                shardDropPool.Add(item);
            }
            ringSr = MakeFxRenderer("BellFullRing", 85);
            for (int i = 0; i < 2; i++)
                healSrs[i] = MakeFxRenderer("HealSparkle" + i, 86);
            Debug.Log($"[Slice] breakables={BreakableCount} "
                      + $"collectibles={CollectibleTotal} "
                      + $"(key {keys} flyer {flyers} bell {bells})");
        }

        void ResetFrameCaps()
        {
            if (sfxFrame == Time.frameCount) return;
            sfxFrame = Time.frameCount;
            frameBreakSfx = frameHitSfx = framePopSfx = frameLandSfx = 0;
        }

        static SfxKind HitKind(BreakableKind k) => k switch
        {
            BreakableKind.WoodBarrel => SfxKind.BreakWoodBarrelHit,
            BreakableKind.WaterBarrier => SfxKind.BreakWaterBarrierHit,
            BreakableKind.HayBale => SfxKind.BreakHayBaleHit,
            BreakableKind.Cardboard => SfxKind.BreakCardboardHit,
            BreakableKind.WoodCrate => SfxKind.BreakWoodCrateHit,
            BreakableKind.GrainSacks => SfxKind.BreakHayBaleHit,
            _ => SfxKind.BreakWineJarHit,   // wine jar + water jar
        };

        static SfxKind BreakKind(BreakableKind k) => k switch
        {
            BreakableKind.WoodBarrel => SfxKind.BreakWoodBarrelBreak,
            BreakableKind.WaterBarrier => SfxKind.BreakWaterBarrierBreak,
            BreakableKind.HayBale => SfxKind.BreakHayBaleBreak,
            BreakableKind.Cardboard => SfxKind.BreakCardboardBreak,
            BreakableKind.WoodCrate => SfxKind.BreakWoodCrateBreak,
            BreakableKind.GrainSacks => SfxKind.BreakHayBaleBreak,
            _ => SfxKind.BreakWineJarBreak,
        };

        void HandleDamaged(Breakable2D prop, int dir, bool broke)
        {
            ResetFrameCaps();
            var sfx = SfxPlayer2D.Instance;
            if (!broke)
            {
                bool cooled = !lastHitSfxAt.TryGetValue(prop, out float at)
                              || Time.time - at >= 0.06f;
                if (cooled && frameHitSfx < 2)
                {
                    sfx?.Play(HitKind(prop.kind));
                    frameHitSfx++;
                    lastHitSfxAt[prop] = Time.time;
                }
                return;
            }
            BrokenCount++;
            if (frameBreakSfx < 2)
            {
                sfx?.Play(BreakKind(prop.kind));
                frameBreakSfx++;
            }
            SpawnShards(prop, dir);
            // reveal anything hidden behind this prop
            foreach (var c in FindObjectsByType<Collectible2D>(
                         FindObjectsSortMode.None))
                if (c.revealFrom == prop) c.Reveal();
            // Q12: the big water jar always hides a bell shard
            if (prop.kind == BreakableKind.WaterJar
                && !waterJarShardGiven)
            {
                waterJarShardGiven = true;
                WaterJarShardDrops++;
                SpawnShardDrop(prop.transform.position
                               + Vector3.up * 0.55f);
            }
            // supply drop: guaranteed spots teach the loop, the
            // rest roll the manifest chance; no drop = no pop sfx
            if (prop.guaranteedDrop
                || UnityEngine.Random.value < prop.dropChance)
                SpawnSupply(prop, dir);
        }

        void SpawnShards(Breakable2D prop, int dir)
        {
            if (prop.shardSprites == null) return;
            var from = prop.transform.position
                       + Vector3.up * 0.42f;
            foreach (var sprite in prop.shardSprites)
            {
                if (sprite == null) continue;
                BreakableShard2D shard = null;
                foreach (var s in shardPool)
                    if (!s.Active) { shard = s; break; }
                if (shard == null) return;   // pool cap, stay smooth
                float ang = UnityEngine.Random.Range(25f, 55f)
                            * Mathf.Deg2Rad;
                float speed = UnityEngine.Random.Range(
                    prop.shardSpeedMin, prop.shardSpeedMax);
                var vel = new Vector2(
                    dir * Mathf.Cos(ang) * speed
                    + UnityEngine.Random.Range(-0.5f, 0.5f),
                    Mathf.Sin(ang) * speed);
                shard.Launch(sprite, from, vel,
                    UnityEngine.Random.Range(-prop.shardSpin,
                                             prop.shardSpin),
                    prop.shardGravityMul, prop.shardBounce,
                    prop.shardLife, prop.transform.position.y);
            }
        }

        void SpawnSupply(Breakable2D prop, int dir) =>
            SpawnSupplyAt(prop.transform.position
                          + Vector3.up * 0.45f, dir,
                          prop.transform.position.y);

        /// Supply pop at a world spot (door first-open reward).
        public void SpawnSupplyAt(Vector3 from, int dir = 1,
                                  float floorY = 0f)
        {
            foreach (var drop in dropPool)
            {
                if (drop.Active) continue;
                drop.Launch(from, dir, floorY);
                SupplyDropped++;
                ResetFrameCaps();
                if (framePopSfx < 1)
                {
                    SfxPlayer2D.Instance?.Play(SfxKind.DropPop);
                    framePopSfx++;
                }
                return;
            }
        }

        /// Elite down (guard / hoe farmer, wired by bootstrap):
        /// guaranteed bell shard drop (Q12 drop source).
        public void OnEliteDown(Luo2.Rig2D.Npc2D npc)
        {
            if (npc == null || !npc.IsElite) return;
            EliteShardDrops++;
            SpawnShardDrop(npc.transform.position
                           + Vector3.up * 0.55f);
        }

        void SpawnShardDrop(Vector3 pos)
        {
            foreach (var item in shardDropPool)
            {
                if (item.gameObject.activeSelf && !item.Collected)
                    continue;
                item.transform.position = pos;
                item.gameObject.SetActive(true);   // Awake on 1st use
                item.ResetForDrop(pos);
                return;
            }
        }

        /// Test staging: one shard through the real fly->land
        /// path (same code the world pickup ends in).
        public void GrantShardForTest() =>
            hud?.StartCollectFly(CollectibleKind.AwakeBellShard,
                new Vector2(Screen.width / 2f,
                            Screen.height / 2f));

        void HandleDropLanded(DropPickup2D drop, int bounce)
        {
            ResetFrameCaps();
            if (frameLandSfx >= 1) return;
            frameLandSfx++;
            // first touch normal, small second bounce higher+softer
            // (pitch only - pool has no per-play volume override)
            SfxPlayer2D.Instance?.Play(SfxKind.DropLand,
                                       bounce > 1 ? 1.15f : 0f);
        }

        void HandleDropPicked(DropPickup2D drop)
        {
            SupplyPicked++;
            SfxPlayer2D.Instance?.Play(SfxKind.DropPickup);
            foreach (var h in heroes)
                if (h != null && !h.IsDown)
                {
                    h.hp = Mathf.Min(h.maxHp, h.hp + drop.healAmount);
                }
            Debug.Log("[Slice] supply picked, heroes +"
                      + drop.healAmount + " hp");
        }

        void HandleCollected(Collectible2D item)
        {
            collected[item.kind] = CollectedOf(item.kind) + 1;
            var sfx = SfxPlayer2D.Instance;
            sfx?.Play(SfxKind.CollectBellShard);
            sfx?.Play(SfxKind.CollectFlyHud);
            Vector2 screen = new Vector2(Screen.width / 2f,
                                         Screen.height / 2f);
            var cam = Camera.main;
            if (cam != null)
            {
                var sp = cam.WorldToScreenPoint(item.transform.position);
                screen = new Vector2(sp.x, Screen.height - sp.y);
            }
            hud?.StartCollectFly(item.kind, screen);
            Debug.Log("[Slice] collectible " + item.kind
                      + " -> HUD");
        }

        void HandleSlotLanded(CollectibleKind kind)
        {
            SfxPlayer2D.Instance?.Play(SfxKind.CollectSlotConfirm);
            if (kind != CollectibleKind.AwakeBellShard) return;
            BellCycle++;
            if (BellCycle >= 3)
            {
                BellCycle = 0;
                StartCoroutine(BellFullCo());
            }
        }

        /// Q12 clear-heart: chime starts the frame the 3rd shard
        /// lands; stun + heal + ring land on the clip's 0.36s
        /// big-bell point (three small bells are the warning).
        IEnumerator BellFullCo()
        {
            BellFullStartedAt = Time.time;
            SfxPlayer2D.Instance?.Play(SfxKind.CollectBellFull);
            SfxPlayer2D.Instance?.DuckAmbient(1.2f);
            yield return new WaitForSeconds(0.36f);
            BellFullAppliedAt = Time.time;
            BellFullCount++;
            int stunned = 0;
            foreach (var npc in FindObjectsByType<Luo2.Rig2D.Npc2D>(
                         FindObjectsSortMode.None))
                if (!npc.IsDown) { npc.ApplyBellStun(2f); stunned++; }
            var boss = FindFirstObjectByType<BossHeShangSheng2D>();
            if (boss != null && boss.ApplyBellStun(2f)) stunned++;
            foreach (var h in heroes)
                if (h != null && !h.IsDown)
                    h.hp = Mathf.Min(h.maxHp,
                                     h.hp + h.maxHp * 0.2f);
            hud?.ResetBellShown();
            Debug.Log($"[Slice] bell full: stunned={stunned} "
                      + "heroes +20% hp");
            StartCoroutine(BellRingCo());
        }

        IEnumerator BellRingCo()
        {
            // ring on the active hero: 1.5u -> 7u over 3 frames
            Transform anchor = null;
            foreach (var m in HeroFinder2D.Motors)
                if (m.isActive) anchor = m.transform;
            if (ringSr != null && bellRingFrames != null)
            {
                ringSr.enabled = true;
                for (int i = 0; i < bellRingFrames.Length; i++)
                {
                    ringSr.sprite = bellRingFrames[i];
                    float scale = Mathf.Lerp(0.75f, 3.5f,
                        i / (float)Mathf.Max(1,
                            bellRingFrames.Length - 1));
                    ringSr.transform.localScale =
                        Vector3.one * scale;
                    if (anchor != null)
                        ringSr.transform.position =
                            anchor.position + Vector3.up * 0.9f;
                    var c = Color.white;
                    c.a = i == bellRingFrames.Length - 1 ? 0.55f : 1f;
                    ringSr.color = c;
                    yield return new WaitForSeconds(0.12f);
                }
                ringSr.enabled = false;
            }
            // heal sparkle on both heroes, same beat
            if (healSparkleFrames != null)
            {
                for (int i = 0; i < healSparkleFrames.Length; i++)
                {
                    for (int h = 0; h < heroes.Length && h < 2; h++)
                    {
                        if (heroes[h] == null) continue;
                        healSrs[h].sprite = healSparkleFrames[i];
                        healSrs[h].enabled = true;
                        healSrs[h].transform.position =
                            heroes[h].transform.position
                            + Vector3.up * 0.9f;
                        healSrs[h].transform.localScale =
                            Vector3.one * 0.8f;
                    }
                    yield return new WaitForSeconds(0.12f);
                }
                foreach (var sr in healSrs) sr.enabled = false;
            }
        }
    }
}
