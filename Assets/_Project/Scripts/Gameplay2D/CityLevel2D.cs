using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Modern-city street level, built from assigned sprites (no code-drawn
    /// art): parallax background layers, ground, vertical platforms
    /// (awnings / rooftops / stairs feel), street bounds.
    /// Place on an empty GameObject, assign sprites, it builds in Awake.
    /// Multiple backgrounds: assign several bg sprites, they tile along X.
    public class CityLevel2D : MonoBehaviour
    {
        [Header("Backgrounds (tile along X, far -> near)")]
        public Sprite[] backgroundSprites;
        public float backgroundY = 2.4f;
        public float backgroundScale = 2.6f;
        public float streetLength = 60f;
        [Header("Ground / platforms")]
        public Sprite groundSprite;
        public Sprite platformSprite;
        // per-platform art (AwningPlatforms manifest): sprite pivot
        // sits on the standable top edge, body hangs below it.
        // Parallel to platforms[]; empty = old stretched strip.
        public Sprite[] platformSprites;
        public bool[] platformFlipX;
        public Color groundTint = new Color(0.16f, 0.17f, 0.2f);
        // x, y, width - awnings and rooftops for vertical play
        public Vector3[] platforms =
        {
            new Vector3(4f, 1.6f, 3.2f), new Vector3(8.5f, 2.6f, 3.2f),
            new Vector3(13f, 1.6f, 3.2f), new Vector3(17.5f, 3.4f, 4f),
            new Vector3(22f, 2.2f, 3.2f), new Vector3(26.5f, 1.6f, 3.2f),
        };
        public bool buildOnAwake = true;

        void Awake() { if (buildOnAwake) Build(); }

        public void Build()
        {
            if (backgroundSprites != null)
            {
                for (int layer = 0; layer < backgroundSprites.Length; layer++)
                {
                    var sprite = backgroundSprites[layer];
                    if (sprite == null) continue;
                    // far layers sit higher, bigger and cooler = depth
                    float layerScale = backgroundScale * (1f + (backgroundSprites.Length - 1 - layer) * 0.35f);
                    float layerY = backgroundY + (backgroundSprites.Length - 1 - layer) * 0.8f;
                    float w = sprite.bounds.size.x * layerScale;
                    int tiles = Mathf.CeilToInt(streetLength / Mathf.Max(w, 0.1f)) + 1;
                    for (int i = 0; i < tiles; i++)
                    {
                        var go = new GameObject($"BG_L{layer}_{i}");
                        go.transform.SetParent(transform, false);
                        go.transform.position = new Vector3(i * w - layer * w * 0.37f, layerY, 5f + layer);
                        go.transform.localScale = Vector3.one * layerScale;
                        var sr = go.AddComponent<SpriteRenderer>();
                        sr.sprite = sprite;
                        sr.sortingOrder = -100 + layer * 10;
                        if (layer == 0) sr.color = new Color(0.62f, 0.70f, 0.88f); // far = cooler + hazier
                    }
                }
            }

            var ground = new GameObject("Ground");
            ground.transform.SetParent(transform, false);
            ground.transform.position = new Vector3(streetLength * 0.5f, -0.5f, 0f);
            var gcol = ground.AddComponent<BoxCollider2D>();
            gcol.size = new Vector2(streetLength + 20f, 1f);
            if (groundSprite != null)
            {
                var vis = new GameObject("GroundVisual");
                vis.transform.SetParent(ground.transform, false);
                vis.transform.localPosition = new Vector3(0f, -0.3f, 0f);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = groundSprite; sr.color = groundTint; sr.sortingOrder = -50;
                vis.transform.localScale = new Vector3(
                    (streetLength + 20f) / groundSprite.bounds.size.x,
                    1.6f / groundSprite.bounds.size.y, 1f);
            }

            for (int pi = 0; pi < platforms.Length; pi++)
            {
                var p = platforms[pi];
                var go = new GameObject("Platform");
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(p.x, p.y, 0f);
                var col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(p.z, 0.28f);
                // one-way: jump up through, land on top
                var eff = go.AddComponent<PlatformEffector2D>();
                eff.useOneWay = true;
                col.usedByEffector = true;
                var art = platformSprites != null
                          && pi < platformSprites.Length
                    ? platformSprites[pi] : null;
                if (art != null)
                {
                    // origin on collider top edge (y+0.14), scale x
                    // only; never squash the hanging body to 0.28
                    var vis = new GameObject("PlatformVisual");
                    vis.transform.SetParent(go.transform, false);
                    vis.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                    var sr = vis.AddComponent<SpriteRenderer>();
                    sr.sprite = art; sr.sortingOrder = -20;
                    sr.flipX = platformFlipX != null
                               && pi < platformFlipX.Length
                               && platformFlipX[pi];
                    if (art.name == "plat_drying_ground")
                    {
                        // The authored sprite is a solid top-down
                        // slab: hung from the platform top it reads
                        // as a floating grey board that ground
                        // characters clip through (slice_34). Show
                        // only its top strip (grain piles + edge)
                        // on two posts, open underneath, so the
                        // fight band stays readable. Sorting stays
                        // behind characters (parts order 10+) and
                        // in front of house landmarks (-55/-60).
                        var tex = art.texture;
                        float stripH = Mathf.Min(104f, tex.height);
                        var top = Sprite.Create(tex,
                            new Rect(0f, tex.height - stripH,
                                     tex.width, stripH),
                            new Vector2(0.5f, (stripH - 24f) / stripH),
                            art.pixelsPerUnit);
                        top.name = art.name + "_top";
                        sr.sprite = top;
                        vis.transform.localScale = new Vector3(
                            p.z / top.bounds.size.x, 1f, 1f);
                        var post = Sprite.Create(tex,
                            new Rect(tex.width * 0.47f, 32f, 24f,
                                     Mathf.Min(180f, tex.height - 64f)),
                            new Vector2(0.5f, 0.5f),
                            art.pixelsPerUnit);
                        float postH = Mathf.Max(0.2f, p.y - 0.02f);
                        foreach (float px in new[]
                                 { -p.z * 0.5f + 0.28f,
                                   p.z * 0.5f - 0.28f })
                        {
                            var leg = new GameObject("DryingPost");
                            leg.transform.SetParent(go.transform, false);
                            leg.transform.localPosition = new Vector3(
                                px, -postH * 0.5f - 0.02f, 0f);
                            leg.transform.localScale = new Vector3(
                                0.16f / post.bounds.size.x,
                                postH / post.bounds.size.y, 1f);
                            var lsr = leg.AddComponent<SpriteRenderer>();
                            lsr.sprite = post;
                            lsr.sortingOrder = -21;
                            lsr.color = new Color(0.42f, 0.36f, 0.32f);
                        }
                    }
                    else if (art.name.Contains("_tile"))
                    {
                        sr.drawMode = SpriteDrawMode.Tiled;
                        sr.size = new Vector2(p.z, art.bounds.size.y);
                    }
                    else if (art.name == "plat_well"
                             || art.name == "plat_haystack"
                             || art.name == "plat_tractor"
                             || art.name == "plat_tricycle_cart")
                    {
                        // manifest: whole piece, never stretched;
                        // collider is narrower than the art
                        vis.transform.localScale = Vector3.one;
                    }
                    else
                    {
                        vis.transform.localScale = new Vector3(
                            p.z / art.bounds.size.x, 1f, 1f);
                    }
                }
                else if (platformSprite != null)
                {
                    var vis = new GameObject("PlatformVisual");
                    vis.transform.SetParent(go.transform, false);
                    var sr = vis.AddComponent<SpriteRenderer>();
                    sr.sprite = platformSprite; sr.sortingOrder = -40;
                    vis.transform.localScale = new Vector3(
                        p.z / platformSprite.bounds.size.x,
                        0.28f / platformSprite.bounds.size.y, 1f);
                }
            }

            // street bounds so heroes cannot run off the world
            foreach (float x in new[] { -2f, streetLength + 2f })
            {
                var wall = new GameObject("Bound");
                wall.transform.SetParent(transform, false);
                wall.transform.position = new Vector3(x, 3f, 0f);
                wall.AddComponent<BoxCollider2D>().size = new Vector2(1f, 12f);
            }
        }
    }
}
