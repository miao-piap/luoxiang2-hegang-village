using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// HeGang village: gate (region 3) -> inner village (region 4),
    /// built from assigned sprites only (manifests
    /// VILLAGE-GATE-ART-MANIFEST / VILLAGE-INNER-ART-MANIFEST).
    /// Layered backgrounds with gentle parallax anchored at the
    /// gate (far hills/rooftops, houses/house walls, power poles),
    /// ground strips, landmarks (paifang, shop, old locust tree,
    /// alley arch, ancestral hall), props and edge-only foreground.
    /// Standable platforms live in CityLevel2D (colliders + art);
    /// this component owns scenery. Crossing the paifang retires
    /// the street backdrop (sky stays) so the village reads clean.
    public class VillageLevel2D : MonoBehaviour
    {
        public string[] spriteNames;
        public Sprite[] sprites;
        public Transform streetBackground;
        public Transform heroTarget;   // active hero, set by bootstrap
        public float gateX = 43f;      // paifang centre
        public event Action OnEnteredVillage;
        /// Q09 interactive door (built in Build, wired by
        /// bootstrap: hoe guard unlock + first-open supply).
        public Door2D Door { get; private set; }
        public bool EnteredVillage { get; private set; }
        public int PlacedCount { get; private set; }

        readonly Dictionary<string, Sprite> byName =
            new Dictionary<string, Sprite>();
        readonly List<(Transform root, float factor)> parallax =
            new List<(Transform, float)>();

        void Awake()
        {
            if (spriteNames != null && sprites != null)
                for (int i = 0; i < Mathf.Min(spriteNames.Length,
                                              sprites.Length); i++)
                    if (sprites[i] != null)
                        byName[spriteNames[i]] = sprites[i];
            Build();
        }

        Sprite Get(string name)
        {
            if (byName.TryGetValue(name, out var sp)) return sp;
            Debug.LogError("[Village] missing sprite " + name);
            return null;
        }

        // Playable world ends at streetLength 104 (right wall
        // x106, camera maxX 100 + ~5.5 half-width). Scenery bands
        // must cover past the wall or the final-chapter arena
        // (x86-104) shows bare sky below the ground line - the
        // peach void in slice_59. One end constant for every
        // inner band so they can never drift apart again.
        const float WorldEndX = 107f;

        void Build()
        {
            // ---- parallax background bands (far -> near) ----
            // gate: far hills/fields, village houses, power poles
            TileBand("bg_far_hills_fields_tile", 34f, 66f, 0f, -115, 0.70f);
            TileBand("bg_village_houses_tile", 34f, 66f, 0f, -105, 0.85f);
            TileBand("bg_power_poles_tile", 36f, 64f, 0f, -95, 0.92f);
            // inner: far rooftops, house walls (overlap at the arch
            // so the transition has no hard seam); runs through
            // the final-chapter arena to the world end
            TileBand("bg_inner_far_rooftops_tile", 56f, WorldEndX, 0f, -114, 0.70f);
            TileBand("bg_inner_house_wall_tile", 56f, WorldEndX, 0f, -104, 0.85f);
            // ground strips: pivot on the top edge = ground line y0
            TileBand("bg_village_ground_tile", 36f, 64f, 0f, -35, 1f);
            TileBand("bg_inner_ground_tile", 60f, WorldEndX, 0f, -34, 1f);
            // second row fills below the ground line to screen edge
            TileBand("bg_village_ground_tile", 36f, 64f, -0.99f, -36, 1f);
            TileBand("bg_inner_ground_tile", 60f, WorldEndX, -0.99f, -35, 1f);
            // hanging strings stay above the fight band
            TileBand("prop_lamp_string_tile", 39f, 61f, 4.7f, -70, 1f);
            TileBand("prop_clothesline_tile", 61f, 77f, 4.5f, -70, 1f);

            // ---- village gate landmarks + props ----
            Place("prop_stone_bollard", 39.6f, 0f, -15);
            Place("prop_stone_lion", 40.7f, 0f, -55);
            // Q07: paifang front/back layers (C4) - hero passes
            // left pillar in front, centre lantern over his
            // head, right pillar behind him. No baked plaque
            // text exists, so no program lettering to re-layer;
            // the lantern pair at the gate drops to -16 so the
            // front layer (58) never slices it.
            Place("landmark_paifang_back", gateX, 0f, -60);
            Place("landmark_paifang_front", gateX, 0f, 58);
            Place("prop_stone_lion", 45.3f, 0f, -55, flip: true);
            Place("prop_stone_bollard", 46.1f, 0f, -15);
            Place("prop_notice_board", 47f, 0f, -55);
            Place("prop_veg_basket", 48.4f, 0f, -15);
            Place("landmark_village_shop", 51f, 0f, -60);
            // prop_water_jar at 53.9 is a breakable now
            // (SliceSceneBuilder.BuildBreakables, same spot)
            Place("landmark_old_locust_tree", 56.8f, 0f, -60);
            Place("prop_red_lantern_pair", gateX, 3.2f, -16);
            Place("prop_red_lantern_pair", 56.8f, 3.5f, -15);
            Place("prop_red_lantern", 48.9f, 2.7f, -15);
            // firecracker strings are interactive now (Q06,
            // placed in BuildFirecrackers below)
            Place("fg_locust_branch", 40.5f, 5.6f, 5, alpha: 0.95f);
            Place("fg_locust_branch", 58.5f, 5.6f, 5,
                  flip: true, alpha: 0.95f);

            // ---- inner village landmarks + props ----
            Place("mid_alley_arch", 60.8f, 0f, -60);
            Place("prop_chili_corn_string", 62.2f, 3.5f, -15);
            Place("prop_bicycle", 63.4f, 0f, -15);
            Place("prop_stone_table_stools", 66f, 0f, -55);
            BuildDoor(68.6f);
            Place("prop_window_lattice_unit", 71.6f, 2.3f, -58);
            // prop_grain_sacks at 73.6 is a breakable now
            // (SliceSceneBuilder.BuildBreakables, same spot)
            Place("prop_window_lattice_unit", 75.8f, 2.5f, -58);
            Place("prop_chili_corn_string", 77.2f, 3.6f, -15);
            Place("prop_kitchen_chimney", 76.8f, 3.1f, -58);
            Place("landmark_ancestral_hall", 82.2f, 0f, -60);
            Place("prop_red_lantern_pair", 82.2f, 3.3f, -15);
            // Foreground frames the edges at order 5: in front of
            // scenery/props, behind character parts (10+), so a
            // hero passing the pillar/bamboo never clips behind it.
            Place("fg_bamboo_edge", 58.7f, 0f, 5, alpha: 0.95f);
            Place("fg_eave_corner", 62f, 5.7f, 5, alpha: 0.95f);
            Place("fg_wall_pillar", 78.6f, 0f, 5, alpha: 0.95f);
            Place("fg_eave_corner", 85.5f, 5.7f, 5,
                  flip: true, alpha: 0.95f);
            Place("fg_bamboo_edge", 87.6f, 0f, 5,
                  flip: true, alpha: 0.95f);
            // final-chapter arena dressing (x86-104): same prop
            // set as the inner village so the extended ground
            // does not read as an empty corridor
            Place("prop_red_lantern_pair", 93f, 3.3f, -15);
            Place("prop_stone_lion", 97.5f, 0f, -55);
            Place("prop_stone_bollard", 98.6f, 0f, -15);
            Place("prop_red_lantern_pair", 102f, 3.3f, -15);
            Place("fg_bamboo_edge", 104.5f, 0f, 5,
                  flip: true, alpha: 0.95f);

            // stone steps lower treads (manifest collision hints):
            // top tread is a CityLevel platform, these two one-way
            // boxes make the staircase actually climbable
            BuildFirecrackers();
            StepBox(77.3f, 0.37f, 1.3f);
            StepBox(78.1f, 0.74f, 1.3f);
            Debug.Log($"[Village] scenery placed: {PlacedCount} sprites");
        }

        // Q09: couplet door, closed/locked at start; frames and
        // lock icon come from the auto-loaded village sprite
        // table (VillageInner), same canvas/pivot, swap in place
        void BuildDoor(float x)
        {
            var go = new GameObject("VillageDoor");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(x, 0f, 0f);
            Door = go.AddComponent<Door2D>();
            Door.closedSprite = Get("prop_door_couplet_closed");
            Door.halfSprite = Get("prop_door_couplet_blank");
            Door.openSprite = Get("prop_door_couplet_open");
            Door.lockIconSprite = Get("prop_door_lock_icon");
            Door.startLocked = true;
            PlacedCount++;
        }

        // Q06: 5 ignitable strings, bottom tip 2.4-2.7u off
        // the ground (Xia double-jump air attack / ranged
        // only): over the dancer pair, street-end delivery
        // corner, paifang gate, village shop, inner plaza.
        void BuildFirecrackers()
        {
            var fuse = new[]
            {
                Get("fx_firecracker_fuse_01"),
                Get("fx_firecracker_fuse_02"),
                Get("fx_firecracker_fuse_03"),
            };
            var burst = new Sprite[6];
            for (int i = 0; i < 6; i++)
                burst[i] = Get("fx_firecracker_burst_0" + (i + 1));
            var spots = new[]
            {
                (11f, 2.5f), (32.5f, 2.6f), (41.3f, 2.4f),
                (53.2f, 2.5f), (73.2f, 2.6f),
            };
            foreach (var (x, bottom) in spots)
            {
                var go = new GameObject("Firecracker_" + x);
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(
                    x, bottom + Firecracker2D.StringHeight, 0f);
                var fc = go.AddComponent<Firecracker2D>();
                fc.Init(Get("prop_firecracker_string"), fuse, burst,
                        Get("prop_firecracker_string_burnt"),
                        Get("prop_firecracker_debris"));
                PlacedCount++;
            }
        }

        void TileBand(string name, float xFrom, float xTo, float y,
                      int order, float factor)
        {
            var sprite = Get(name);
            if (sprite == null) return;
            var root = new GameObject("VillageBand_" + name);
            root.transform.SetParent(transform, false);
            if (factor < 1f) parallax.Add((root.transform, factor));
            float w = sprite.bounds.size.x;
            for (float x = xFrom; x < xTo; x += w)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(x + w * 0.5f, y, 0f);
                go.transform.localScale = new Vector3(1.01f, 1f, 1f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.sortingOrder = order;
                PlacedCount++;
            }
        }

        void Place(string name, float x, float y, int order,
                   bool flip = false, float alpha = 1f)
        {
            var sprite = Get(name);
            if (sprite == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(x, y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            sr.flipX = flip;
            if (alpha < 1f) sr.color = new Color(1f, 1f, 1f, alpha);
            PlacedCount++;
        }

        void StepBox(float x, float topY, float width)
        {
            var go = new GameObject("StoneStep");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(x, topY - 0.14f, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(width, 0.28f);
            var eff = go.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true;
            col.usedByEffector = true;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                float camX = cam.transform.position.x;
                foreach (var (root, factor) in parallax)
                {
                    // anchored at the gate: no shift while the
                    // street/boss arena is on screen, gentle drift
                    // afterwards so far layers move slower
                    float shift = Mathf.Max(0f, camX - 40f)
                                  * (1f - factor);
                    root.position = new Vector3(shift, 0f, 0f);
                }
            }
            if (!EnteredVillage && heroTarget != null
                && heroTarget.position.x > gateX)
            {
                EnteredVillage = true;
                // street backdrop retires at the paifang; sky stays
                if (streetBackground != null)
                    foreach (Transform child in streetBackground)
                        if (child.name != "Sky")
                            child.gameObject.SetActive(false);
                OnEnteredVillage?.Invoke();
                Debug.Log("[Village] entered through the paifang");
            }
        }
    }
}
