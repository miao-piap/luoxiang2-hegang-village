using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D.Animation;
using UnityEditor.U2D.Sprites;
using Luo2.Rig2D;

/// Builds the 2D skeletal-animation version of Luo2:
/// layered anime art -> bones + SpriteSkin skinning + two-bone IK,
/// weapons as separate objects on the hand bone (swap/unlock),
/// Idle/Run/Attack clips + Animator, playable scene, proof screenshot.
public static class Rig2DBuilder
{
    const string Art = "Assets/_Project/Art2D";
    const string PrefabDir = "Assets/_Project/Prefabs/Rig2D";
    const string AnimDir = "Assets/_Project/Animations/Rig2D";
    const float PPU = 256f;

    struct Part { public string name; public Vector2 pivot; public int[] bbox; public int order; }
    static readonly string[] PartNames =
        { "legFarThigh","legFarShin","armFar","legNearThigh","legNearShin","torso","head","armNearUpper","armNearFore","weapon" };
    static readonly Dictionary<string,string> Parent = new Dictionary<string,string>
    {
        {"torso","hips"},{"head","hips"},{"armFar","hips"},{"armNearUpper","hips"},
        {"legNearThigh","hips"},{"legFarThigh","hips"},
        {"armNearFore","armNearUpper"},{"legNearShin","legNearThigh"},{"legFarShin","legFarThigh"},
    };

    public static void BuildAll()
    {
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(AnimDir);
        ImportTextures();
        // Cutout rig: each part sprite is parented to its bone (rigid
        // rotation, joint caps painted in the art). SpriteSkin mesh
        // deformation was not following bones in screenshots and
        // stretched inpainted areas into grey blocks.
        var clips = BuildClips();
        var controller = BuildController(clips);
        var luo = BuildCharacter("LuoXiang", controller, true);
        var xia = BuildCharacter("XiaWeisong", controller, true);
        var guard = BuildCharacter("Guard", controller, false);
        BuildScene(luo, xia, guard);
        Screenshot(luo, xia, guard, clips);
        AssetDatabase.SaveAssets();
        Debug.Log("[Rig2D] BUILD ALL DONE");
    }

