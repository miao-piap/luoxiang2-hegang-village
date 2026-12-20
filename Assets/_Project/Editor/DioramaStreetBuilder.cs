using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// Integrates the modeled 2.5D street diorama
/// (Assets/_Project/Art3D/Diorama/street_diorama.fbx, built by
/// Tools/diorama/build_street_diorama.py) into the playable slice
/// scene, replacing the flat parallax street layers for chapter 1-2.
///
/// Layout contract (see Docs/DIORAMA-25D-STREET.md):
/// - FBX local axes after Blender export: x = street length,
///   y = up, z = -depth (buildings z&lt;0, road/foreground z&gt;0),
///   so the root yaws 180 degrees to put buildings behind the
///   gameplay plane (world z&gt;0) and the road in front; street
///   left/right mirrors, which the segment layout accounts for.
///   Sidewalk top is y=0 and the gameplay
///   plane z=0 crosses the sidewalk, so feet at y=0 stand on it.
/// - The diorama is 34 units wide; scaled 0.5 one segment covers
///   17 world units (hero ~1.7 tall against ~1.6 shop signs,
///   matching the Blender prototype proportions). Three segments
///   cover x=-8..43, i.e. the whole street up to the paifang.
/// - The root tilts -14 degrees around X: the ground plane gains
///   visible depth (sidewalk/road top faces show, shop bases sit
///   above the feet line, road dashes below it) while characters
///   stay upright sprites. Point (y=0,z=0) is the tilt pivot, so
///   the feet line never moves.
/// - 720 modeled objects x 3 segments would be 2000+ draw calls,
///   so meshes are combined per material across all segments
///   (~40 draw calls). Combined meshes and grade-adjusted
///   materials are saved as assets and rebuilt deterministically.
/// - Background grade follows the fusion preview: saturation
///   x0.75 + warm dusk tint so the detailed characters stay in
///   front of the modeled street.
public static class DioramaStreetBuilder
{
    const string FbxPath =
        "Assets/_Project/Art3D/Diorama/street_diorama.fbx";
    const string CombinedDir =
        "Assets/_Project/Art3D/Diorama/Combined";
    const string MaterialDir =
        "Assets/_Project/Art3D/Diorama/Materials";

    const float SegmentScale = 0.5f;
    const float TiltDegrees = -14f;
    // segment centres in raw FBX units (34 wide each)
    // negative: root yaw mirrors local x into world x
    static readonly float[] SegmentCentres = { -1f, -35f, -69f };

    public static Transform BuildStreet()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (prefab == null)
        {
            Debug.LogError("[Diorama] missing " + FbxPath);
            return new GameObject("StreetBackground").transform;
        }

        Directory.CreateDirectory(CombinedDir);
        Directory.CreateDirectory(MaterialDir);

        var root = new GameObject("StreetBackground");
        root.transform.localScale = Vector3.one * SegmentScale;
        root.transform.rotation =
            Quaternion.Euler(TiltDegrees, 0f, 0f) *
            Quaternion.Euler(0f, 180f, 0f);

        BuildSky(root.transform);
        BuildCombinedMeshes(prefab, root.transform);
        BuildLights(root.transform);

