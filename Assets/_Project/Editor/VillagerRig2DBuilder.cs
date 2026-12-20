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
using Luo2.Rig2D;

/// Controlled-villager enemy rigs (worker 2, art/bones only):
/// Dancer (fan), Delivery (phone), Cleaner (broom) join the existing
/// Guard. Same pipeline as Rig2DBuilder: layered art in Art2D/<Char>,
/// bones + SpriteSkin skinning, prop on the hand socket, shared
/// Idle/Run clips, per-villager Attack clip (bind poses differ),
/// shared Hurt/Down clips. Does not touch scenes or gameplay scripts.
/// Run VillagerRig2DBuilder.BuildAll from batchmode when the editor is free.
public static class VillagerRig2DBuilder
{
    const string Art = "Assets/_Project/Art2D";
    const string PrefabDir = "Assets/_Project/Prefabs/Rig2D";
    const string AnimDir = "Assets/_Project/Animations/Rig2D";
    const float PPU = 256f;

    static readonly string[] Chars = { "Dancer", "Delivery", "Cleaner" };
    static readonly string[] PartNames =
        { "legFarThigh","legFarShin","armFar","legNearThigh","legNearShin","torso","head","armNearUpper","armNearFore","weapon" };
    static readonly Dictionary<string,string> Parent = new Dictionary<string,string>
    {
        {"torso","hips"},{"head","hips"},{"armFar","hips"},{"armNearUpper","hips"},
        {"legNearThigh","hips"},{"legFarThigh","hips"},
        {"armNearFore","armNearUpper"},{"legNearShin","legNearThigh"},{"legFarShin","legFarThigh"},
    };
    // prop id, label, damage, range, hp, speed  (策划案: 职业即招式, 普通村民3-5下打醒)
    static readonly Dictionary<string,(string,string,float,float,float,float)> Stats =
        new Dictionary<string,(string,string,float,float,float,float)>
    {
        {"Dancer",   ("fan",   "Fan",   8f,  1.6f, 30f, 1.5f)},
        {"Delivery", ("phone", "Phone", 7f,  1.8f, 35f, 2.3f)},
        {"Cleaner",  ("broom", "Broom", 10f, 1.9f, 45f, 1.4f)},
        {"Guard",    ("baton", "Baton", 9f,  1.5f, 40f, 1.6f)},
    };

    struct Part { public string name; public Vector2 pivot; public int[] bbox; public int order; }

    public static void BuildAll()
    {
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(AnimDir);
        ImportTextures();
        WriteSkinningData();
        var clips = BuildClips();
        foreach (var c in Chars)
        {
            var ctrl = BuildController(c, clips);
            BuildCharacter(c, ctrl);
        }
        BuildController("Guard", clips); // controller asset only; Guard prefab untouched
        Screenshot(clips);
        AssetDatabase.SaveAssets();
        Debug.Log("[VillagerRig2D] BUILD ALL DONE");
    }

