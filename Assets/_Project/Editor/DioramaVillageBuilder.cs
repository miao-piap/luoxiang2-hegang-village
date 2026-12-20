using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Modeled 2.5D HeGang village (gate -> inner -> final arena),
/// same unified dusk diorama style as the street
/// (DioramaStreetBuilder): all scenery is real geometry combined
/// per material, graded with the same desaturate+warm pass, root
/// tilted -14 degrees so ground/roof top faces read with depth
/// while characters stay upright sprites on the y=0 plane.
/// Replaces the flat village sprite bands/landmarks/props that
/// read as stickers next to the modeled street. Gameplay objects
/// (door, firecrackers, steps, colliders) stay in VillageLevel2D
/// / CityLevel2D; this builder owns scenery visuals only.
/// World layout: gate x36-58 (paifang 43), inner x58-86
/// (ancestral hall 82), final arena x86-108 (bell tower 100).
public static partial class DioramaVillageBuilder
{
    const string CombinedDir =
        "Assets/_Project/Art3D/Diorama/Combined";
    const string MaterialDir =
        "Assets/_Project/Art3D/Diorama/Materials";
    const float TiltDegrees = -14f;

    // village palette additions, same dusk family as the street
    static readonly Dictionary<string, Color> Palette =
        new Dictionary<string, Color>
    {
        { "tile_roof",    new Color(0.16f, 0.23f, 0.33f) },
        { "tile_ridge",   new Color(0.13f, 0.18f, 0.25f) },
        { "brick_red",    new Color(0.55f, 0.30f, 0.22f) },
        { "brick_dark",   new Color(0.42f, 0.24f, 0.19f) },
        { "plaster",      new Color(0.80f, 0.72f, 0.58f) },
        { "stone_grey",   new Color(0.50f, 0.52f, 0.54f) },
        { "stone_slab",   new Color(0.40f, 0.41f, 0.40f) },
        { "dirt",         new Color(0.33f, 0.25f, 0.17f) },
        { "hill_haze",    new Color(0.24f, 0.36f, 0.36f) },
        { "field_green",  new Color(0.32f, 0.46f, 0.24f) },
        { "field_gold",   new Color(0.72f, 0.56f, 0.24f) },
        { "banner_red",   new Color(0.66f, 0.16f, 0.12f) },
        { "lantern_red",  new Color(0.72f, 0.18f, 0.10f) },
        { "gold_trim",    new Color(0.80f, 0.60f, 0.22f) },
        { "bell_bronze",  new Color(0.45f, 0.36f, 0.20f) },
        { "cloth_blue",   new Color(0.24f, 0.38f, 0.58f) },
        { "cloth_pink",   new Color(0.78f, 0.48f, 0.52f) },
        { "hay",          new Color(0.76f, 0.62f, 0.30f) },
        { "bamboo",       new Color(0.36f, 0.52f, 0.30f) },
        { "water",        new Color(0.20f, 0.38f, 0.46f) },
    };

    sealed class Batch
    {
        public readonly Dictionary<string, List<CombineInstance>>
            ByMaterial = new Dictionary<string, List<CombineInstance>>();
        static readonly Mesh Cube =
            Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        static readonly Mesh Cyl =
            Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        static readonly Mesh Sph =
            Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        void Add(string mat, Mesh mesh, Vector3 centre,
                 Vector3 size, Quaternion rot)
        {
            if (!ByMaterial.TryGetValue(mat, out var list))
                ByMaterial[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(centre, rot, size),
            });
        }

        public void Box(string mat, float x, float y, float z,
                        float sx, float sy, float sz,
                        float rotX = 0f, float rotY = 0f,
                        float rotZ = 0f) =>
            Add(mat, Cube, new Vector3(x, y, z),
                new Vector3(sx, sy, sz),
                Quaternion.Euler(rotX, rotY, rotZ));