        // dusk ambient so unlit faces read teal, not black
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.38f, 0.48f);
        RenderSettings.fog = false;

        AssetDatabase.SaveAssets();
        return root.transform;
    }

    // Gradient sky quad far behind the far skyline. Named "Sky"
    // so VillageLevel2D keeps it when the street retires at the
    // paifang. Counter-tilted so it stays screen-vertical.
    static void BuildSky(Transform root)
    {
        var mesh = new Mesh { name = "SkyGradient" };
        mesh.vertices = new[]
        {
            // local z=-26 -> world z=+13 after the root yaw;
            // raw y -1..12 -> world -0.5..6 (horizon at ground)
            new Vector3(-160f, -1f, -26f), new Vector3(220f, -1f, -26f),
            new Vector3(-160f, 12f, -26f), new Vector3(220f, 12f, -26f),
        };
        var horizon = new Color(0.86f, 0.55f, 0.36f);   // warm dusk
        var zenith = new Color(0.13f, 0.24f, 0.36f);    // teal
        mesh.colors = new[] { horizon, horizon, zenith, zenith };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateBounds();
        SaveAsset(mesh, CombinedDir + "/SkyGradient.asset");

        var mat = new Material(Shader.Find("Sprites/Default"))
        {
            name = "SkyGradient",
        };
        SaveAsset(mat, MaterialDir + "/SkyGradient.mat");

        var go = new GameObject("Sky");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    static void BuildCombinedMeshes(GameObject prefab, Transform root)
    {
        var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        temp.transform.position = Vector3.zero;
        temp.transform.rotation = Quaternion.identity;
        temp.transform.localScale = Vector3.one;

        var byMaterial =
            new Dictionary<Material, List<CombineInstance>>();
        int sourceObjects = 0;
        foreach (var filter in
                 temp.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || filter.sharedMesh == null)
                continue;
            sourceObjects++;
            var local = filter.transform.localToWorldMatrix;
            foreach (float centre in SegmentCentres)
            {
                var offset = Matrix4x4.Translate(
                    new Vector3(centre, 0f, 0f));
                var materials = renderer.sharedMaterials;
                for (int sub = 0; sub < materials.Length; sub++)
                {
                    if (materials[sub] == null) continue;
                    if (!byMaterial.TryGetValue(
                            materials[sub], out var list))
                        byMaterial[materials[sub]] = list =
                            new List<CombineInstance>();
                    list.Add(new CombineInstance
                    {
                        mesh = filter.sharedMesh,
                        subMeshIndex = Mathf.Min(
                            sub, filter.sharedMesh.subMeshCount - 1),
                        transform = offset * local,
                    });
                }
            }
        }
        Object.DestroyImmediate(temp);

        int triangles = 0;
        foreach (var pair in byMaterial)
        {
            var combined = new Mesh
            {
                name = "Street_" + pair.Key.name,
                indexFormat = IndexFormat.UInt32,
            };
            combined.CombineMeshes(pair.Value.ToArray(), true, true);
            combined.RecalculateBounds();
            combined.Optimize();
            MeshUtility.SetMeshCompression(combined,
                ModelImporterMeshCompression.Medium);
            triangles += combined.triangles.Length / 3;
            SaveAsset(combined,
                CombinedDir + "/" + combined.name + ".asset");

            var go = new GameObject(combined.name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = combined;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GradedMaterial(pair.Key);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(go,
                StaticEditorFlags.BatchingStatic);
        }
        Debug.Log("[Diorama] street integrated: " + sourceObjects +
                  " modeled objects x" + SegmentCentres.Length +
                  " segments -> " + byMaterial.Count +
                  " combined meshes, " + triangles + " triangles");
    }

    // Procedural detail textures (Tools/diorama/
    // make_diorama_textures.py) projected triplanar in world
    // space, so brick/tile/slab scale is consistent on every
    // modeled surface. (texture, tiles per world unit, strength,
    // smoothness, metallic) per material-name family.
    static readonly Dictionary<string, (string, float, float,
        float, float)> DetailByMaterial =
        new Dictionary<string, (string, float, float, float, float)>
    {
        { "wall_brick",  ("tex_brick", 0.55f, 0.9f, 0.06f, 0f) },
        { "brick_red",   ("tex_brick", 0.55f, 0.9f, 0.06f, 0f) },
        { "brick_dark",  ("tex_brick", 0.55f, 0.9f, 0.06f, 0f) },
        { "brick_fg",    ("tex_brick", 0.55f, 0.9f, 0.06f, 0f) },
        { "wall_cream",  ("tex_plaster", 0.4f, 0.8f, 0.06f, 0f) },
        { "wall_rose",   ("tex_plaster", 0.4f, 0.8f, 0.06f, 0f) },
        { "wall_slate",  ("tex_plaster", 0.4f, 0.8f, 0.06f, 0f) },
        { "wall_teal",   ("tex_plaster", 0.4f, 0.8f, 0.06f, 0f) },
        { "plaster",     ("tex_plaster", 0.4f, 0.8f, 0.06f, 0f) },
        { "concrete",    ("tex_concrete", 0.45f, 0.85f, 0.08f, 0f) },
        { "curb",        ("tex_concrete", 0.45f, 0.85f, 0.08f, 0f) },
        { "stone_grey",  ("tex_concrete", 0.5f, 0.85f, 0.08f, 0f) },
        { "stone_slab",  ("tex_stone_slab", 0.4f, 0.95f, 0.08f, 0f) },
        { "sidewalk",    ("tex_sidewalk", 0.35f, 0.9f, 0.08f, 0f) },
        { "asphalt",     ("tex_asphalt", 0.5f, 0.9f, 0.05f, 0f) },
        { "dirt",        ("tex_dirt", 0.45f, 0.95f, 0.03f, 0f) },
        { "field_green", ("tex_leaf", 0.5f, 0.8f, 0.03f, 0f) },
        { "field_gold",  ("tex_hay", 0.5f, 0.8f, 0.03f, 0f) },
        { "tile_roof",   ("tex_roof_tile", 0.7f, 0.95f, 0.12f, 0f) },
        { "roof_dark",   ("tex_roof_tile", 0.7f, 0.95f, 0.12f, 0f) },
        { "tile_ridge",  ("tex_clay", 0.6f, 0.7f, 0.15f, 0f) },
        { "trim_wood",   ("tex_wood", 0.6f, 0.85f, 0.10f, 0f) },
        { "trunk",       ("tex_wood", 0.7f, 0.9f, 0.05f, 0f) },
        { "crate",       ("tex_wood", 0.6f, 0.85f, 0.10f, 0f) },
        { "bamboo",      ("tex_wood", 0.8f, 0.6f, 0.18f, 0f) },
        { "awning_red",  ("tex_fabric", 0.8f, 0.6f, 0.12f, 0f) },
        { "awning_teal", ("tex_fabric", 0.8f, 0.6f, 0.12f, 0f) },
        { "awning_cream",("tex_fabric", 0.8f, 0.6f, 0.12f, 0f) },
        { "banner_red",  ("tex_fabric", 0.8f, 0.55f, 0.12f, 0f) },
        { "cloth_blue",  ("tex_fabric", 0.8f, 0.55f, 0.12f, 0f) },
        { "cloth_pink",  ("tex_fabric", 0.8f, 0.55f, 0.12f, 0f) },
        { "leaf",        ("tex_leaf", 0.9f, 0.95f, 0.04f, 0f) },
        { "leaf_dark",   ("tex_leaf", 0.9f, 0.95f, 0.04f, 0f) },
        { "hay",         ("tex_hay", 0.9f, 0.9f, 0.04f, 0f) },
        { "metal",       ("tex_metal", 0.6f, 0.6f, 0.45f, 0.65f) },
        { "pipe_rust",   ("tex_metal", 0.6f, 0.85f, 0.25f, 0.3f) },
        { "bell_bronze", ("tex_metal", 0.5f, 0.55f, 0.5f, 0.7f) },
        { "gold_trim",   ("tex_metal", 0.6f, 0.4f, 0.55f, 0.7f) },
        { "jar_clay",    ("tex_clay", 0.7f, 0.8f, 0.2f, 0f) },
        { "lantern_red", ("tex_fabric", 1.0f, 0.5f, 0.25f, 0f) },
        { "lantern",     ("tex_fabric", 1.0f, 0.5f, 0.25f, 0f) },
        { "water",       ("tex_concrete", 0.3f, 0.35f, 0.85f, 0f) },
        { "shop_glass",  ("tex_metal", 0.4f, 0.3f, 0.8f, 0.1f) },
        { "win_dark",    ("tex_metal", 0.4f, 0.3f, 0.7f, 0.1f) },
        { "win_cool",    ("tex_metal", 0.4f, 0.3f, 0.7f, 0.1f) },
        { "win_warm",    ("tex_metal", 0.4f, 0.3f, 0.7f, 0.1f) },
        { "tire",        ("tex_asphalt", 0.8f, 0.7f, 0.2f, 0f) },
        { "hill_haze",   ("tex_leaf", 0.12f, 0.5f, 0.03f, 0f) },
    };

    /// Apply triplanar detail texture + surface finish for a
    /// diorama material (shared by street and village builders).
    public static void ApplyDioramaTexture(Material mat, string name)
    {
        var shader = Shader.Find("Luo2/DioramaTriplanar");
        if (shader == null)
        {
            Debug.LogError("[Diorama] triplanar shader missing");
            return;
        }
        mat.shader = shader;
        if (DetailByMaterial.TryGetValue(name, out var d))
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/_Project/Art3D/Diorama/Textures/" +
                d.Item1 + ".png");
            if (tex != null) mat.SetTexture("_MainTex", tex);
            mat.SetFloat("_TexScale", d.Item2);
            mat.SetFloat("_DetailStrength", d.Item3);
            mat.SetFloat("_Glossiness", d.Item4);
            mat.SetFloat("_Metallic", d.Item5);
        }
        else
        {
            mat.SetFloat("_DetailStrength", 0f);
            mat.SetFloat("_Glossiness", 0.08f);
            mat.SetFloat("_Metallic", 0f);
        }
    }

    // One graded copy per source material: desaturate 25% and
    // warm the tint (fusion preview parameters), keep emission
    // for lit windows/signs/lanterns, kill plastic smoothness.
    static Material GradedMaterial(Material source)
    {
        string path = MaterialDir + "/" + source.name + ".mat";
        var graded = new Material(Shader.Find("Standard"))
        {
            name = source.name,
        };
        Color baseColor = source.HasProperty("_Color")
            ? source.color : Color.white;
        graded.color = Grade(baseColor);
        ApplyDioramaTexture(graded, source.name);
        if (source.HasProperty("_EmissionColor"))
        {
            Color emission = source.GetColor("_EmissionColor");
            if (emission.maxColorComponent > 0.01f)
            {
                graded.EnableKeyword("_EMISSION");
                graded.SetColor("_EmissionColor", Grade(emission));
                graded.globalIlluminationFlags =
                    MaterialGlobalIlluminationFlags.None;
            }
        }
        SaveAsset(graded, path);
        return graded;
    }

    public static Color GradeColor(Color c) => Grade(c);

    static Color Grade(Color c)
    {
        float grey = c.grayscale;
        var desaturated = Color.Lerp(c, new Color(grey, grey, grey),
                                     0.25f);
        desaturated.r = Mathf.Clamp01(desaturated.r * 1.07f);
        desaturated.b = Mathf.Clamp01(desaturated.b * 0.90f);
        desaturated.a = c.a;
        return desaturated;
    }

    /// Modeled awning platforms for the street climb chain,
    /// replacing the detailed-anime platform sprites that would
    /// sit as stickers on the modeled shopfronts. Colliders stay
    /// in CityLevel2D; this builds only the visuals, top surface
    /// flush with the collider top (platform y + 0.14). Boxes are
    /// combined per material like the street itself.
    public static void BuildPlatforms(Transform streetRoot,
                                      Vector3[] platforms, int count)
    {
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var byMaterial =
            new Dictionary<string, List<CombineInstance>>();
        void Box(string material, Vector3 centre, Vector3 size,
                 float rotX = 0f)
        {
            if (!byMaterial.TryGetValue(material, out var list))
                byMaterial[material] = list =
                    new List<CombineInstance>();
            list.Add(new CombineInstance
            {
                mesh = cube,
                transform = Matrix4x4.TRS(centre,
                    Quaternion.Euler(rotX, 0f, 0f), size),
            });
        }

        string[] awnings =
            { "awning_red", "awning_teal", "awning_cream" };
        for (int i = 0; i < Mathf.Min(count, platforms.Length); i++)
        {
            var p = platforms[i];
            float topY = p.y + 0.14f;
            string awning = awnings[i % awnings.Length];
            // striped slab: alternating awning / cream bands
            int bands = Mathf.Max(4, Mathf.RoundToInt(p.z / 0.45f));
            for (int b = 0; b < bands; b++)
            {
                float bw = p.z / bands;
                float bx = p.x - p.z * 0.5f + bw * (b + 0.5f);
                Box(b % 2 == 0 ? awning : "awning_cream",
                    new Vector3(bx, topY - 0.15f, 0.58f),
                    new Vector3(bw * 1.01f, 0.12f, 0.95f),
                    TiltDegrees);
            }
            // front edge trim + scalloped valance blocks
            Box("trim_dark", new Vector3(p.x, topY - 0.10f, 0.13f),
                new Vector3(p.z, 0.07f, 0.07f));
            for (int b = 0; b < bands; b++)
            {
                float bw = p.z / bands;
                float bx = p.x - p.z * 0.5f + bw * (b + 0.5f);
                Box(b % 2 == 0 ? "awning_cream" : awning,
                    new Vector3(bx, topY - 0.24f, 0.13f),
                    new Vector3(bw * 0.92f, 0.20f, 0.05f));
            }
            // diagonal struts back to the shop wall
            foreach (float sx in new[]
                     { p.x - p.z * 0.5f + 0.35f,
                       p.x + p.z * 0.5f - 0.35f })
                Box("trim_dark",
                    new Vector3(sx, topY - 0.55f, 0.78f),
                    new Vector3(0.07f, 1.15f, 0.07f), 42f);
        }

        foreach (var pair in byMaterial)
        {
            var combined = new Mesh
            {
                name = "StreetPlatforms_" + pair.Key,
                indexFormat = IndexFormat.UInt32,
            };
            combined.CombineMeshes(pair.Value.ToArray(), true, true);
            combined.RecalculateBounds();
            combined.Optimize();
            MeshUtility.SetMeshCompression(combined,
                ModelImporterMeshCompression.Medium);
            SaveAsset(combined,
                CombinedDir + "/" + combined.name + ".asset");
            var go = new GameObject(combined.name);
            go.AddComponent<MeshFilter>().sharedMesh = combined;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                MaterialDir + "/" + pair.Key + ".mat");
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // world-space vertices; parent under the street root
            // (worldPositionStays) so the village-entry retirement
            // hides platforms together with the street
            go.transform.SetParent(streetRoot, true);
        }
        Debug.Log("[Diorama] modeled street platforms: " + count);
    }

    static void BuildLights(Transform root)
    {
        // warm dusk sun from upper-left front, matching the
        // Blender prototype; no shadows (mobile budget, contact
        // shadows under characters carry the grounding)
        var sunGo = new GameObject("DioramaSun");
        sunGo.transform.SetParent(root, false);
        sunGo.transform.rotation =
            Quaternion.Euler(48f, -32f, 0f);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.74f, 0.50f);
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.None;
    }

    public static void SaveDioramaAsset(Object asset, string path) =>
        SaveAsset(asset, path);

    static void SaveAsset(Object asset, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Object>(path);
        if (existing != null)
            AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    /// Batch entry: rebuild the slice scene with the diorama and
    /// capture street screenshots for visual verification.
    ///   -executeMethod DioramaStreetBuilder.BuildAndCapture
    public static void BuildAndCapture()
    {
        SliceSceneBuilder.BuildScene();
        CaptureAt(3f, "diorama_integrated_street");
        CaptureAt(9f, "diorama_integrated_platforms");
        CaptureAt(18f, "diorama_integrated_alley");
        CaptureAt(33f, "diorama_integrated_boss_street_end");
    }

    public static void CaptureAt(float camX, string name)
    {
        var cam = Camera.main;
        if (cam == null)
        {
            Debug.LogError("[Diorama] no main camera to capture");
            return;
        }
        cam.transform.position = new Vector3(camX, 1.55f, -10f);
        foreach (var skin in Object.FindObjectsByType<
                     UnityEngine.U2D.Animation.SpriteSkin>(
                     FindObjectsSortMode.None))
            if (skin.gameObject.activeInHierarchy)
                skin.OnPreviewUpdate();
        var rt = new RenderTexture(1920, 1080, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24,
                                false);
        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        tex.Apply();
        string outDir = Path.Combine(
            System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.UserProfile),
            "workspace/your_files/luoxiang2-unity3d/shots");
        Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, name + ".png"),
                           tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("[Diorama] screenshot " + name);
    }
}
