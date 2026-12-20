using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// HeGang village gameplay layer: gate (region 3) -> inner
    /// village (region 4) -> final arena. Scenery is modeled
    /// 2.5D geometry (DioramaVillageBuilder, unified with the
    /// street); standable platform colliders live in
    /// CityLevel2D. This component owns the interactive objects
    /// (door, firecrackers, stone steps) and crossing the
    /// paifang retires the street backdrop (sky stays).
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

        void Build()
        {
            // Scenery is modeled 2.5D geometry now
            // (DioramaVillageBuilder: paifang, brick houses,
            // ancestral hall, final bell tower), unified with
            // the street diorama. This component owns only the
            // interactive village objects: couplet door,
            // firecracker strings and the climbable stone steps.
            BuildDoor(68.6f);
            BuildFirecrackers();
            StepBox(77.3f, 0.37f, 1.3f);
            StepBox(78.1f, 0.74f, 1.3f);
            Debug.Log($"[Village] interactive objects: {PlacedCount}");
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