        // vertical cylinder: diameter d, height h, centre y
        public void CylY(string mat, float x, float y, float z,
                         float d, float h) =>
            Add(mat, Cyl, new Vector3(x, y, z),
                new Vector3(d * 0.5f, h * 0.5f, d * 0.5f),
                Quaternion.identity);

        // cylinder lying along X (logs, ridge rolls)
        public void CylX(string mat, float x, float y, float z,
                         float d, float len) =>
            Add(mat, Cyl, new Vector3(x, y, z),
                new Vector3(d * 0.5f, len * 0.5f, d * 0.5f),
                Quaternion.Euler(0f, 0f, 90f));

        public void Ball(string mat, float x, float y, float z,
                         float sx, float sy, float sz) =>
            Add(mat, Sph, new Vector3(x, y, z),
                new Vector3(sx * 0.5f, sy * 0.5f, sz * 0.5f),
                Quaternion.identity);

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var l in ByMaterial.Values) n += l.Count;
                return n;
            }
        }

        public void Emit(Transform parent, string prefix,
                         bool worldStays)
        {
            Directory.CreateDirectory(CombinedDir);
            Directory.CreateDirectory(MaterialDir);
            int tris = 0;
            foreach (var pair in ByMaterial)
            {
                var combined = new Mesh
                {
                    name = prefix + pair.Key,
                    indexFormat = IndexFormat.UInt32,
                };
                combined.CombineMeshes(pair.Value.ToArray(),
                                       true, true);
                combined.RecalculateBounds();
                combined.Optimize();
                MeshUtility.SetMeshCompression(combined,
                    ModelImporterMeshCompression.Medium);
                tris += combined.triangles.Length / 3;
                DioramaStreetBuilder.SaveDioramaAsset(combined,
                    CombinedDir + "/" + combined.name + ".asset");
                var go = new GameObject(combined.name);
                go.AddComponent<MeshFilter>().sharedMesh = combined;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MaterialFor(pair.Key);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(go,
                    StaticEditorFlags.BatchingStatic);
                go.transform.SetParent(parent, worldStays);
            }
            Debug.Log("[Diorama] " + prefix + ": " + Count +
                      " modeled objects -> " + ByMaterial.Count +
                      " combined meshes, " + tris + " triangles");
        }
    }

    static Material MaterialFor(string name)
    {
        string path = MaterialDir + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            // palette is the source of truth for village mats
            if (Palette.TryGetValue(name, out var pc))
                existing.color =
                    DioramaStreetBuilder.GradeColor(pc);
            DioramaStreetBuilder.ApplyDioramaTexture(existing, name);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        Color c = Palette.TryGetValue(name, out var col)
            ? col : Color.magenta;
        var mat = new Material(Shader.Find("Standard"))
        {
            name = name,
            color = DioramaStreetBuilder.GradeColor(c),
        };
        DioramaStreetBuilder.ApplyDioramaTexture(mat, name);
        DioramaStreetBuilder.SaveDioramaAsset(mat, path);
        return mat;
    }

    public static Transform BuildVillage()
    {
        var root = new GameObject("VillageBackground");
        root.transform.rotation =
            Quaternion.Euler(TiltDegrees, 0f, 0f);
        var b = new Batch();
        BuildGround(b);
        BuildFar(b);
        BuildGate(b);
        BuildInner(b);
        BuildFinal(b);
        b.Emit(root.transform, "Village_", false);
        return root.transform;
    }

    static void BuildGround(Batch b)
    {
        // stone-slab village street, top at y=0 (feet line)
        b.Box("stone_slab", 75f, -0.16f, 0.8f, 66f, 0.32f, 3.2f);
        for (float x = 43f; x < 108f; x += 1.6f)
            b.Box("trim_dark", x, 0.005f, 0.8f, 0.05f, 0.02f, 3.1f);
        b.Box("curb", 75f, -0.10f, -0.95f, 66f, 0.22f, 0.3f);
        // dirt foreground + ditch + brick edge (street fg echo)
        b.Box("dirt", 75f, -0.42f, -2.0f, 66f, 0.35f, 1.9f);
        b.Box("water", 75f, -0.30f, -1.45f, 66f, 0.06f, 0.5f);
        b.Box("brick_fg", 75f, -0.72f, -3.15f, 66f, 0.55f, 0.7f);
        for (float x = 44f; x < 108f; x += 2.4f)
            b.Ball("field_green", x, -0.28f, -2.3f,
                   0.7f, 0.35f, 0.5f);
        // final arena plaza medallion
        b.CylY("stone_grey", 95f, 0.012f, 0.6f, 6.0f, 0.05f);
        b.CylY("brick_dark", 95f, 0.02f, 0.6f, 4.4f, 0.05f);
        b.CylY("stone_slab", 95f, 0.028f, 0.6f, 3.0f, 0.05f);
    }

    static void BuildFar(Batch b)
    {
        // hazed hills + far rooftops + fields (modeled, palette
        // haze like the street far skyline)
        float[] hills = { 38f, 52f, 66f, 80f, 94f, 106f };
        for (int i = 0; i < hills.Length; i++)
            b.Ball(i % 2 == 0 ? "hill_haze" : "far_silhouette2",
                   hills[i], -0.9f, 9f, 17f, 3.8f, 3f);
        for (float x = 37f; x < 108f; x += 4.4f)
        {
            float h = 1.7f + ((int)(x * 7) % 3) * 0.35f;
            b.Box("far_silhouette2", x, h * 0.5f - 0.7f, 6.8f,
                  3.6f, h, 1.6f);
            Roof(b, x, h - 0.7f, 6.8f, 4.0f, 1.9f, 0.55f,
                 "far_silhouette");
            if ((int)x % 9 < 4)
                b.Box("win_warm", x - 0.7f, 0.35f, 5.95f,
                      0.4f, 0.5f, 0.06f);
        }
        b.Box("field_green", 48f, -0.35f, 5.2f, 26f, 0.5f, 1.8f);
        b.Box("field_gold", 84f, -0.35f, 5.2f, 44f, 0.5f, 1.8f);
        // power poles + sagging wires along the gate approach
        float[] poles = { 38f, 46f, 54f, 62f };
        foreach (float x in poles)
        {
            b.CylY("trunk", x, 1.9f, 4.4f, 0.16f, 4.6f);
            b.Box("trunk", x, 3.9f, 4.4f, 1.3f, 0.09f, 0.09f);
        }
        for (int i = 0; i + 1 < poles.Length; i++)
            for (int s = 0; s < 8; s++)
            {
                float t = (s + 0.5f) / 8f;
                float x = Mathf.Lerp(poles[i], poles[i + 1], t);
                float y = 3.9f - Mathf.Sin(t * Mathf.PI) * 0.35f;
                b.Box("trim_dark", x, y, 4.4f, 1.05f, 0.03f, 0.03f,
                      rotZ: Mathf.Cos(t * Mathf.PI) * -9f);
            }
    }

    // pitched tile roof: two slabs + ridge roll + eave trim
    static void Roof(Batch b, float cx, float baseY, float cz,
                     float w, float depth, float rise,
                     string mat = "tile_roof")
    {
        float slabLen = Mathf.Sqrt(depth * depth * 0.25f +
                                   rise * rise) + 0.25f;
        float ang = Mathf.Atan2(rise, depth * 0.5f) *
                    Mathf.Rad2Deg;
        b.Box(mat, cx, baseY + rise * 0.5f, cz - depth * 0.25f,
              w, 0.12f, slabLen, rotX: -ang);
        b.Box(mat, cx, baseY + rise * 0.5f, cz + depth * 0.25f,
              w, 0.12f, slabLen, rotX: ang);
        b.CylX("tile_ridge", cx, baseY + rise + 0.05f, cz,
               0.22f, w);
        for (int r = 1; r <= 2; r++)
        {
            float t = r / 3f;
            b.Box("tile_ridge", cx,
                  baseY + rise * (1f - t) + 0.07f,
                  cz - depth * 0.5f * t, w, 0.05f, 0.09f,
                  rotX: -ang);
        }
        b.Box("trim_wood", cx, baseY + 0.02f, cz - depth * 0.5f,
              w, 0.14f, 0.14f);
    }

    static void Lantern(Batch b, float x, float y, float z,
                        float s = 1f)
    {
        b.CylY("trim_dark", x, y + 0.32f * s, z, 0.04f, 0.3f * s);
        b.Ball("lantern_red", x, y, z, 0.46f * s, 0.54f * s, 0.46f * s);
        b.CylY("gold_trim", x, y + 0.28f * s, z, 0.2f * s, 0.07f);
        b.Box("gold_trim", x, y - 0.34f * s, z,
              0.08f, 0.22f * s, 0.08f);
    }

    static void Tree(Batch b, float x, float z, float s = 1f)
    {
        b.CylY("trunk", x, 0.7f * s, z, 0.34f * s, 2.4f * s);
        b.CylY("trunk", x + 0.35f * s, 1.8f * s, z,
               0.18f * s, 1.1f * s);
        b.Ball("leaf_dark", x, 2.6f * s, z,
               2.3f * s, 1.7f * s, 1.6f * s);
        b.Ball("leaf", x - 0.7f * s, 2.2f * s, z - 0.2f,
               1.5f * s, 1.2f * s, 1.2f * s);
        b.Ball("leaf", x + 0.75f * s, 2.35f * s, z - 0.15f,
               1.4f * s, 1.15f * s, 1.1f * s);
    }

    static void StoneLion(Batch b, float x, float z, bool flip)
    {
        float f = flip ? -1f : 1f;
        b.Box("stone_grey", x, 0.22f, z, 0.85f, 0.44f, 0.7f);
        b.Box("stone_grey", x, 0.72f, z, 0.62f, 0.62f, 0.55f);
        b.Ball("stone_grey", x + 0.28f * f, 1.18f, z,
               0.52f, 0.55f, 0.52f);
        b.Ball("stone_grey", x + 0.42f * f, 1.05f, z,
               0.3f, 0.3f, 0.34f);
        b.Ball("trim_dark", x + 0.5f * f, 1.24f, z - 0.14f,
               0.09f, 0.09f, 0.09f);
    }

    // brick/plaster house with tile roof, lattice windows, door
    static void House(Batch b, float cx, float w, float h,
                      string wall, bool lit)
    {
        float cz = 3.1f, depth = 2.2f, front = cz - depth * 0.5f;
        b.Box(wall, cx, h * 0.5f, cz, w, h, depth);
        b.Box("brick_dark", cx, 0.28f, front - 0.03f,
              w, 0.56f, 0.08f);
        Roof(b, cx, h, cz, w + 0.7f, depth + 0.8f, 0.85f);
        int cols = Mathf.Max(2, (int)(w / 1.5f));
        for (int i = 0; i < cols; i++)
        {
            float x = cx - w * 0.5f + (i + 0.5f) * (w / cols);
            if (i == cols / 2) continue;   // door bay
            Window(b, x, h * 0.58f, front, lit && i % 2 == 0);
        }
        b.Box("trim_wood", cx, 0.95f, front - 0.05f,
              0.95f, 1.9f, 0.1f);
        b.Box("banner_red", cx - 0.62f, 1.25f, front - 0.08f,
              0.22f, 1.3f, 0.04f);
        b.Box("banner_red", cx + 0.62f, 1.25f, front - 0.08f,
              0.22f, 1.3f, 0.04f);
        Lantern(b, cx - 0.95f, 2.15f, front - 0.35f, 0.85f);
        Lantern(b, cx + 0.95f, 2.15f, front - 0.35f, 0.85f);
    }

    static void Window(Batch b, float x, float y, float front,
                       bool lit)
    {
        b.Box("trim_wood", x, y, front - 0.04f, 0.8f, 1.05f, 0.09f);
        b.Box(lit ? "win_warm" : "win_dark", x, y, front - 0.09f,
              0.66f, 0.9f, 0.05f);
        b.Box("trim_wood", x, y, front - 0.12f, 0.05f, 0.9f, 0.03f);
        b.Box("trim_wood", x, y, front - 0.12f, 0.66f, 0.05f, 0.03f);
        b.Box("stone_grey", x, y - 0.6f, front - 0.1f,
              0.95f, 0.1f, 0.2f);
    }

    /// Modeled village platforms (indices from..from+count-1 of
    /// CityLevel2D.platforms), replacing flat platform sprites.
    /// Top surface flush with collider top (p.y + 0.14); authored
    /// in world space and parented worldStays like street awnings.
    public static void BuildPlatforms(Transform villageRoot,
        Vector3[] platforms, int from, int count)
    {
        var b = new Batch();
        for (int i = from; i < Mathf.Min(from + count,
                                         platforms.Length); i++)
        {
            var p = platforms[i];
            float top = p.y + 0.14f, w = p.z;
            switch (i - from)
            {
                case 0:  // firewood stack: log rows
                    for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 5 - r; c++)
                        b.CylX("trunk", p.x - w * 0.32f + c * 0.42f +
                               r * 0.2f, top - 0.62f + r * 0.34f,
                               0.45f, 0.34f, 0.85f);
                    break;
                case 1:  // tricycle cart
                    b.Box("crate", p.x, top - 0.42f, 0.45f,
                          w, 0.55f, 0.95f);
                    b.Box("hay", p.x - 0.4f, top - 0.05f, 0.45f,
                          1.1f, 0.35f, 0.8f);
                    foreach (float wx in new[] { -0.75f, 0.75f })
                        b.CylY("tire", p.x + wx, top - 0.85f, 0.1f,
                               0.55f, 0.16f);
                    break;
                case 2:  // yard wall
                case 11: // pigsty wall
                    b.Box("brick_red", p.x, top * 0.5f, 0.5f,
                          w, top, 0.55f);
                    b.Box("tile_roof", p.x, top - 0.05f, 0.5f,
                          w + 0.2f, 0.16f, 0.8f, rotX: TiltDegrees);
                    break;
                case 3:  // drying rack
                    foreach (float px in new[] { -1.3f, 1.3f })
                        b.CylY("bamboo", p.x + px, top - 0.85f, 0.5f,
                               0.11f, 1.9f);
                    b.CylX("bamboo", p.x, top - 0.06f, 0.5f,
                           0.13f, w);
                    b.Box("cloth_pink", p.x - 0.7f, top - 0.55f,
                          0.5f, 0.85f, 0.85f, 0.05f);
                    b.Box("cloth_blue", p.x + 0.65f, top - 0.5f,
                          0.5f, 0.8f, 0.75f, 0.05f);
                    break;
                case 4:  // roof tiles
                case 10: // roof ridge
                    b.Box("tile_roof", p.x, top - 0.28f, 0.55f,
                          w, 0.18f, 1.5f, rotX: -18f);
                    b.CylX("tile_ridge", p.x, top - 0.02f, 1.05f,
                           0.24f, w);
                    for (float tx = -w * 0.4f; tx <= w * 0.4f;
                         tx += 0.45f)
                        b.Box("tile_ridge", p.x + tx, top - 0.2f,
                              0.5f, 0.09f, 0.1f, 1.35f, rotX: -18f);
                    break;
                case 5:  // brick stack
                    b.Box("brick_dark", p.x, (top - 0.97f) * 0.5f,
                          0.5f, w * 0.8f, top - 0.97f, 0.7f);
                    for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 4; c++)
                        b.Box(r % 2 == 0 ? "brick_red" : "brick_dark",
                              p.x - 1.05f + c * 0.7f +
                              (r % 2) * 0.3f, top - 0.85f + r * 0.27f,
                              0.5f, 0.62f, 0.24f, 0.8f);
                    break;
                case 6:  // well rim on a stone base
                    b.CylY("stone_grey", p.x, (top - 0.9f) * 0.5f,
                           0.5f, 1.05f, top - 0.9f);
                    b.CylY("stone_grey", p.x, top - 0.45f, 0.5f,
                           1.3f, 0.9f);
                    b.CylY("water", p.x, top - 0.03f, 0.5f,
                           1.02f, 0.07f);
                    break;
                case 7:  // drying ground: slab on posts, open below
                    b.Box("stone_slab", p.x, top - 0.1f, 0.55f,
                          w, 0.16f, 1.25f, rotX: TiltDegrees);
                    b.Ball("field_gold", p.x - 0.7f, top + 0.02f,
                           0.55f, 1.3f, 0.3f, 0.9f);
                    b.Ball("field_gold", p.x + 0.75f, top + 0.02f,
                           0.55f, 1.1f, 0.26f, 0.85f);
                    foreach (float px in new[] { -1.35f, 1.35f })
                        b.CylY("trim_wood", p.x + px, top - 1.0f,
                               0.55f, 0.16f, 1.9f);
                    break;
                case 8:  // haystack
                    b.Ball("hay", p.x, top - 0.55f, 0.55f,
                           1.5f, 1.5f, 1.2f);
                    b.CylY("trunk", p.x, top + 0.15f, 0.55f,
                           0.09f, 0.6f);
                    break;
                case 9:  // bamboo scaffold
                    foreach (float px in new[] { -1.5f, 1.5f })
                    foreach (float pz in new[] { 0.15f, 0.95f })
                        b.CylY("bamboo", p.x + px, top - 1.35f, pz,
                               0.12f, 2.9f);
                    b.Box("crate", p.x, top - 0.09f, 0.55f,
                          w, 0.15f, 1.1f);
                    b.Box("trim_wood", p.x, top - 1.1f, 0.55f,
                          w, 0.09f, 0.09f, rotZ: 24f);
                    break;
                case 12: // stone steps
                    for (int s = 0; s < 3; s++)
                        b.Box("stone_grey",
                              p.x - 0.9f + s * 0.85f,
                              top - 0.62f + s * 0.3f, 0.5f,
                              0.95f, 0.55f + s * 0.3f, 1.0f);
                    break;
                default:
                    b.Box("stone_slab", p.x, top - 0.12f, 0.5f,
                          w, 0.2f, 1.0f, rotX: TiltDegrees);
                    break;
            }
        }
        b.Emit(villageRoot, "VillagePlatforms_", true);
    }

    /// Batch entry: rebuild scene, capture gate/inner/final.
    ///   -executeMethod DioramaVillageBuilder.BuildAndCapture
    public static void BuildAndCapture()
    {
        SliceSceneBuilder.BuildScene();
        CaptureAll();
    }

    /// Capture the already-built scene (no rebuild).
    public static void CaptureOnly()
    {
        EditorSceneManager.OpenScene(
            "Assets/_Project/Scenes/Luo2_2D_Slice.unity");
        CaptureAll();
    }

    static void CaptureAll()
    {
        DioramaStreetBuilder.CaptureAt(3f,
            "diorama_village_street_single_hero");
        DioramaStreetBuilder.CaptureAt(43f, "diorama_village_gate");
        DioramaStreetBuilder.CaptureAt(51f, "diorama_village_shop");
        DioramaStreetBuilder.CaptureAt(66f, "diorama_village_inner");
        DioramaStreetBuilder.CaptureAt(82f, "diorama_village_hall");
        DioramaStreetBuilder.CaptureAt(95f, "diorama_village_final");
        DioramaStreetBuilder.CaptureAt(102f,
            "diorama_village_belltower");
    }
}
