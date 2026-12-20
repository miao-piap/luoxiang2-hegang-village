using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.U2D.Animation;
using UnityEditor.U2D.Sprites;
using Luo2.Gameplay2D;
using Luo2.Rig2D;

/// Village enemy rigs (worker 1): HoeFarmer + LanternPatrol from
/// Art2D/HoeFarmer + Art2D/LanternPatrol (manifest
/// VILLAGE-ENEMIES-ART-MANIFEST.md). Same pipeline as
/// BossRig2DBuilder: layered sprites, bones + SpriteSkin, weapon
/// separate on the hand socket at sorting 52 (hand 53 covers the
/// grip), five expression heads swapped by sprite, bell-rune glow
/// overlay on the head bone. Attack clips are timed to the
/// gameplay windups: hoe raise 0.7s -> chop -> stuck 0.6s;
/// lantern raise 0.5s -> low sweep -> recoil 0.5s. Awake clip =
/// bell broken, wave instead of lying down.
/// Run VillageEnemyRig2DBuilder.BuildAll from batchmode (xvfb for
/// the screenshot step).
public static class VillageEnemyRig2DBuilder
{
    const string Art = "Assets/_Project/Art2D";
    const string PrefabDir = "Assets/_Project/Prefabs/Rig2D";
    const string AnimDir = "Assets/_Project/Animations/Rig2D";
    const float PPU = 256f;

    // creation order: parents before children (apron only lantern)
    static readonly string[] HoeParts =
    {
        "legFarThigh","legFarShin","shoeFar","legNearThigh","legNearShin",
        "shoeNear","torso","accessoryBellPendant","head","armFarUpper",
        "armFarFore","handFar","armNearUpper","armNearFore","handNear",
    };
    static readonly string[] LanternParts =
    {
        "legFarThigh","legFarShin","shoeFar","legNearThigh","legNearShin",
        "shoeNear","torso","accessoryApron","accessoryBellPendant","head",
        "armFarUpper","armFarFore","handFar","armNearUpper","armNearFore",
        "handNear",
    };
    static readonly Dictionary<string,string> Parent =
        new Dictionary<string,string>
    {
        {"legFarThigh","hips"},{"legFarShin","legFarThigh"},
        {"shoeFar","legFarShin"},{"legNearThigh","hips"},
        {"legNearShin","legNearThigh"},{"shoeNear","legNearShin"},
        {"torso","hips"},{"accessoryApron","torso"},
        {"accessoryBellPendant","torso"},
        {"head","torso"},{"armFarUpper","torso"},
        {"armFarFore","armFarUpper"},{"handFar","armFarFore"},
        {"armNearUpper","torso"},{"armNearFore","armNearUpper"},
        {"handNear","armNearFore"},
    };

    struct Part { public string name; public Vector2 pivot;
                  public int[] bbox; public int order; }

    public static void BuildAll()
    {
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(AnimDir);
        ImportTextures("HoeFarmer");
        ImportTextures("LanternPatrol");
        WriteSkinningData("HoeFarmer", HoeParts);
        WriteSkinningData("LanternPatrol", LanternParts);
        var hoeClips = BuildClips(hoe: true);
        var lanClips = BuildClips(hoe: false);
        BuildCharacter("HoeFarmer", HoeParts,
                       BuildController("HoeFarmer", hoeClips),
                       VillagerKind.HoeFarmer, "hoe", "Hoe",
                       "TelegraphHoeWarn", new Vector2(0.55f, 1.8f), 2.2f);
        BuildCharacter("LanternPatrol", LanternParts,
                       BuildController("LanternPatrol", lanClips),
                       VillagerKind.LanternPatrol, "lantern", "Lantern",
                       "TelegraphLanternWarn",
                       new Vector2(0.5f, 1.72f), 3.5f);
        Screenshot(hoeClips, lanClips);
        AssetDatabase.SaveAssets();
        Debug.Log("[VillageEnemyRig2D] BUILD ALL DONE");
    }

