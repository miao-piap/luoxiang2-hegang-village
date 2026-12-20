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

/// He Shangsheng mini-boss rig (worker 1): layered art from
/// Art2D/HeShangSheng (manifest HE-SHANGSHENG-ART-MANIFEST.md) ->
/// bones + SpriteSkin, hand bell on the hand socket at sorting 52
/// (between forearm 51 and hand 53, fingers over the handle),
/// three expression heads swapped by sprite, boss clips with the
/// extra sub-bones (hands/shoes/far arm/bell pendant).
/// Run BossRig2DBuilder.BuildAll from batchmode (needs a display
/// for the screenshot step: xvfb).
public static class BossRig2DBuilder
{
    const string Art = "Assets/_Project/Art2D/HeShangSheng";
    const string PrefabDir = "Assets/_Project/Prefabs/Rig2D";
    const string AnimDir = "Assets/_Project/Animations/Rig2D";
    const float PPU = 256f;

    // creation order: parents before children
    static readonly string[] PartNames =
    {
        "legFarThigh","legFarShin","shoeFar","legNearThigh","legNearShin",
        "shoeNear","torso","accessoryBellPendant","head","armFarUpper",
        "armFarFore","handFar","armNearUpper","armNearFore","handNear",
    };
    static readonly Dictionary<string,string> Parent =
        new Dictionary<string,string>
    {
        {"legFarThigh","hips"},{"legFarShin","legFarThigh"},
        {"shoeFar","legFarShin"},{"legNearThigh","hips"},
        {"legNearShin","legNearThigh"},{"shoeNear","legNearShin"},
        {"torso","hips"},{"accessoryBellPendant","torso"},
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
        ImportTextures();
        WriteSkinningData();
        var clips = BuildClips();
        var ctrl = BuildController(clips);
        BuildCharacter(ctrl);
        Screenshot(clips);
        AssetDatabase.SaveAssets();
        Debug.Log("[BossRig2D] BUILD ALL DONE");
    }