    static void ImportTextures()
    {
        foreach (var c in Chars)
        foreach (var path in Directory.GetFiles($"{Art}/{c}", "*.png"))
        {
            var imp = AssetImporter.GetAtPath(path.Replace('\\','/')) as TextureImporter;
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

    static Vector3 WorldOf(Transform bone, Transform visual)
    {
        Vector3 p = Vector3.zero;
        for (var t = bone; t != null && t != visual; t = t.parent) p += t.localPosition;
        return p;
    }

    static GameObject BuildCharacter(string character, AnimatorController controller)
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
            sgo.transform.SetParent(bone, false);
            var center = new Vector2((part.bbox[0] + part.bbox[2]) / 2f, (part.bbox[1] + part.bbox[3]) / 2f);
            sgo.transform.localPosition = new Vector3(
                (center.x - part.pivot.x) / PPU, -(center.y - part.pivot.y) / PPU, 0f);
            var sr = sgo.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = part.order;
            if (name.StartsWith("legFar") || name == "armFar")
                sr.color = new Color(0.82f, 0.85f, 0.92f);
        }

        // hand socket + prop (separate layer, grip pivot)
        var hand = new GameObject("handSocket");
        hand.transform.SetParent(bones["armNearFore"], false);
        hand.transform.localPosition = ImgToWorld(parts["weapon"].pivot) - WorldOf(bones["armNearFore"], visual.transform);
        var socket = hand.AddComponent<WeaponSocket2D>();
        var wpart = parts["weapon"];
        var wcenter = new Vector2((wpart.bbox[0] + wpart.bbox[2]) / 2f, (wpart.bbox[1] + wpart.bbox[3]) / 2f);
        var woffset = new Vector3((wcenter.x - wpart.pivot.x) / PPU, -(wcenter.y - wpart.pivot.y) / PPU, 0f);
        var st = Stats[character];
        socket.weapons.Add(new WeaponSocket2D.WeaponEntry {
            id = st.Item1, displayName = st.Item2,
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/{character}/weapon.png"),
            localOffset = woffset, damage = st.Item3, range = st.Item4, unlocked = true });
        socket.currentIndex = 0;
        var wsr = hand.AddComponent<SpriteRenderer>();
        wsr.sprite = socket.weapons[0].sprite;
        wsr.sortingOrder = 60;
        socket.gripLocalPosition = hand.transform.localPosition;
        hand.transform.localPosition += woffset;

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
        var npc = root.AddComponent<Npc2D>();
        npc.animator = animator; npc.visual = visual.transform;
        npc.hp = st.Item5; npc.speed = st.Item6;

        string path = $"{PrefabDir}/{character}2D.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log($"[VillagerRig2D] prefab {path}");
        return prefab;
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

    /// Same skinning write as Rig2DBuilder: grid mesh per part, vertices
    /// weighted between the part bone and its parent bone near the joint.
    static void WriteSkinningData()
    {
        foreach (var character in Chars)
        {
            var parts = ReadRig(character);
            foreach (var name in PartNames)
            {
                if (name == "weapon") continue;
                var part = parts[name];
                string path = $"{Art}/{character}/{name}.png";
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
                var guid = provider.GetSpriteRects()[0].spriteID;
                provider.GetDataProvider<ISpriteBoneDataProvider>().SetBones(guid,
                    new List<UnityEngine.U2D.SpriteBone> {
                        new UnityEngine.U2D.SpriteBone { name = name, guid = GUID.Generate().ToString(),
                            position = pivotLocal, rotation = Quaternion.identity, length = 0.3f * PPU, parentId = -1 },
                        new UnityEngine.U2D.SpriteBone { name = parentName, guid = GUID.Generate().ToString(),
                            position = parentLocal, rotation = Quaternion.identity, length = 0.3f * PPU, parentId = -1 } });
                var meshProvider = provider.GetDataProvider<ISpriteMeshDataProvider>();
                meshProvider.SetVertices(guid, verts);
                meshProvider.SetIndices(guid, indices.ToArray());
                var edges = new List<Vector2Int>();
                for (int x = 0; x < N; x++) { edges.Add(new Vector2Int(x, x + 1)); edges.Add(new Vector2Int(N * (N + 1) + x, N * (N + 1) + x + 1)); }
                for (int y = 0; y < N; y++) { edges.Add(new Vector2Int(y * (N + 1), (y + 1) * (N + 1))); edges.Add(new Vector2Int(y * (N + 1) + N, (y + 1) * (N + 1) + N)); }
                meshProvider.SetEdges(guid, edges.ToArray());
                provider.Apply();
                (AssetImporter.GetAtPath(path) as TextureImporter).SaveAndReimport();
            }
        }
        Debug.Log("[VillagerRig2D] skinning data written");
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
                    EditorCurveBinding.FloatCurve(p, typeof(Transform), "localPosition.y"), curve);
            }
            else
            {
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
        var clips = new Dictionary<string,AnimationClip>
        {
            {"idle", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Idle.anim")},
            {"run", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Run.anim")},
            {"attackGuard", AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimDir}/Rig2D_Attack.anim")},
        };
        clips["hurt"] = Clip("Rig2D_Hurt", 0.35f, false,
            (H, new[]{(0f,0f),(0.12f,16f),(0.35f,0f)}),
            ("Visual|y", new[]{(0f,0f),(0.12f,0.025f),(0.35f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.12f,22f),(0.35f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.12f,-46f),(0.35f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.12f,-34f),(0.35f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.12f,38f),(0.35f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.12f,-14f),(0.35f,0f)}),
            (H+"/legNearThigh/legNearShin", new[]{(0f,0f),(0.12f,-20f),(0.35f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.12f,12f),(0.35f,0f)}),
            (H+"/legFarThigh/legFarShin", new[]{(0f,0f),(0.12f,-8f),(0.35f,0f)}));
        // bell breaks: fall back and stay down (wake-up pose)
        clips["down"] = Clip("Rig2D_Down", 0.7f, false,
            (H, new[]{(0f,0f),(0.45f,-80f),(0.7f,-78f)}),
            (H+"/head", new[]{(0f,0f),(0.45f,-12f),(0.7f,-10f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.45f,-55f),(0.7f,-50f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.45f,-25f),(0.7f,-22f)}),
            (H+"/armFar", new[]{(0f,0f),(0.45f,45f),(0.7f,42f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.45f,14f),(0.7f,12f)}),
            (H+"/legNearThigh/legNearShin", new[]{(0f,0f),(0.45f,-18f),(0.7f,-16f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.45f,-10f),(0.7f,-9f)}));
        // Dancer bind pose holds the fan raised behind: wind up, sweep across
        clips["attackDancer"] = Clip("Rig2D_AttackDancer", 0.55f, false,
            (H, new[]{(0f,0f),(0.18f,8f),(0.32f,-18f),(0.55f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.18f,-6f),(0.32f,10f),(0.55f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.18f,32f),(0.32f,-76f),(0.55f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.18f,20f),(0.32f,-8f),(0.55f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.18f,-20f),(0.32f,24f),(0.55f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.18f,-12f),(0.32f,20f),(0.55f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.18f,14f),(0.32f,-16f),(0.55f,0f)}));
        // Delivery bind pose already reaches forward: raise, throw the phone
        clips["attackDelivery"] = Clip("Rig2D_AttackDelivery", 0.5f, false,
            (H, new[]{(0f,0f),(0.16f,10f),(0.28f,-16f),(0.5f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.16f,-6f),(0.28f,10f),(0.5f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.16f,-55f),(0.28f,38f),(0.5f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.16f,-30f),(0.28f,30f),(0.5f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.16f,24f),(0.28f,-20f),(0.5f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.16f,-12f),(0.28f,18f),(0.5f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.16f,14f),(0.28f,-16f),(0.5f,0f)}));
        // Cleaner sweeps the broom in a wide arc
        clips["attackCleaner"] = Clip("Rig2D_AttackCleaner", 0.55f, false,
            (H, new[]{(0f,0f),(0.18f,10f),(0.34f,-18f),(0.55f,0f)}),
            (H+"/head", new[]{(0f,0f),(0.18f,-6f),(0.34f,10f),(0.55f,0f)}),
            (H+"/armNearUpper", new[]{(0f,0f),(0.18f,-28f),(0.34f,42f),(0.55f,0f)}),
            (H+"/armNearUpper/armNearFore", new[]{(0f,0f),(0.18f,-18f),(0.34f,14f),(0.55f,0f)}),
            (H+"/armFar", new[]{(0f,0f),(0.18f,26f),(0.34f,-22f),(0.55f,0f)}),
            (H+"/legNearThigh", new[]{(0f,0f),(0.18f,-14f),(0.34f,20f),(0.55f,0f)}),
            (H+"/legFarThigh", new[]{(0f,0f),(0.18f,16f),(0.34f,-18f),(0.55f,0f)}));
        return clips;
    }

    static AnimatorController BuildController(string character, Dictionary<string,AnimationClip> clips)
    {
        string path = $"{AnimDir}/Villager_{character}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Down", AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle"); idle.motion = clips["idle"];
        var run = sm.AddState("Run"); run.motion = clips["run"];
        var attack = sm.AddState("Attack");
        attack.motion = clips["attack" + character];
        var hurt = sm.AddState("Hurt"); hurt.motion = clips["hurt"];
        var down = sm.AddState("Down"); down.motion = clips["down"];
        sm.defaultState = idle;
        var t1 = idle.AddTransition(run); t1.AddCondition(AnimatorConditionMode.If, 0, "IsRunning"); t1.duration = 0.08f;
        var t2 = run.AddTransition(idle); t2.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning"); t2.duration = 0.08f;
        var t3 = sm.AddAnyStateTransition(attack); t3.AddCondition(AnimatorConditionMode.If, 0, "Attack"); t3.duration = 0.03f;
        var t4 = attack.AddTransition(idle); t4.hasExitTime = true; t4.exitTime = 0.92f; t4.duration = 0.08f;
        var t5 = sm.AddAnyStateTransition(hurt); t5.AddCondition(AnimatorConditionMode.If, 0, "Hurt"); t5.duration = 0.02f;
        var t6 = hurt.AddTransition(idle); t6.hasExitTime = true; t6.exitTime = 0.92f; t6.duration = 0.06f;
        var t7 = sm.AddAnyStateTransition(down); t7.AddCondition(AnimatorConditionMode.If, 0, "Down"); t7.duration = 0.05f; t7.canTransitionToSelf = false; // else Down clip restarts forever, body stands back up
        return ctrl;
    }

    static void Screenshot(Dictionary<string,AnimationClip> clips)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bg = new GameObject("Background");
        var bgsr = bg.AddComponent<SpriteRenderer>();
        bgsr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/bg_city.png");
        bgsr.sortingOrder = -100;
        bg.transform.position = new Vector3(0f, 2.2f, 5f);
        bg.transform.localScale = Vector3.one * 2.2f;

        void Place(string character, float x, AnimationClip clip, float t)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{character}2D.prefab");
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = new Vector3(x, 0f, 0f);
            var rb = go.GetComponent<Rigidbody2D>(); if (rb) rb.simulated = false;
            clip.SampleAnimation(go, t);
        }
        Place("Guard", -4.2f, clips["attackGuard"], 0.27f);
        Place("Dancer", -2.1f, clips["attackDancer"], 0.32f);
        Place("Delivery", 0f, clips["run"], 0.14f);
        Place("Cleaner", 2.1f, clips["attackCleaner"], 0.34f);
        Place("Dancer", 4.2f, clips["hurt"], 0.12f);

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
        File.WriteAllBytes(Path.Combine(outDir, "villagers_rig2d_editor.png"), tex.EncodeToPNG());
        Debug.Log("[VillagerRig2D] screenshot villagers_rig2d_editor.png");
    }
}