    static void ImportTextures(string character)
    {
        foreach (var path in Directory.GetFiles($"{Art}/{character}", "*.png"))
        {
            var imp = AssetImporter.GetAtPath(path.Replace('\\','/'))
                      as TextureImporter;
            if (imp == null) continue;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = PPU;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        AssetDatabase.Refresh();
    }

    static Dictionary<string,Part> ReadRig(string character, string[] names)
    {
        string json = File.ReadAllText($"{Art}/{character}/rig.json");
        var parts = new Dictionary<string,Part>();
        foreach (var name in names)
        {
            var m = Regex.Match(json, "\"" + name +
                "\"\\s*:\\s*\\{[^}]*\"pivot\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+)\\s*\\]" +
                "[^}]*\"bbox\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+),\\s*(\\d+),\\s*(\\d+)\\s*\\]" +
                "[^}]*\"order\"\\s*:\\s*(\\d+)");
            if (!m.Success)
                throw new Exception($"rig parse failed {character}/{name}");
            parts[name] = new Part {
                name = name,
                pivot = new Vector2(int.Parse(m.Groups[1].Value),
                                    int.Parse(m.Groups[2].Value)),
                bbox = new[]{int.Parse(m.Groups[3].Value),
                             int.Parse(m.Groups[4].Value),
                             int.Parse(m.Groups[5].Value),
                             int.Parse(m.Groups[6].Value)},
                order = int.Parse(m.Groups[7].Value) };
        }
        return parts;
    }

    static Vector3 ImgToWorld(Vector2 px) =>
        new Vector3((px.x - 256f) / PPU, (512f - px.y) / PPU, 0f);

    static Vector3 WorldOf(Transform bone, Transform visual)
    {
        Vector3 p = Vector3.zero;
        for (var t = bone; t != null && t != visual; t = t.parent)
            p += t.localPosition;
        return p;
    }

    static GameObject BuildCharacter(string character, string[] partNames,
        AnimatorController controller, VillagerKind kind,
        string weaponId, string weaponLabel, string telegraphName,
        Vector2 colliderSize, float patrolRange)
    {
        var names = new List<string>(partNames) { "weapon", "markBellRune" };
        var parts = ReadRig(character, names.ToArray());
        var root = new GameObject(character + "2D");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var hips = new GameObject("hips");
        hips.transform.SetParent(visual.transform, false);
        hips.transform.localPosition = ImgToWorld(parts["torso"].pivot);
        var bones = new Dictionary<string,Transform>
            { {"hips", hips.transform} };
        SpriteRenderer headSr = null;

        foreach (var name in partNames)
        {
            var part = parts[name];
            var go = new GameObject(name);
            go.transform.SetParent(bones[Parent[name]], false);
            go.transform.localPosition = ImgToWorld(part.pivot)
                - WorldOf(bones[Parent[name]], visual.transform);
            bones[name] = go.transform;

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/{character}/{name}.png");
            var sgo = new GameObject(name + "_sprite");
            sgo.transform.SetParent(bones[name], false);
            var center = new Vector2((part.bbox[0] + part.bbox[2]) / 2f,
                                     (part.bbox[1] + part.bbox[3]) / 2f);
            sgo.transform.localPosition = new Vector3(
                (center.x - part.pivot.x) / PPU, -(center.y - part.pivot.y) / PPU, 0f);
            var sr = sgo.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = part.order;
            if (name.StartsWith("legFar") || name.StartsWith("armFar")
                || name == "handFar" || name == "shoeFar")
                sr.color = new Color(0.82f, 0.85f, 0.92f);
            if (name == "head") headSr = sr;
        }

        // bell-rune glow overlay on the head bone, ~40px display
        // (manifest: 96px art shown at 0.42, order 45)
        var runePart = parts["markBellRune"];
        var runeCenter = new Vector2(
            (runePart.bbox[0] + runePart.bbox[2]) / 2f,
            (runePart.bbox[1] + runePart.bbox[3]) / 2f);
        var runeGo = new GameObject("markBellRune");
        runeGo.transform.SetParent(bones["head"], false);
        runeGo.transform.localPosition = ImgToWorld(runeCenter)
            - WorldOf(bones["head"], visual.transform);
        runeGo.transform.localScale = Vector3.one * 0.42f;
        var runeSr = runeGo.AddComponent<SpriteRenderer>();
        runeSr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/markBellRune.png");
        runeSr.sortingOrder = 45;

        // weapon separate on the hand socket, sorting 52
        // (forearm 51 < weapon 52 < hand 53: fingers cover grip)
        var hand = new GameObject("handSocket");
        hand.transform.SetParent(bones["handNear"], false);
        hand.transform.localPosition = ImgToWorld(parts["weapon"].pivot)
            - WorldOf(bones["handNear"], visual.transform);
        var socket = hand.AddComponent<WeaponSocket2D>();
        socket.sortingOrder = 52;
        var wpart = parts["weapon"];
        var wcenter = new Vector2((wpart.bbox[0] + wpart.bbox[2]) / 2f,
                                  (wpart.bbox[1] + wpart.bbox[3]) / 2f);
        var woffset = new Vector3((wcenter.x - wpart.pivot.x) / PPU,
                                  -(wcenter.y - wpart.pivot.y) / PPU, 0f);
        socket.weapons.Add(new WeaponSocket2D.WeaponEntry {
            id = weaponId, displayName = weaponLabel,
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/{character}/weapon.png"),
            localOffset = woffset, damage = 0f, range = 2f,
            unlocked = true });
        socket.currentIndex = 0;
        var wsr = hand.AddComponent<SpriteRenderer>();
        wsr.sprite = socket.weapons[0].sprite;
        wsr.sortingOrder = 52;
        socket.gripLocalPosition = hand.transform.localPosition;
        hand.transform.localPosition += woffset;

        AddIK(root, bones["armNearUpper"], bones["armNearFore"],
              bones["handNear"], "IK_ArmNear", -1f);
        AddIK(root, bones["legNearThigh"], bones["legNearShin"],
              bones["shoeNear"], "IK_LegNear", 1f);
        AddIK(root, bones["legFarThigh"], bones["legFarShin"],
              bones["shoeFar"], "IK_LegFar", 1f);

        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        var rb = root.AddComponent<Rigidbody2D>();
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var col = root.AddComponent<CapsuleCollider2D>();
        col.size = colliderSize;
        col.offset = new Vector2(0f, colliderSize.y * 0.5f);
        var npc = root.AddComponent<Npc2D>();
        npc.kind = kind;
        npc.animator = animator;
        npc.visual = visual.transform;
        npc.patrolRange = patrolRange;
        SoftLockTuning.VillagerStats(kind, out float hp,
                                     out float poise, out float speed);
        npc.hp = hp; npc.poiseMax = poise; npc.speed = speed;
        npc.headRenderer = headSr;
        npc.headControlled = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/headControlled.png");
        npc.headWarn = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/headWarn.png");
        npc.headHurt = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/headHurt.png");
        npc.headAwake = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/headAwake.png");
        npc.runeRenderer = runeSr;
        npc.telegraphSprite = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/{character}/{telegraphName}.png");
        npc.weaponDropSprite = socket.weapons[0].sprite;

        string path = $"{PrefabDir}/{character}2D.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log($"[VillageEnemyRig2D] prefab {path}");
        return prefab;
    }

    static void AddIK(GameObject root, Transform a, Transform b,
                      Transform end, string name, float bend)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        var target = new GameObject(name + "_Target");
        target.transform.SetParent(root.transform, false);
        target.transform.position = end.position;
        var ik = go.AddComponent<TwoBoneIK2D>();
        ik.root = a; ik.mid = b; ik.end = end;
        ik.target = target.transform;
        ik.weight = 0f; ik.bendSign = bend;
    }