    static void ImportTextures()
    {
        foreach (var path in Directory.GetFiles(Art, "*.png"))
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

    static Dictionary<string,Part> ReadRig()
    {
        string json = File.ReadAllText($"{Art}/rig.json");
        var parts = new Dictionary<string,Part>();
        foreach (var name in new List<string>(PartNames) { "weapon" })
        {
            var m = Regex.Match(json, "\"" + name +
                "\"\\s*:\\s*\\{[^}]*\"pivot\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+)\\s*\\]" +
                "[^}]*\"bbox\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+),\\s*(\\d+),\\s*(\\d+)\\s*\\]" +
                "[^}]*\"order\"\\s*:\\s*(\\d+)");
            if (!m.Success) throw new Exception($"rig parse failed {name}");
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

    static GameObject BuildCharacter(AnimatorController controller)
    {
        var parts = ReadRig();
        var root = new GameObject("HeShangSheng2D");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var hips = new GameObject("hips");
        hips.transform.SetParent(visual.transform, false);
        hips.transform.localPosition = ImgToWorld(parts["torso"].pivot);
        var bones = new Dictionary<string,Transform>
            { {"hips", hips.transform} };
        SpriteRenderer headSr = null;

        foreach (var name in PartNames)
        {
            var part = parts[name];
            var go = new GameObject(name);
            go.transform.SetParent(bones[Parent[name]], false);
            go.transform.localPosition = ImgToWorld(part.pivot)
                - WorldOf(bones[Parent[name]], visual.transform);
            bones[name] = go.transform;

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/{name}.png");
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

        // hand bell: separate layer on the hand socket, sorting 52
        // (forearm 51 < bell 52 < hand 53: fingers cover the handle)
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
            id = "handbell", displayName = "Hand Bell",
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/weapon.png"),
            localOffset = woffset, damage = 0f, range = 1.6f,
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
        // 412px tall at PPU 256 = 1.61u (manifest: not Luo's box)
        col.size = new Vector2(0.5f, 1.61f);
        col.offset = new Vector2(0f, 0.8f);
        var boss = root.AddComponent<BossHeShangSheng2D>();
        boss.animator = animator;
        boss.visual = visual.transform;
        boss.headRenderer = headSr;
        boss.headSmug = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/headSmug.png");
        boss.headHurt = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/headHurt.png");
        boss.headDown = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/headDown.png");
        boss.telegraphBell = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/TelegraphBellWarn.png");
        boss.telegraphSonic = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/TelegraphSonicWarn.png");

        string path = $"{PrefabDir}/HeShangSheng2D.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log($"[BossRig2D] prefab {path}");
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

    /// Same skinning write as VillagerRig2DBuilder: grid mesh per
    /// part, vertices weighted between part bone and parent bone.
    static void WriteSkinningData()
    {
        var parts = ReadRig();
        foreach (var name in PartNames)
        {
            var part = parts[name];
            string path = $"{Art}/{name}.png";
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
            for (int x = 0; x < N; x++)
            {
                edges.Add(new Vector2Int(x, x + 1));
                edges.Add(new Vector2Int(N * (N + 1) + x,
                                         N * (N + 1) + x + 1));
            }
            for (int y = 0; y < N; y++)
            {
                edges.Add(new Vector2Int(y * (N + 1), (y + 1) * (N + 1)));
                edges.Add(new Vector2Int(y * (N + 1) + N,
                                         (y + 1) * (N + 1) + N));
            }
            meshProvider.SetEdges(guid, edges.ToArray());
            provider.Apply();
            (AssetImporter.GetAtPath(path) as TextureImporter)
                .SaveAndReimport();
        }
        Debug.Log("[BossRig2D] skinning data written");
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

    static Dictionary<string,AnimationClip> BuildClips()
    {
        const string H = "Visual/hips";
        const string T = H + "/torso";
        const string AN = T + "/armNearUpper";
        const string AF = T + "/armFarUpper";
        var clips = new Dictionary<string,AnimationClip>();
        // smug idle: breathing, pendant sway, bell arm loose
        clips["idle"] = Clip("Boss_Idle", 1.6f, true,
            (T, new[]{(0f,0f),(0.8f,2.5f),(1.6f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.8f,0.02f),(1.6f,0f)}),
            (T+"/head", new[]{(0f,0f),(0.8f,-3f),(1.6f,0f)}),
            (T+"/accessoryBellPendant",
                new[]{(0f,-6f),(0.4f,6f),(0.8f,-6f),(1.2f,6f),(1.6f,-6f)}),
            (AN, new[]{(0f,0f),(0.8f,4f),(1.6f,0f)}),
            (AN+"/armNearFore", new[]{(0f,0f),(0.8f,-5f),(1.6f,0f)}),
            (AF, new[]{(0f,0f),(0.8f,-4f),(1.6f,0f)}));
        clips["run"] = Clip("Boss_Run", 0.5f, true,
            (H, new[]{(0f,-10f),(0.25f,-8f),(0.5f,-10f)}),
            ("Visual|y", new[]{(0f,0f),(0.125f,0.025f),(0.25f,0f),
                               (0.375f,0.025f),(0.5f,0f)}),
            (T, new[]{(0f,-6f),(0.5f,-6f)}),
            (T+"/head", new[]{(0f,8f),(0.5f,8f)}),
            (T+"/accessoryBellPendant",
                new[]{(0f,-14f),(0.25f,14f),(0.5f,-14f)}),
            (H+"/legNearThigh", new[]{(0f,42f),(0.25f,-40f),(0.5f,42f)}),
            (H+"/legNearThigh/legNearShin",
                new[]{(0f,-10f),(0.125f,-8f),(0.25f,-28f),
                       (0.375f,-70f),(0.5f,-10f)}),
            (H+"/legFarThigh", new[]{(0f,-40f),(0.25f,42f),(0.5f,-40f)}),
            (H+"/legFarThigh/legFarShin",
                new[]{(0f,-28f),(0.125f,-70f),(0.25f,-10f),
                       (0.375f,-8f),(0.5f,-28f)}),
            (AN, new[]{(0f,-34f),(0.25f,30f),(0.5f,-34f)}),
            (AN+"/armNearFore", new[]{(0f,-40f),(0.25f,-20f),(0.5f,-40f)}),
            (AF, new[]{(0f,30f),(0.25f,-32f),(0.5f,30f)}),
            (AF+"/armFarFore", new[]{(0f,-24f),(0.25f,-38f),(0.5f,-24f)}));
        // sonic windup: bell arm raised and shaking harder and harder
        clips["bell"] = Clip("Boss_AttackBell", 0.8f, false,
            (T, new[]{(0f,0f),(0.3f,10f),(0.8f,-8f)}),
            (T+"/head", new[]{(0f,0f),(0.3f,-10f),(0.8f,6f)}),
            (T+"/accessoryBellPendant",
                new[]{(0f,0f),(0.2f,18f),(0.4f,-18f),(0.6f,22f),(0.8f,-10f)}),
            (AN, new[]{(0f,0f),(0.25f,-128f),(0.35f,-112f),(0.45f,-132f),
                       (0.55f,-110f),(0.65f,-134f),(0.8f,-70f)}),
            (AN+"/armNearFore",
                new[]{(0f,0f),(0.25f,-30f),(0.4f,-8f),(0.55f,-34f),
                       (0.7f,-6f),(0.8f,-18f)}),
            (AN+"/armNearFore/handNear",
                new[]{(0f,0f),(0.3f,24f),(0.45f,-24f),(0.6f,26f),
                       (0.8f,0f)}),
            (AF, new[]{(0f,0f),(0.3f,34f),(0.8f,10f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.3f,-12f),(0.8f,6f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.3f,12f),(0.8f,-6f)}));
        // slam: crouch, both arms + bell overhead, smash down, hold
        clips["slam"] = Clip("Boss_AttackSlam", 1.0f, false,
            (H, new[]{(0f,0f),(0.3f,8f),(0.55f,-14f),(0.72f,16f),
                      (1.0f,8f)}),
            ("Visual|y", new[]{(0f,0f),(0.3f,-0.06f),(0.55f,0.05f),
                               (0.72f,-0.08f),(1.0f,-0.03f)}),
            (T, new[]{(0f,0f),(0.3f,14f),(0.55f,-16f),(0.72f,24f),
                      (1.0f,14f)}),
            (T+"/head", new[]{(0f,0f),(0.3f,-8f),(0.72f,14f),(1.0f,8f)}),
            (AN, new[]{(0f,0f),(0.3f,-60f),(0.55f,-165f),(0.72f,42f),
                       (1.0f,30f)}),
            (AN+"/armNearFore",
                new[]{(0f,0f),(0.55f,-36f),(0.72f,10f),(1.0f,6f)}),
            (AF, new[]{(0f,0f),(0.3f,-40f),(0.55f,-140f),(0.72f,30f),
                       (1.0f,20f)}),
            (AF+"/armFarFore",
                new[]{(0f,0f),(0.55f,-30f),(0.72f,8f),(1.0f,4f)}),
            (H+"/legNearThigh",
                new[]{(0f,0f),(0.3f,-20f),(0.55f,16f),(0.72f,-24f),
                       (1.0f,-16f)}),
            (H+"/legNearThigh/legNearShin",
                new[]{(0f,0f),(0.3f,-26f),(0.72f,-18f),(1.0f,-12f)}),
            (H+"/legFarThigh",
                new[]{(0f,0f),(0.3f,16f),(0.55f,-14f),(0.72f,20f),
                       (1.0f,14f)}));
        clips["hurt"] = Clip("Boss_Hurt", 0.4f, false,
            (H, new[]{(0f,0f),(0.14f,18f),(0.4f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.14f,0.025f),(0.4f,0f)}),
            (T+"/head", new[]{(0f,0f),(0.14f,24f),(0.4f,0f)}),
            (AN, new[]{(0f,0f),(0.14f,-52f),(0.4f,0f)}),
            (AN+"/armNearFore", new[]{(0f,0f),(0.14f,-38f),(0.4f,0f)}),
            (AF, new[]{(0f,0f),(0.14f,42f),(0.4f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.14f,-16f),(0.4f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.14f,14f),(0.4f,0f)}));
        // bell breaks: fall back and stay down, X-eyes face swapped in
        clips["down"] = Clip("Boss_Down", 0.75f, false,
            (H, new[]{(0f,0f),(0.5f,-82f),(0.75f,-80f)}),
            (T+"/head", new[]{(0f,0f),(0.5f,-14f),(0.75f,-12f)}),
            (AN, new[]{(0f,0f),(0.5f,-60f),(0.75f,-55f)}),
            (AN+"/armNearFore", new[]{(0f,0f),(0.5f,-28f),(0.75f,-25f)}),
            (AF, new[]{(0f,0f),(0.5f,48f),(0.75f,45f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.5f,16f),(0.75f,14f)}),
            (H+"/legNearThigh/legNearShin",
                new[]{(0f,0f),(0.5f,-20f),(0.75f,-18f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.5f,-12f),(0.75f,-10f)}));
        return clips;
    }

    static AnimatorController BuildController(
        Dictionary<string,AnimationClip> clips)
    {
        string path = $"{AnimDir}/Boss_HeShangSheng.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("AttackBell", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("AttackSlam", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Down", AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle"); idle.motion = clips["idle"];
        var run = sm.AddState("Run"); run.motion = clips["run"];
        var bell = sm.AddState("AttackBell"); bell.motion = clips["bell"];
        var slam = sm.AddState("AttackSlam"); slam.motion = clips["slam"];
        var hurt = sm.AddState("Hurt"); hurt.motion = clips["hurt"];
        var down = sm.AddState("Down"); down.motion = clips["down"];
        sm.defaultState = idle;
        var t1 = idle.AddTransition(run);
        t1.AddCondition(AnimatorConditionMode.If, 0, "IsRunning");
        t1.duration = 0.08f;
        var t2 = run.AddTransition(idle);
        t2.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");
        t2.duration = 0.08f;
        foreach (var (state, param) in new[]
                 { (bell, "AttackBell"), (slam, "AttackSlam"),
                   (hurt, "Hurt") })
        {
            var ta = sm.AddAnyStateTransition(state);
            ta.AddCondition(AnimatorConditionMode.If, 0, param);
            ta.duration = 0.03f;
            ta.canTransitionToSelf = false;
            var tb = state.AddTransition(idle);
            tb.hasExitTime = true; tb.exitTime = 0.92f; tb.duration = 0.08f;
        }
        var td = sm.AddAnyStateTransition(down);
        td.AddCondition(AnimatorConditionMode.If, 0, "Down");
        td.duration = 0.05f;
        td.canTransitionToSelf = false; // stay down, no clip restart
        return ctrl;
    }

    static void Screenshot(Dictionary<string,AnimationClip> clips)
    {
        var scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);
        void Place(float x, AnimationClip clip, float t, string head)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"{PrefabDir}/HeShangSheng2D.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = new Vector3(x, 0f, 0f);
            var rb = go.GetComponent<Rigidbody2D>();
            if (rb) rb.simulated = false;
            var boss = go.GetComponent<BossHeShangSheng2D>();
            if (boss != null && head != null)
                boss.headRenderer.sprite =
                    AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/{head}.png");
            clip.SampleAnimation(go, t);
        }
        Place(-3.3f, clips["idle"], 0.4f, null);
        Place(-1.1f, clips["bell"], 0.45f, null);
        Place(1.1f, clips["slam"], 0.72f, "headHurt");
        Place(3.3f, clips["down"], 0.75f, "headDown");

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
        File.WriteAllBytes(Path.Combine(outDir, "boss_rig2d_editor.png"),
                           tex.EncodeToPNG());
        Debug.Log("[BossRig2D] screenshot boss_rig2d_editor.png");
    }
}