    public static void ScreenshotOnly()
    {
        var clips = new Dictionary<string,AnimationClip> {
            {"idle", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Idle.anim")},
            {"run", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Run.anim")},
            {"attack", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Attack.anim")} };
        Screenshot(AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/LuoXiang2D.prefab"),
                   AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/XiaWeisong2D.prefab"),
                   AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Guard2D.prefab"), clips);
        Debug.Log("[Rig2D] SCREENSHOT DONE");
    }

    static void ImportTextures()
    {
        foreach (var path in Directory.GetFiles(Art, "*.png", SearchOption.AllDirectories))
        {
            string asset = path.Replace('\\','/');
            var imp = AssetImporter.GetAtPath(asset) as TextureImporter;
            if (imp == null) continue;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = PPU;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        AssetDatabase.Refresh();
    }

    static Dictionary<string,Part> ReadRig(string character)
    {
        string json = File.ReadAllText($"{Art}/{character}/rig.json");
        var parts = new Dictionary<string,Part>();
        foreach (var name in PartNames)
        {
            var m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\\{[^}]*\"pivot\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+)\\s*\\][^}]*\"bbox\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+),\\s*(\\d+),\\s*(\\d+)\\s*\\][^}]*\"order\"\\s*:\\s*(\\d+)");
            if (!m.Success) throw new Exception($"rig parse failed {character}/{name}");
            parts[name] = new Part {
                name = name,
                pivot = new Vector2(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)),
                bbox = new[]{int.Parse(m.Groups[3].Value),int.Parse(m.Groups[4].Value),int.Parse(m.Groups[5].Value),int.Parse(m.Groups[6].Value)},
                order = int.Parse(m.Groups[7].Value) };
        }
        return parts;
    }

    static Vector3 ImgToWorld(Vector2 px) => new Vector3((px.x - 256f) / PPU, (512f - px.y) / PPU, 0f);

    static GameObject BuildCharacter(string character, AnimatorController controller, bool hero)
    {
        var parts = ReadRig(character);
        var root = new GameObject(character + "2D");
        var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
        var hips = new GameObject("hips"); hips.transform.SetParent(visual.transform, false);
        hips.transform.localPosition = ImgToWorld(parts["torso"].pivot);
        var bones = new Dictionary<string,Transform> { {"hips", hips.transform} };

        foreach (var name in PartNames)
        {
            if (name == "weapon") continue;
            var part = parts[name];
            Transform bone;
            if (name == "torso") bone = hips.transform;
            else
            {
                var go = new GameObject(name);
                go.transform.SetParent(bones[Parent[name]], false);
                go.transform.localPosition = ImgToWorld(part.pivot) - WorldOf(bones[Parent[name]], visual.transform);
                bone = go.transform;
            }
            bones[name] = bone;

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/{character}/{name}.png");
            var sgo = new GameObject(name + "_sprite");
            // Classic cutout: sprite parented to its bone, offset so
            // the bone pivot sits at the joint in the art.
            sgo.transform.SetParent(bone, false);
            var center = new Vector2((part.bbox[0] + part.bbox[2]) / 2f, (part.bbox[1] + part.bbox[3]) / 2f);
            sgo.transform.localPosition = new Vector3(
                (center.x - part.pivot.x) / PPU, -(center.y - part.pivot.y) / PPU, 0f);
            var sr = sgo.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = part.order;
            if (name.StartsWith("legFar") || name == "armFar")
                sr.color = new Color(0.82f, 0.85f, 0.92f); // far side shading
        }

        // hand socket + weapon (separate object, swapable/unlockable)
        var hand = new GameObject("handSocket");
        hand.transform.SetParent(bones["armNearFore"], false);
        hand.transform.localPosition = ImgToWorld(parts["weapon"].pivot) - WorldOf(bones["armNearFore"], visual.transform);
        var socket = hand.AddComponent<WeaponSocket2D>();
        var wpart = parts["weapon"];
        var wcenter = new Vector2((wpart.bbox[0] + wpart.bbox[2]) / 2f, (wpart.bbox[1] + wpart.bbox[3]) / 2f);
        var woffset = new Vector3((wcenter.x - wpart.pivot.x) / PPU, -(wcenter.y - wpart.pivot.y) / PPU, 0f);
        string startId = character == "LuoXiang" ? "hammer" : character == "XiaWeisong" ? "wrench" : "baton";
        string startName = character == "LuoXiang" ? "Hammer" : character == "XiaWeisong" ? "Wrench" : "Baton";
        // Heroes use the clean standalone weapon art (grip pivot
        // (40,128) in a 256 canvas, same formula as AddExtraWeapon);
        // the per-character weapon.png cut from the key art carries
        // clothing fragments. NPCs keep their own cut-out weapon.
        bool heroStart = character == "LuoXiang" || character == "XiaWeisong";
        var startOffset = heroStart
            ? new Vector3((128f - 40f) / PPU, 0f, 0f) : woffset;
        socket.weapons.Add(new WeaponSocket2D.WeaponEntry {
            id = startId, displayName = startName,
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(heroStart
                ? $"{Art}/Weapons/{startName}.png"
                : $"{Art}/{character}/weapon.png"),
            localOffset = startOffset,
            localAngle = heroStart ? -55f : 0f,
            // damage/poiseBonus = bonus over hero panel (Luo 25/25, Xia 10/6)
            damage = character == "LuoXiang" ? 5f : 2f,
            poiseBonus = character == "LuoXiang" ? 10f : 2f,
            range = 1.55f, unlocked = false }); // earned by pickup, never owned at start
        if (heroStart)
        {
            // shared pool: both heroes get every weapon;
            // attack style differs per hero x weapon
            if (character == "XiaWeisong")
                AddExtraWeapon(socket, "hammer", "Hammer", "Hammer", 5f, 10f, 1.55f);
            AddExtraWeapon(socket, "pipe", "Steel Pipe", "SteelPipe", 3f, 4f, 2.6f);
            AddExtraWeapon(socket, "hoe", "Hoe", "Hoe", 4f, 5f, 2.2f);
            AddExtraWeapon(socket, "pole", "Carrying Pole", "CarryingPole", 3f, 6f, 2.8f);
            AddExtraWeapon(socket, "shotgun", "Shotgun", "Shotgun", 14f, 18f, 5.5f);
            AddExtraWeapon(socket, "sign", "Road Sign", "RoadSign", 4f, 6f, 1.9f);
            AddExtraWeapon(socket, "chainsaw", "Chainsaw", "Chainsaw", 9f, 8f, 1.7f);
            if (character == "LuoXiang")
                AddExtraWeapon(socket, "wrench", "Wrench", "Wrench", 2f, 2f, 1.55f);
            AddExtraWeapon(socket, "pistol", "Pistol", "Pistol", 6f, 3f, 9f);
            AddExtraWeapon(socket, "screwdriver", "Screwdriver", "Screwdriver", 1f, 1f, 1.25f);
            AddExtraWeapon(socket, "smg", "SMG", "SMG", 4f, 2f, 8f);
            AddExtraWeapon(socket, "nailgun", "Nail Gun", "NailGun", 3f, 2f, 7f);
        }
        socket.currentIndex = 0;
        var wsr = hand.AddComponent<SpriteRenderer>();
        wsr.sprite = socket.weapons[0].sprite;
        wsr.sortingOrder = 60;
        socket.gripLocalPosition = hand.transform.localPosition;
        hand.transform.localPosition += socket.weapons[0].localOffset;

        // two-bone IK chains (arm aim + legs), weight 0 = Animator pose
        AddIK(root, bones["armNearUpper"], bones["armNearFore"], hand.transform, "IK_ArmNear", -1f);
        AddIK(root, bones["legNearThigh"], bones["legNearShin"], bones["legNearShin"], "IK_LegNear", 1f);
        AddIK(root, bones["legFarThigh"], bones["legFarShin"], bones["legFarShin"], "IK_LegFar", 1f);

        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        var rb = root.AddComponent<Rigidbody2D>();
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var col = root.AddComponent<CapsuleCollider2D>();
        col.size = new Vector2(0.55f, 1.75f); col.offset = new Vector2(0f, 0.875f);
        if (hero)
        {
            var ctrl = root.AddComponent<Hero2DController>();
            ctrl.animator = animator; ctrl.weaponSocket = socket; ctrl.visual = visual.transform;
        }
        else
        {
            var npc = root.AddComponent<Npc2D>();
            npc.animator = animator; npc.visual = visual.transform;
        }

        string path = $"{PrefabDir}/{character}2D.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log($"[Rig2D] prefab {path}");
        return prefab;
    }

    static Vector3 WorldOf(Transform bone, Transform visual)
    {
        // bone position in character space (visual at origin during build)
        Vector3 p = Vector3.zero;
        for (var t = bone; t != null && t != visual; t = t.parent) p += t.localPosition;
        return p;
    }

    static void AddExtraWeapon(WeaponSocket2D socket, string id, string label, string file, float dmg, float poise, float range)
    {
        socket.weapons.Add(new WeaponSocket2D.WeaponEntry {
            id = id, displayName = label,
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/Weapons/{file}.png"),
            // grip pivot (40,128) in 256 canvas -> sprite centre offset
            localOffset = new Vector3((128f - 40f) / PPU, 0f, 0f),
            localAngle = -55f, damage = dmg, poiseBonus = poise, range = range, unlocked = false });
    }

    static void AddIK(GameObject root, Transform a, Transform b, Transform end, string name, float bend)
    {
        var go = new GameObject(name); go.transform.SetParent(root.transform, false);
        var target = new GameObject(name + "_Target"); target.transform.SetParent(root.transform, false);
        target.transform.position = end.position;
        var ik = go.AddComponent<TwoBoneIK2D>();
        ik.root = a; ik.mid = b; ik.end = end; ik.target = target.transform;
        ik.weight = 0f; ik.bendSign = bend;
    }

    /// Real skinning via official Sprite Editor data providers:
    /// grid mesh over each part sprite, vertices weighted between the
    /// part bone and its parent bone (blend near the joint), stored in
    /// the texture importer; SpriteSkin (com.unity.2d.animation) deforms.
    static void WriteAllSkinningData()
    {
        foreach (var character in new[]{"LuoXiang","XiaWeisong","Guard"})
        {
            var parts = ReadRig(character);
            foreach (var name in PartNames)
            {
                if (name == "weapon") continue;
                var part = parts[name];
                string path = $"{Art}/{character}/{name}.png";
                // Sprite Editor skinning data is in PIXEL space, origin at
                // sprite rect bottom-left, y up.
                var pivotLocal = new Vector2(part.pivot.x - part.bbox[0], part.bbox[3] - part.pivot.y);
                string parentName = Parent[name];
                Vector2 parentPivot = parentName == "hips" ? parts["torso"].pivot : parts[parentName].pivot;
                var parentLocal = new Vector2(parentPivot.x - part.bbox[0], part.bbox[3] - parentPivot.y);
                float w = part.bbox[2] - part.bbox[0], h = part.bbox[3] - part.bbox[1];
                const int N = 6;
                var verts = new Vertex2DMetaData[(N + 1) * (N + 1)];
                for (int y = 0; y <= N; y++)
                for (int x = 0; x <= N; x++)
                {
                    int i = y * (N + 1) + x;
                    var v = new Vector2(w * x / N, h * y / N);
                    float own = Mathf.Clamp01(Vector2.Distance(v, pivotLocal) / (0.06f * PPU));
                    verts[i] = new Vertex2DMetaData { position = v,
                        boneWeight = new BoneWeight { boneIndex0 = 0, weight0 = own, boneIndex1 = 1, weight1 = 1f - own } };
                }
                var indices = new List<int>();
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int a = y * (N + 1) + x, b = a + 1, c = a + N + 1, d = c + 1;
                    indices.Add(a); indices.Add(b); indices.Add(c);
                    indices.Add(b); indices.Add(d); indices.Add(c);
                }
                var factories = new SpriteDataProviderFactories();
                factories.Init();
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var provider = factories.GetSpriteEditorDataProviderFromObject(tex);
                provider.InitSpriteEditorDataProvider();
                var rects = provider.GetSpriteRects();
                var guid = rects[0].spriteID;
                var boneProvider = provider.GetDataProvider<ISpriteBoneDataProvider>();
                boneProvider.SetBones(guid, new List<UnityEngine.U2D.SpriteBone> {
                    new UnityEngine.U2D.SpriteBone { name = name, guid = GUID.Generate().ToString(), position = pivotLocal,
                        rotation = Quaternion.identity, length = 0.3f * PPU, parentId = -1 },
                    new UnityEngine.U2D.SpriteBone { name = parentName, guid = GUID.Generate().ToString(), position = parentLocal,
                        rotation = Quaternion.identity, length = 0.3f * PPU, parentId = -1 } });
                var meshProvider = provider.GetDataProvider<ISpriteMeshDataProvider>();
                meshProvider.SetVertices(guid, verts);
                meshProvider.SetIndices(guid, indices.ToArray());
                var edges = new List<Vector2Int>();
                for (int x = 0; x < N; x++) { edges.Add(new Vector2Int(x, x + 1)); edges.Add(new Vector2Int(N * (N + 1) + x, N * (N + 1) + x + 1)); }
                for (int y = 0; y < N; y++) { edges.Add(new Vector2Int(y * (N + 1), (y + 1) * (N + 1))); edges.Add(new Vector2Int(y * (N + 1) + N, (y + 1) * (N + 1) + N)); }
                meshProvider.SetEdges(guid, edges.ToArray());
                provider.Apply();
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                imp.SaveAndReimport();
            }
        }
        Debug.Log("[Rig2D] skinning data written (bones+weights per part)");
    }

    static void AddSkinning(GameObject sgo, SpriteRenderer sr, Sprite sprite,
                            Transform bone, Transform parentBone, Vector3 offset, Vector2 pivotLocal)
    {
        var skin = sgo.AddComponent<SpriteSkin>();
        skin.SetBoneTransforms(new[] { bone, parentBone });
        skin.SetRootBone(bone.root.Find("Visual") ?? FindHips(bone));
        skin.alwaysUpdate = true;
        skin.forceCpuDeformation = true;
    }

    static Transform FindHips(Transform t)
    {
        for (var c = t; c != null; c = c.parent) if (c.name == "hips") return c;
        return t;
    }

    // ---------- animation clips (bone rotations, no sliding) ----------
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
                    EditorCurveBinding.FloatCurve(p, typeof(Transform), "localPosition.y"), curve);
            }
            else
            {
                // euler curves need all three axes to bake into runtime curves
                var zero = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(length, 0f));
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(p, typeof(Transform), "localEulerAnglesRaw.x"), zero);
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(p, typeof(Transform), "localEulerAnglesRaw.y"), zero);
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(p, typeof(Transform), "localEulerAnglesRaw.z"), curve);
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
        var idle = Clip("Rig2D_Idle", 1.6f, true,
            (H, new[]{(0f,0f),(0.8f,2.2f),(1.6f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.8f,0.02f),(1.6f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.8f,-2f),(1.6f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.8f,3.5f),(1.6f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.8f,-4f),(1.6f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.8f,-3f),(1.6f,0f)}));
        var run = Clip("Rig2D_Run", 0.56f, true,
            (H, new[]{(0f,-9f),(0.28f,-7f),(0.56f,-9f)}),
            ("Visual|y", new[]{(0f,0f),(0.14f,0.025f),(0.28f,0f),(0.42f,0.025f),(0.56f,0f)}),
            (H+"/head", new[]{(0f,7f),(0.56f,7f)}),
            (H+"/legNearThigh", new[]{(0f,40f),(0.28f,-38f),(0.56f,40f)}),
            (H+"/legNearThigh/legNearShin", new[]{(0f,-10f),(0.14f,-8f),(0.28f,-28f),(0.42f,-70f),(0.56f,-10f)}),
            (H+"/legFarThigh", new[]{(0f,-38f),(0.28f,40f),(0.56f,-38f)}),
            (H+"/legFarThigh/legFarShin", new[]{(0f,-28f),(0.14f,-70f),(0.28f,-10f),(0.42f,-8f),(0.56f,-28f)}),
            (H+"/armNearUpper", new[]{(0f,-32f),(0.28f,30f),(0.56f,-32f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,-38f),(0.28f,-18f),(0.56f,-38f)}),
            (H+"/armFar", new[]{(0f,12f),(0.28f,-12f),(0.56f,12f)}));
        var attack = Clip("Rig2D_Attack", 0.48f, false,
            (H, new[]{(0f,0f),(0.16f,10f),(0.27f,-16f),(0.48f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.16f,-6f),(0.27f,10f),(0.48f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.16f,-122f),(0.27f,58f),(0.48f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.16f,-42f),(0.27f,14f),(0.48f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.16f,12f),(0.27f,-8f),(0.48f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.16f,-14f),(0.27f,20f),(0.48f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.16f,16f),(0.27f,-18f),(0.48f,0f)}));
        return new Dictionary<string,AnimationClip> {{"idle",idle},{"run",run},{"attack",attack}};
    }

    static AnimatorController BuildController(Dictionary<string,AnimationClip> clips)
    {
        string path = $"{AnimDir}/Rig2D.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle"); idle.motion = clips["idle"];
        var run = sm.AddState("Run"); run.motion = clips["run"];
        var attack = sm.AddState("Attack"); attack.motion = clips["attack"];
        sm.defaultState = idle;
        var t1 = idle.AddTransition(run); t1.AddCondition(AnimatorConditionMode.If, 0, "IsRunning"); t1.duration = 0.08f;
        var t2 = run.AddTransition(idle); t2.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning"); t2.duration = 0.08f;
        var t3 = sm.AddAnyStateTransition(attack); t3.AddCondition(AnimatorConditionMode.If, 0, "Attack"); t3.duration = 0.03f;
        var t4 = attack.AddTransition(idle); t4.hasExitTime = true; t4.exitTime = 0.92f; t4.duration = 0.08f;
        return ctrl;
    }

    // ---------- playable scene ----------
    static void BuildScene(GameObject luoPrefab, GameObject xiaPrefab, GameObject guardPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bg = new GameObject("Background");
        var bgsr = bg.AddComponent<SpriteRenderer>();
        bgsr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/bg_city.png");
        bgsr.sortingOrder = -100;
        bg.transform.position = new Vector3(4f, 2.4f, 5f);
        bg.transform.localScale = Vector3.one * 2.6f;

        var ground = new GameObject("Ground");
        ground.transform.position = new Vector3(4f, -0.5f, 0f);
        var gcol = ground.AddComponent<BoxCollider2D>(); gcol.size = new Vector2(60f, 1f);
        var gsr = ground.AddComponent<SpriteRenderer>();
        gsr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/Weapons/SteelPipe.png");
        gsr.color = new Color(0.16f, 0.17f, 0.2f); gsr.sortingOrder = -50;
        ground.transform.localScale = new Vector3(60f, 1f, 1f);

        var luo = (GameObject)PrefabUtility.InstantiatePrefab(luoPrefab);
        luo.transform.position = new Vector3(0f, 0.05f, 0f);
        var xia = (GameObject)PrefabUtility.InstantiatePrefab(xiaPrefab);
        xia.transform.position = new Vector3(-1.6f, 0.05f, 0f);
        var lc = luo.GetComponent<Hero2DController>();
        var xc = xia.GetComponent<Hero2DController>();
        lc.partner = xc; xc.partner = lc; xc.isActive = false;

        for (int i = 0; i < 3; i++)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(guardPrefab);
            g.name = "GuardNPC_" + i;
            g.transform.position = new Vector3(5.5f + i * 3.2f, 0.05f, 0f);
            g.GetComponent<Npc2D>().target = luo.transform;
        }

        // weapon unlock pickups (walk over -> unlock + equip, Q swaps)
        string[][] pickups = { new[]{"pipe","Steel Pipe","SteelPipe"}, new[]{"sign","Road Sign","RoadSign"},
                               new[]{"screwdriver","Screwdriver","Screwdriver"}, new[]{"nailgun","Nail Gun","NailGun"} };
        for (int i = 0; i < pickups.Length; i++)
        {
            var p = new GameObject("Pickup_" + pickups[i][0]);
            p.transform.position = new Vector3(2.2f + i * 1.4f, 0.85f, 0f);
            var sr = p.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/Weapons/{pickups[i][2]}.png");
            sr.sortingOrder = 70;
            var trig = p.AddComponent<CircleCollider2D>(); trig.isTrigger = true; trig.radius = 0.55f;
            var pk = p.AddComponent<WeaponPickup2D>();
            pk.weaponId = pickups[i][0]; pk.label = pickups[i][1];
        }

        var camGo = new GameObject("Main Camera");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 2.9f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.68f, 0.82f);
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0f, 1.7f, -10f);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow2D>();
        follow.target = luo.transform; follow.height = 1.7f;

        var canvas = new GameObject("HUD");
        var cv = canvas.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay;
        var textGo = new GameObject("Help");
        textGo.transform.SetParent(canvas.transform, false);
        var text = textGo.AddComponent<UnityEngine.UI.Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 22; text.color = Color.white;
        text.text = "A/D Move  Space Jump  J Attack  Q Swap Weapon  Tab Swap Hero";
        var rt = text.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
        rt.offsetMin = new Vector2(16, -44); rt.offsetMax = new Vector2(-16, -8);

        new GameObject("Rig2DAutoTest").AddComponent<Rig2DAutoTest>();
        EditorSceneManager.SaveScene(scene, "Assets/_Project/Scenes/Luo2_2D.unity");
        Debug.Log("[Rig2D] scene saved Assets/_Project/Scenes/Luo2_2D.unity");
    }

    // ---------- proof screenshot: idle / run / attack, limbs bent ----------
    static void Screenshot(GameObject luoPrefab, GameObject xiaPrefab, GameObject guardPrefab,
                           Dictionary<string,AnimationClip> clips)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bg = new GameObject("Background");
        var bgsr = bg.AddComponent<SpriteRenderer>();
        bgsr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/bg_city.png");
        bgsr.sortingOrder = -100;
        bg.transform.position = new Vector3(0f, 2.2f, 5f);
        bg.transform.localScale = Vector3.one * 2.2f;

        void Place(GameObject prefab, float x, AnimationClip clip, float t, bool flip)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = new Vector3(x, 0f, 0f);
            var rb = go.GetComponent<Rigidbody2D>(); if (rb) rb.simulated = false;
            if (flip) go.transform.Find("Visual").localScale = new Vector3(-1, 1, 1);
            clip.SampleAnimation(go, t);
        }
        Place(luoPrefab, -3.4f, clips["idle"], 0.4f, false);
        Place(luoPrefab, -1.7f, clips["run"], 0.14f, false);
        Place(luoPrefab, 0f, clips["attack"], 0.27f, false);
        Place(xiaPrefab, 1.7f, clips["attack"], 0.27f, false);
        Place(guardPrefab, 3.4f, clips["run"], 0.42f, true);

        var camGo = new GameObject("Cam");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 2.35f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.68f, 0.82f);
        camGo.transform.position = new Vector3(0f, 1.55f, -10f);
        foreach (var skin in UnityEngine.Object.FindObjectsByType<SpriteSkin>(FindObjectsSortMode.None))
            skin.OnPreviewUpdate();
        var rt = new RenderTexture(1920, 1080, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        tex.Apply();
        string outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                     "workspace/your_files/luoxiang2-unity3d/shots");
        Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "rig2d_lineup.png"), tex.EncodeToPNG());
        Debug.Log("[Rig2D] screenshot rig2d_lineup.png");
    }

    // ---------- playmode smoke test ----------
    static int playFrame;
    public static void PlayTest()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Luo2_2D.unity");
        playFrame = 0;
        EditorApplication.update += PlayTick;
        EditorApplication.EnterPlaymode();
    }
    static void PlayTick()
    {
        if (!EditorApplication.isPlaying) return;
        playFrame++;
        var hero = UnityEngine.Object.FindFirstObjectByType<Hero2DController>();
        if (hero == null) return;
        if (playFrame == 30) Debug.Log("[Rig2D] playtest hero at " + hero.transform.position);
        if (playFrame >= 30 && playFrame < 90)
        {
            var rb = hero.GetComponent<Rigidbody2D>();
            rb.linearVelocity = new Vector2(4f, rb.linearVelocity.y);
            hero.animator.SetBool("IsRunning", true);
        }
        if (playFrame == 90) hero.Attack();
        if (playFrame == 110)
        {
            bool unlocked = hero.weaponSocket.Unlock("pipe");
            Debug.Log($"[Rig2D] playtest unlock pipe={unlocked} current={hero.weaponSocket.Current.displayName}");
            hero.weaponSocket.SwapNext();
            Debug.Log($"[Rig2D] playtest swap -> {hero.weaponSocket.Current.displayName}");
            hero.Attack();
        }
        if (playFrame == 140)
        {
            var cam = Camera.main;
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            string outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                         "workspace/your_files/luoxiang2-unity3d/shots");
            File.WriteAllBytes(Path.Combine(outDir, "rig2d_play.png"), tex.EncodeToPNG());
            Debug.Log("[Rig2D] PLAYTEST DONE hero=" + hero.transform.position);
            EditorApplication.update -= PlayTick;
            EditorApplication.ExitPlaymode();
            EditorApplication.Exit(0);
        }
    }

    public static void BuildPlayerLinux()
    {
        var opts = new BuildPlayerOptions {
            scenes = new[]{ "Assets/_Project/Scenes/Luo2_2D.unity" },
            locationPathName = "/opt/luo2-2d-player/Luo2_2D",
            target = BuildTarget.StandaloneLinux64,
            options = BuildOptions.None };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[Rig2D] player build " + report.summary.result + " size=" + report.summary.totalSize);
    }
}