    /// Same skinning write as BossRig2DBuilder.
    static void WriteSkinningData(string character, string[] partNames)
    {
        var parts = ReadRig(character, partNames);
        foreach (var name in partNames)
        {
            var part = parts[name];
            string path = $"{Art}/{character}/{name}.png";
            var pivotLocal = new Vector2(part.pivot.x - part.bbox[0],
                                         part.bbox[3] - part.pivot.y);
            string parentName = Parent[name];
            Vector2 parentPivot = parentName == "hips"
                ? parts["torso"].pivot : parts[parentName].pivot;
            var parentLocal = new Vector2(parentPivot.x - part.bbox[0],
                                          part.bbox[3] - parentPivot.y);
            float w = part.bbox[2] - part.bbox[0];
            float h = part.bbox[3] - part.bbox[1];
            const int N = 6;
            var verts = new Vertex2DMetaData[(N + 1) * (N + 1)];
            for (int y = 0; y <= N; y++)
            for (int x = 0; x <= N; x++)
            {
                int i = y * (N + 1) + x;
                var v = new Vector2(w * x / N, h * y / N);
                float own = Mathf.Clamp01(
                    Vector2.Distance(v, pivotLocal) / (0.06f * PPU));
                verts[i] = new Vertex2DMetaData { position = v,
                    boneWeight = new BoneWeight {
                        boneIndex0 = 0, weight0 = own,
                        boneIndex1 = 1, weight1 = 1f - own } };
            }
            var indices = new List<int>();
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int a = y * (N + 1) + x, b = a + 1;
                int c = a + N + 1, d = c + 1;
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(b); indices.Add(d); indices.Add(c);
            }
            var factories = new SpriteDataProviderFactories();
            factories.Init();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var provider =
                factories.GetSpriteEditorDataProviderFromObject(tex);
            provider.InitSpriteEditorDataProvider();
            var guid = provider.GetSpriteRects()[0].spriteID;
            provider.GetDataProvider<ISpriteBoneDataProvider>().SetBones(
                guid, new List<UnityEngine.U2D.SpriteBone> {
                    new UnityEngine.U2D.SpriteBone {
                        name = name, guid = GUID.Generate().ToString(),
                        position = pivotLocal,
                        rotation = Quaternion.identity,
                        length = 0.3f * PPU, parentId = -1 },
                    new UnityEngine.U2D.SpriteBone {
                        name = parentName,
                        guid = GUID.Generate().ToString(),
                        position = parentLocal,
                        rotation = Quaternion.identity,
                        length = 0.3f * PPU, parentId = -1 } });
            var meshProvider =
                provider.GetDataProvider<ISpriteMeshDataProvider>();
            meshProvider.SetVertices(guid, verts);
            meshProvider.SetIndices(guid, indices.ToArray());
            var edges = new List<Vector2Int>();
            for (int x = 0; x < N; x++) { edges.Add(new Vector2Int(x, x + 1)); edges.Add(new Vector2Int(N * (N + 1) + x, N * (N + 1) + x + 1)); }
            for (int y = 0; y < N; y++) { edges.Add(new Vector2Int(y * (N + 1), (y + 1) * (N + 1))); edges.Add(new Vector2Int(y * (N + 1) + N, (y + 1) * (N + 1) + N)); }
            meshProvider.SetEdges(guid, edges.ToArray());
            provider.Apply();
            (AssetImporter.GetAtPath(path) as TextureImporter)
                .SaveAndReimport();
        }
        Debug.Log($"[VillageEnemyRig2D] skinning {character} written");
    }

    // ---------- clips: bone rotations only, limbs bend ----------
    static AnimationClip Clip(string name, float length, bool loop,
        params (string path, (float t, float v)[] keys)[] curves)
    {
        var clip = new AnimationClip { name = name, frameRate = 60 };
        foreach (var (path, keys) in curves)
        {
            var curve = new AnimationCurve();
            foreach (var (t, v) in keys) curve.AddKey(new Keyframe(t, v));
            string p = path.Replace("|y", "");
            if (path.EndsWith("|y"))
            {
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(
                        p, typeof(Transform), "localPosition.y"), curve);
            }
            else
            {
                var zero = new AnimationCurve(new Keyframe(0f, 0f),
                                              new Keyframe(length, 0f));
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(
                        p, typeof(Transform), "localEulerAnglesRaw.x"), zero);
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(
                        p, typeof(Transform), "localEulerAnglesRaw.y"), zero);
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(
                        p, typeof(Transform), "localEulerAnglesRaw.z"), curve);
            }
        }
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.DeleteAsset($"{AnimDir}/{name}.anim");
        AssetDatabase.CreateAsset(clip, $"{AnimDir}/{name}.anim");
        return clip;
    }

    static Dictionary<string,AnimationClip> BuildClips(bool hoe)
    {
        string pre = hoe ? "HoeFarmer" : "LanternPatrol";
        const string H = "Visual/hips";
        const string T = H + "/torso";
        const string AN = T + "/armNearUpper";
        const string AF = T + "/armFarUpper";
        var clips = new Dictionary<string,AnimationClip>();
        clips["idle"] = Clip(pre + "_Idle", 1.6f, true,
            (T, new[]{(0f,0f),(0.8f,2.5f),(1.6f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.8f,0.02f),(1.6f,0f)}),
            (T+"/head", new[]{(0f,0f),(0.8f,-3f),(1.6f,0f)}),
            (T+"/accessoryBellPendant",
                new[]{(0f,-6f),(0.4f,6f),(0.8f,-6f),(1.2f,6f),(1.6f,-6f)}),
            (AN, new[]{(0f,0f),(0.8f,4f),(1.6f,0f)}),
            (AN+"/armNearFore", new[]{(0f,0f),(0.8f,-5f),(1.6f,0f)}),
            (AF, new[]{(0f,0f),(0.8f,-4f),(1.6f,0f)}));
        clips["run"] = Clip(pre + "_Run", 0.5f, true,
            (H, new[]{(0f,-6f),(0.25f,-4f),(0.5f,-6f)}),
            ("Visual|y", new[]{(0f,0f),(0.125f,0.025f),(0.25f,0f),
                               (0.375f,0.025f),(0.5f,0f)}),
            (T, new[]{(0f,-4f),(0.5f,-4f)}),
            (T+"/head", new[]{(0f,5f),(0.5f,5f)}),
            (T+"/accessoryBellPendant",
                new[]{(0f,-14f),(0.25f,14f),(0.5f,-14f)}),
            (H+"/legNearThigh", new[]{(0f,40f),(0.25f,-38f),(0.5f,40f)}),
            (H+"/legNearThigh/legNearShin",
                new[]{(0f,-10f),(0.125f,-8f),(0.25f,-28f),
                       (0.375f,-70f),(0.5f,-10f)}),
            (H+"/legFarThigh", new[]{(0f,-38f),(0.25f,40f),(0.5f,-38f)}),
            (H+"/legFarThigh/legFarShin",
                new[]{(0f,-28f),(0.125f,-70f),(0.25f,-10f),
                       (0.375f,-8f),(0.5f,-28f)}),
            (AN, new[]{(0f,-26f),(0.25f,22f),(0.5f,-26f)}),
            (AN+"/armNearFore", new[]{(0f,-30f),(0.25f,-16f),(0.5f,-30f)}),
            (AF, new[]{(0f,24f),(0.25f,-26f),(0.5f,24f)}),
            (AF+"/armFarFore", new[]{(0f,-20f),(0.25f,-32f),(0.5f,-20f)}));
        if (hoe)
        {
            // raise hoe overhead through the 0.7s windup (trembling
            // at the top), chop at 0.7-0.82, stuck in the ground
            // until 1.3 = the punish window
            clips["attack"] = Clip(pre + "_Attack", 1.3f, false,
                (H, new[]{(0f,0f),(0.7f,6f),(0.82f,-12f),(1.3f,-8f)}),
                ("Visual|y", new[]{(0f,0f),(0.7f,0.04f),(0.82f,-0.07f),
                                   (1.3f,-0.05f)}),
                (T, new[]{(0f,0f),(0.7f,-14f),(0.82f,22f),(1.3f,16f)}),
                (T+"/head", new[]{(0f,0f),(0.7f,8f),(0.82f,-10f),
                                  (1.3f,-6f)}),
                (AN, new[]{(0f,0f),(0.45f,138f),(0.58f,128f),
                           (0.7f,142f),(0.82f,-38f),(1.3f,-30f)}),
                (AN+"/armNearFore",
                    new[]{(0f,0f),(0.45f,34f),(0.7f,40f),(0.82f,8f),
                           (1.3f,6f)}),
                (AN+"/armNearFore/handNear",
                    new[]{(0f,0f),(0.7f,18f),(0.82f,-14f),(1.3f,-10f)}),
                (AF, new[]{(0f,0f),(0.7f,52f),(0.82f,-24f),(1.3f,-18f)}),
                (AF+"/armFarFore",
                    new[]{(0f,0f),(0.7f,72f),(0.82f,6f),(1.3f,4f)}),
                (H+"/legNearThigh",
                    new[]{(0f,0f),(0.7f,-16f),(0.82f,22f),(1.3f,18f)}),
                (H+"/legNearThigh/legNearShin",
                    new[]{(0f,0f),(0.7f,-10f),(0.82f,-20f),(1.3f,-16f)}),
                (H+"/legFarThigh",
                    new[]{(0f,0f),(0.7f,14f),(0.82f,-14f),(1.3f,-10f)}));
        }
        else
        {
            // lift the lantern through the 0.5s windup, low sweep
            // across at 0.5-0.66, recoil hold until 1.0
            clips["attack"] = Clip(pre + "_Attack", 1.0f, false,
                (H, new[]{(0f,0f),(0.5f,8f),(0.66f,-16f),(1.0f,-8f)}),
                ("Visual|y", new[]{(0f,0f),(0.5f,0.03f),(0.66f,-0.04f),
                                   (1.0f,-0.02f)}),
                (T, new[]{(0f,0f),(0.5f,-12f),(0.66f,18f),(1.0f,8f)}),
                (T+"/head", new[]{(0f,0f),(0.5f,7f),(0.66f,-9f),
                                  (1.0f,-4f)}),
                (T+"/accessoryApron",
                    new[]{(0f,0f),(0.5f,-8f),(0.66f,14f),(1.0f,6f)}),
                (AN, new[]{(0f,0f),(0.5f,62f),(0.66f,-52f),(1.0f,-34f)}),
                (AN+"/armNearFore",
                    new[]{(0f,0f),(0.5f,14f),(0.66f,-18f),(1.0f,-8f)}),
                (AN+"/armNearFore/handNear",
                    new[]{(0f,0f),(0.5f,22f),(0.66f,-26f),(1.0f,-12f)}),
                (AF, new[]{(0f,0f),(0.5f,-30f),(0.66f,34f),(1.0f,16f)}),
                (H+"/legNearThigh",
                    new[]{(0f,0f),(0.5f,-12f),(0.66f,18f),(1.0f,10f)}),
                (H+"/legFarThigh",
                    new[]{(0f,0f),(0.5f,12f),(0.66f,-14f),(1.0f,-8f)}));
        }
        clips["hurt"] = Clip(pre + "_Hurt", 0.35f, false,
            (H, new[]{(0f,0f),(0.12f,15f),(0.35f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.12f,0.025f),(0.35f,0f)}),
            (T+"/head", new[]{(0f,0f),(0.12f,20f),(0.35f,0f)}),
            (AN, new[]{(0f,0f),(0.12f,-44f),(0.35f,0f)}),
            (AN+"/armNearFore", new[]{(0f,0f),(0.12f,-30f),(0.35f,0f)}),
            (AF, new[]{(0f,0f),(0.12f,36f),(0.35f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.12f,-13f),(0.35f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.12f,11f),(0.35f,0f)}));
        // bell broken: stand, drop the weapon (code), wave hello
        clips["awake"] = Clip(pre + "_Awake", 1.6f, true,
            (T, new[]{(0f,0f),(0.8f,3f),(1.6f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.4f,0.03f),(0.8f,0f),
                               (1.2f,0.03f),(1.6f,0f)}),
            (T+"/head", new[]{(0f,-6f),(0.8f,4f),(1.6f,-6f)}),
            (AN, new[]{(0f,148f),(0.4f,138f),(0.8f,152f),
                       (1.2f,138f),(1.6f,148f)}),
            (AN+"/armNearFore",
                new[]{(0f,-28f),(0.4f,24f),(0.8f,-28f),(1.2f,24f),
                       (1.6f,-28f)}),
            (AN+"/armNearFore/handNear",
                new[]{(0f,-16f),(0.4f,16f),(0.8f,-16f),(1.2f,16f),
                       (1.6f,-16f)}),
            (AF, new[]{(0f,10f),(0.8f,16f),(1.6f,10f)}));
        return clips;
    }

    static AnimatorController BuildController(string character,
        Dictionary<string,AnimationClip> clips)
    {
        string path = $"{AnimDir}/Villager_{character}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Awake", AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle"); idle.motion = clips["idle"];
        var run = sm.AddState("Run"); run.motion = clips["run"];
        var attack = sm.AddState("Attack"); attack.motion = clips["attack"];
        var hurt = sm.AddState("Hurt"); hurt.motion = clips["hurt"];
        var awake = sm.AddState("Awake"); awake.motion = clips["awake"];
        sm.defaultState = idle;
        var t1 = idle.AddTransition(run);
        t1.AddCondition(AnimatorConditionMode.If, 0, "IsRunning");
        t1.duration = 0.08f;
        var t2 = run.AddTransition(idle);
        t2.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");
        t2.duration = 0.08f;
        foreach (var (state, param) in new[]
                 { (attack, "Attack"), (hurt, "Hurt") })
        {
            var ta = sm.AddAnyStateTransition(state);
            ta.AddCondition(AnimatorConditionMode.If, 0, param);
            ta.duration = 0.03f;
            ta.canTransitionToSelf = false;
            var tb = state.AddTransition(idle);
            tb.hasExitTime = true; tb.exitTime = 0.92f; tb.duration = 0.08f;
        }
        var tw = sm.AddAnyStateTransition(awake);
        tw.AddCondition(AnimatorConditionMode.If, 0, "Awake");
        tw.duration = 0.12f;
        tw.canTransitionToSelf = false; // wave loops, never restarts
        var tw2 = awake.AddTransition(idle);
        tw2.AddCondition(AnimatorConditionMode.IfNot, 0, "Awake");
        tw2.duration = 0.1f;
        return ctrl;
    }

    static void Screenshot(Dictionary<string,AnimationClip> hoe,
                           Dictionary<string,AnimationClip> lan)
    {
        var scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);
        void Place(string character, float x, AnimationClip clip,
                   float t, string head)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"{PrefabDir}/{character}2D.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = new Vector3(x, 0f, 0f);
            var rb = go.GetComponent<Rigidbody2D>();
            if (rb) rb.simulated = false;
            var npc = go.GetComponent<Npc2D>();
            if (npc != null && head != null)
                npc.headRenderer.sprite =
                    AssetDatabase.LoadAssetAtPath<Sprite>(
                        $"{Art}/{character}/{head}.png");
            clip.SampleAnimation(go, t);
        }
        Place("HoeFarmer", -3.6f, hoe["attack"], 0.62f, "headWarn");
        Place("HoeFarmer", -1.2f, hoe["attack"], 0.9f, null);
        Place("LanternPatrol", 1.2f, lan["attack"], 0.45f, "headWarn");
        Place("LanternPatrol", 3.6f, lan["awake"], 0.4f, "headAwake");

        var camGo = new GameObject("Cam");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 2.3f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.68f, 0.82f);
        camGo.transform.position = new Vector3(0f, 1.2f, -10f);
        foreach (var skin in UnityEngine.Object.FindObjectsByType
                     <SpriteSkin>(FindObjectsSortMode.None))
            skin.OnPreviewUpdate();
        var rt = new RenderTexture(1920, 1080, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        tex.Apply();
        string outDir = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile),
            "workspace/your_files/luoxiang2-unity3d/shots");
        Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir,
                           "village_enemies_rig2d_editor.png"),
                           tex.EncodeToPNG());
        Debug.Log("[VillageEnemyRig2D] screenshot "
                  + "village_enemies_rig2d_editor.png");
    }
}
