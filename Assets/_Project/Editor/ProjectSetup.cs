using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Luo2.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Generates the conventional project assets under Assets/_Project:
///   Animations/HeroAnimator.controller (+ placeholder Hurt/Dead clips)
///   Prefabs/Player_Luo, Player_Xia, Villager, Pickup_Weapon, Pickup_Wrench,
///           CityBlock, StreetProps
///   Data/Weapons/*.asset, Data/Enemies/*.asset (ScriptableObjects)
///   Input/PlayerInput.inputactions
///   Materials/*.mat (toon materials for props / tinted villager)
/// and configures the hero FBX imports as Humanoid (avatar from model).
///
/// Run from the menu (Luo2 &gt; Project Setup &gt; Generate All Assets) or headless:
///   Unity -batchmode -quit -projectPath &lt;proj&gt; -executeMethod ProjectSetup.RunAll
/// Re-running regenerates prefabs/controller in place; ScriptableObject and
/// material assets are updated in place so their GUIDs stay stable.
/// </summary>
public static class ProjectSetup
{
    const string Root = "Assets/_Project";
    const string PrefabDir = Root + "/Prefabs";
    const string AnimDir = Root + "/Animations";
    const string MaterialDir = Root + "/Materials";
    const string WeaponDataDir = Root + "/Data/Weapons";
    const string EnemyDataDir = Root + "/Data/Enemies";
    const string InputDir = Root + "/Input";

    const string LuoFbx = "Assets/Models3D/FBX/LuoXiang.fbx";
    const string XiaFbx = "Assets/Models3D/FBX/XiaWeisong.fbx";
    const string HammerFbx = "Assets/Models3D/FBX/Hammer.fbx";
    const string WrenchFbx = "Assets/Models3D/FBX/Wrench.fbx";
    const string MeshDir = "Assets/Models3D/Meshes";

    const string ControllerPath = AnimDir + "/HeroAnimator.controller";

    static readonly List<string> Log = new List<string>();
    static void Say(string msg) { Log.Add(msg); Debug.Log("[ProjectSetup] " + msg); }

    [MenuItem("Luo2/Project Setup/Generate All Assets")]
    public static void RunAll()
    {
        Log.Clear();
        EnsureFolders();
        ConfigureFbxImports();
        AssetDatabase.Refresh();

        Dictionary<string, AnimationClip> clips = CollectClips();
        AnimatorController controller = BuildAnimatorController(clips);

        // Data first (prefabs reference it), prefabs next, then back-fill
        // prefab references into the data assets.
        var weapons = BuildWeaponData();
        var enemies = BuildEnemyData(weapons);

        GameObject playerLuo = BuildCharacterPrefab("Player_Luo", LuoFbx, controller, isPlayer: true, tint: null, enemy: null);
        GameObject playerXia = BuildCharacterPrefab("Player_Xia", XiaFbx, controller, isPlayer: true, tint: null, enemy: null);
        // Villager reuses the Xia humanoid rig so it can play the same
        // controller; materials are tinted copies. Swap the Model child for a
        // dedicated villager FBX when one exists.
        GameObject villager = BuildCharacterPrefab("Villager", XiaFbx, controller, isPlayer: false,
            tint: new Color(0.72f, 0.78f, 0.88f), enemy: enemies["villager"]);

        GameObject pickupHammer = BuildPickupPrefab("Pickup_Weapon", HammerFbx, weapons["hammer"]);
        GameObject pickupWrench = BuildPickupPrefab("Pickup_Wrench", WrenchFbx, weapons["wrench"]);

        GameObject cityBlock = BuildCityBlockPrefab();
        GameObject streetProps = BuildStreetPropsPrefab();

        // Back-fill prefab references only on our fallback data types; the
        // refactor's Luo2.Data assets have no prefab fields.
        if (weapons.TryGetValue("hammer", out var hw) && hw is WeaponData hwd)
        { hwd.pickupPrefab = pickupHammer; hwd.equipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HammerFbx); }
        if (weapons.TryGetValue("wrench", out var ww) && ww is WeaponData wwd)
        { wwd.pickupPrefab = pickupWrench; wwd.equipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WrenchFbx); }
        foreach (var e in enemies.Values) if (e is EnemyData ed) ed.prefab = villager;
        foreach (var w in weapons.Values) EditorUtility.SetDirty(w);
        foreach (var e in enemies.Values) EditorUtility.SetDirty(e);

        WriteInputActionsIfMissing();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Say($"prefabs: {playerLuo.name}, {playerXia.name}, {villager.name}, {pickupHammer.name}, " +
            $"{pickupWrench.name}, {cityBlock.name}, {streetProps.name}");
        Verify();
        Say("OK - all conventional assets generated under " + Root);
    }

    // ---------------------------------------------------------------- folders
    static void EnsureFolders()
    {
        foreach (string dir in new[]
        {
            Root, Root + "/Editor", Root + "/Scripts", Root + "/Scripts/Animation",
            PrefabDir, AnimDir, MaterialDir, Root + "/Data", WeaponDataDir, EnemyDataDir, InputDir,
        })
        {
            if (AssetDatabase.IsValidFolder(dir)) continue;
            string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(dir));
        }
    }

    // ------------------------------------------------------------- FBX import
    static void ConfigureFbxImports()
    {
        foreach (string path in new[] { LuoFbx, XiaFbx })
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) { Say("WARNING missing FBX: " + path); continue; }
            bool changed =
                importer.animationType != ModelImporterAnimationType.Human ||
                importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
                !importer.importAnimation || importer.optimizeGameObjects;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false; // keep bones (WeaponSocket on RightHand)
            importer.globalScale = 1f;
            if (changed) { importer.SaveAndReimport(); Say("Humanoid import configured: " + path); }
            else Say("Humanoid import already configured: " + path);
        }
        foreach (string path in new[] { HammerFbx, WrenchFbx })
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) { Say("WARNING missing FBX: " + path); continue; }
            bool changed = importer.animationType != ModelImporterAnimationType.None || importer.importAnimation;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.globalScale = 1f;
            if (changed) { importer.SaveAndReimport(); Say("Weapon import configured: " + path); }
        }
    }

    static Avatar LoadAvatar(string fbxPath)
    {
        return AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
    }

    // ------------------------------------------------------------------ clips
    static Dictionary<string, AnimationClip> CollectClips()
    {
        var found = new Dictionary<string, AnimationClip>();
        foreach (string fbx in new[] { LuoFbx, XiaFbx })
        {
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>())
            {
                if (clip.name.StartsWith("__preview__")) continue;
                Say($"FBX clip: {fbx} :: {clip.name} ({clip.length:0.00}s)");
                foreach (string key in new[] { "Idle", "Run", "Attack", "Hurt", "Dead" })
                    if (!found.ContainsKey(key) &&
                        clip.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                        found[key] = clip;
            }
        }
        foreach (string key in new[] { "Idle", "Run", "Attack", "Hurt", "Dead" })
        {
            if (found.ContainsKey(key)) continue;
            found[key] = MakePlaceholderClip(key);
            Say("placeholder clip generated for missing state: " + key);
        }
        return found;
    }

    /// <summary>Root-transform placeholder so every state has motion until a real take exists.</summary>
    static AnimationClip MakePlaceholderClip(string state)
    {
        string path = AnimDir + "/" + state + "_Placeholder.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = state + "_Placeholder", frameRate = 30f };
            AssetDatabase.CreateAsset(clip, path);
        }
        // Clear old curves by rebuilding bindings we own.
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            AnimationUtility.SetEditorCurve(clip, binding, null);

        bool loop = state == "Idle" || state == "Run";
        float length = state == "Dead" ? 0.9f : state == "Hurt" ? 0.35f : state == "Attack" ? 0.45f : 1f;

        AnimationCurve posY, rotX, rotZ;
        switch (state)
        {
            case "Idle":
                posY = Curve(length, 0f, 0.02f, 0f); rotX = Curve(length, 0f, 1.5f, 0f); rotZ = Curve(length, 0f, 0f, 0f); break;
            case "Run":
                posY = Curve(length, 0f, 0.07f, 0f, 0.07f, 0f); rotX = Curve(length, 8f, 10f, 8f); rotZ = Curve(length, -3f, 3f, -3f); break;
            case "Attack":
                posY = Curve(length, 0f, -0.05f, 0.03f, 0f); rotX = Curve(length, -6f, 22f, 4f, 0f); rotZ = Curve(length, 0f, -14f, 6f, 0f); break;
            case "Hurt":
                posY = Curve(length, 0f, 0.04f, 0f); rotX = Curve(length, 0f, -16f, 0f); rotZ = Curve(length, 0f, 6f, 0f); break;
            default: // Dead: fall backwards and stay down
                posY = Curve(length, 0f, 0f, -0.75f); rotX = Curve(length, 0f, -35f, -88f); rotZ = Curve(length, 0f, 0f, 0f); break;
        }
        AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalPosition.y"), posY);
        AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalEulerAnglesRaw.x"), rotX);
        AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalEulerAnglesRaw.z"), rotZ);

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    static AnimationCurve Curve(float length, params float[] values)
    {
        var keys = new Keyframe[values.Length];
        for (int i = 0; i < values.Length; i++)
            keys[i] = new Keyframe(length * i / (values.Length - 1), values[i]);
        var curve = new AnimationCurve(keys);
        for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }

    // ------------------------------------------------------------- controller
    static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idle = AddState(sm, "Idle", clips["Idle"], new Vector3(300, 0));
        AnimatorState run = AddState(sm, "Run", clips["Run"], new Vector3(300, 110));
        AnimatorState attack = AddState(sm, "Attack", clips["Attack"], new Vector3(560, 0));
        AnimatorState hurt = AddState(sm, "Hurt", clips["Hurt"], new Vector3(560, 110));
        AnimatorState dead = AddState(sm, "Dead", clips["Dead"], new Vector3(560, 220));
        sm.defaultState = idle;

        AddConditionTransition(idle, run, AnimatorConditionMode.Greater, 0.1f, "Speed");
        AddConditionTransition(run, idle, AnimatorConditionMode.Less, 0.1f, "Speed");

        AddAnyStateTrigger(sm, attack, "Attack");
        AddExitTransition(attack, idle);
        AddAnyStateTrigger(sm, hurt, "Hurt");
        AddExitTransition(hurt, idle);

        AnimatorStateTransition toDead = sm.AddAnyStateTransition(dead);
        toDead.canTransitionToSelf = false;
        toDead.hasExitTime = false;
        toDead.duration = 0.15f;
        toDead.AddCondition(AnimatorConditionMode.If, 0f, "Dead");

        EditorUtility.SetDirty(controller);
        Say("AnimatorController: " + ControllerPath +
            " states=Idle/Run/Attack/Hurt/Dead params=Speed(float)/Attack(trigger)/Hurt(trigger)/Dead(bool)");
        return controller;
    }

    static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
    {
        AnimatorState state = sm.AddState(name, pos);
        state.motion = clip;
        return state;
    }

    static void AddConditionTransition(AnimatorState from, AnimatorState to,
        AnimatorConditionMode mode, float threshold, string param)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.15f;
        t.AddCondition(mode, threshold, param);
    }

    static void AddAnyStateTrigger(AnimatorStateMachine sm, AnimatorState to, string trigger)
    {
        AnimatorStateTransition t = sm.AddAnyStateTransition(to);
        t.canTransitionToSelf = false;
        t.hasExitTime = false;
        t.duration = 0.08f;
        t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
    }

    static void AddExitTransition(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = 0.9f;
        t.duration = 0.15f;
    }

    // ------------------------------------------------------------------- data
    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    static ScriptableObject LoadDataAsset(string path) =>
        AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

    static Dictionary<string, ScriptableObject> BuildWeaponData()
    {
        // Prefer the refactor's existing data assets when present.
        var existingHammer = LoadDataAsset(Root + "/ScriptableObjects/Weapons/Weapon_Hammer.asset");
        var existingWrench = LoadDataAsset(Root + "/ScriptableObjects/Weapons/Weapon_Wrench.asset");
        if (existingHammer != null && existingWrench != null)
        {
            Say("reusing existing WeaponData assets in " + Root + "/ScriptableObjects/Weapons");
            return new Dictionary<string, ScriptableObject>
                { { "hammer", existingHammer }, { "wrench", existingWrench } };
        }
        var fist = LoadOrCreate<WeaponData>(WeaponDataDir + "/Weapon_Fist.asset");
        fist.weaponId = "fist"; fist.displayName = "拳头"; fist.displayNameEn = "Fist";
        fist.damage = 8f; fist.range = 1.4f; fist.attackCooldown = 0.45f; fist.knockback = 2f;

        var hammer = LoadOrCreate<WeaponData>(WeaponDataDir + "/Weapon_Hammer.asset");
        hammer.weaponId = "hammer"; hammer.displayName = "铁锤"; hammer.displayNameEn = "Hammer";
        hammer.damage = 22f; hammer.range = 1.7f; hammer.attackCooldown = 0.8f; hammer.knockback = 7f;

        var wrench = LoadOrCreate<WeaponData>(WeaponDataDir + "/Weapon_Wrench.asset");
        wrench.weaponId = "wrench"; wrench.displayName = "扳手"; wrench.displayNameEn = "Wrench";
        wrench.damage = 15f; wrench.range = 1.55f; wrench.attackCooldown = 0.55f; wrench.knockback = 4f;

        Say("WeaponData assets: Fist/Hammer/Wrench in " + WeaponDataDir);
        return new Dictionary<string, ScriptableObject>
            { { "fist", fist }, { "hammer", hammer }, { "wrench", wrench } };
    }

    static Dictionary<string, ScriptableObject> BuildEnemyData(Dictionary<string, ScriptableObject> weapons)
    {
        var existingVillager = LoadDataAsset(Root + "/ScriptableObjects/Enemies/Enemy_Villager.asset");
        if (existingVillager != null)
        {
            Say("reusing existing EnemyData asset in " + Root + "/ScriptableObjects/Enemies");
            return new Dictionary<string, ScriptableObject> { { "villager", existingVillager } };
        }
        var villager = LoadOrCreate<EnemyData>(EnemyDataDir + "/Enemy_Villager.asset");
        villager.enemyId = "villager"; villager.displayName = "村民"; villager.displayNameEn = "Villager";
        villager.maxHealth = 60f; villager.moveSpeed = 2.2f; villager.attackDamage = 6f;
        villager.attackRange = 1.5f; villager.attackCooldown = 1.1f; villager.aggroRange = 9f;
        villager.weapon = weapons["fist"] as WeaponData;

        var security = LoadOrCreate<EnemyData>(EnemyDataDir + "/Enemy_Security.asset");
        security.enemyId = "security"; security.displayName = "保安"; security.displayNameEn = "Security Guard";
        security.maxHealth = 110f; security.moveSpeed = 2.8f; security.attackDamage = 12f;
        security.attackRange = 1.7f; security.attackCooldown = 0.95f; security.aggroRange = 12f;
        security.weapon = weapons["wrench"] as WeaponData;

        var boss = LoadOrCreate<EnemyData>(EnemyDataDir + "/Enemy_BossCaptain.asset");
        boss.enemyId = "boss_captain"; boss.displayName = "队长"; boss.displayNameEn = "Captain";
        boss.maxHealth = 320f; boss.moveSpeed = 3.1f; boss.attackDamage = 24f;
        boss.attackRange = 1.9f; boss.attackCooldown = 1.2f; boss.aggroRange = 16f;
        boss.weapon = weapons["hammer"] as WeaponData;

        Say("EnemyData assets: Villager/Security/BossCaptain in " + EnemyDataDir);
        return new Dictionary<string, ScriptableObject>
            { { "villager", villager }, { "security", security }, { "boss_captain", boss } };
    }

    // -------------------------------------------------------------- materials
    static Material ToonMaterial(string name, Color color, string texturePath = null)
    {
        string path = MaterialDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Luo/Toon") ?? Shader.Find("Standard");
        if (mat == null)
        {
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader) mat.shader = shader;
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (texturePath != null && mat.HasProperty("_MainTex"))
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (tex != null) mat.SetTexture("_MainTex", tex);
            else Say("WARNING texture not found: " + texturePath);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------------------------------------------------------------- prefabs
    static GameObject SavePrefab(GameObject go, string name)
    {
        string path = PrefabDir + "/" + name + ".prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        UnityEngine.Object.DestroyImmediate(go);
        Say("prefab: " + path);
        return prefab;
    }

    static GameObject InstantiateModel(string assetPath, Transform parent, string childName)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (asset == null) { Say("WARNING model not found: " + assetPath); return null; }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        instance.name = childName;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = Vector3.one;
        return instance;
    }

    static GameObject BuildCharacterPrefab(string name, string fbxPath, AnimatorController controller,
        bool isPlayer, Color? tint, ScriptableObject enemy)
    {
        var root = new GameObject(name);
        if (isPlayer) root.tag = "Player";

        var cc = root.AddComponent<CharacterController>();
        cc.height = 1.7f; cc.radius = 0.35f; cc.center = new Vector3(0f, 0.85f, 0f);
        cc.stepOffset = 0.3f; cc.slopeLimit = 50f; cc.skinWidth = 0.03f;

        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        Avatar avatar = LoadAvatar(fbxPath);
        animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        Say($"{name}: avatar={(avatar != null ? avatar.name : "NULL")} " +
            $"isHuman={(avatar != null && avatar.isHuman)} isValid={(avatar != null && avatar.isValid)}");

        var driver = root.AddComponent<HeroAnimatorDriver>();
        driver.motor = cc;

        if (isPlayer) root.AddComponent<PlayerMotor>();
        else
        {
            var behaviour = root.AddComponent<VillagerBehaviour>();
            behaviour.data = enemy;
        }

        GameObject model = InstantiateModel(fbxPath, root.transform, "Model");
        if (model != null)
        {
            if (tint.HasValue) ApplyTint(model, name, tint.Value);
            Transform hand = FindDeep(model.transform, "RightHand");
            if (hand != null)
            {
                var socket = new GameObject("WeaponSocket");
                socket.transform.SetParent(hand, false);
                Say(name + ": WeaponSocket added under RightHand");
            }
            else Say("WARNING " + name + ": RightHand bone not found, no WeaponSocket");
        }
        return SavePrefab(root, name);
    }

    static void ApplyTint(GameObject model, string ownerName, Color tint)
    {
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string matName = ownerName + "_" + Sanitize(mats[i].name);
                string path = MaterialDir + "/" + matName + ".mat";
                var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (copy == null)
                {
                    copy = new Material(mats[i]) { name = matName };
                    AssetDatabase.CreateAsset(copy, path);
                }
                else copy.CopyPropertiesFromMaterial(mats[i]);
                if (copy.HasProperty("_Color"))
                {
                    Color c = mats[i].HasProperty("_Color") ? mats[i].GetColor("_Color") : Color.white;
                    copy.SetColor("_Color", c * tint);
                }
                EditorUtility.SetDirty(copy);
                mats[i] = copy;
            }
            renderer.sharedMaterials = mats;
        }
    }

    static string Sanitize(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace(' ', '_').Replace("(", "").Replace(")", "");
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    static GameObject BuildPickupPrefab(string name, string fbxPath, ScriptableObject weapon)
    {
        var root = new GameObject(name);
        var col = root.AddComponent<SphereCollider>();
        col.isTrigger = true; col.radius = 0.7f; col.center = new Vector3(0f, 0.8f, 0f);

        var pickup = root.AddComponent<WeaponPickup>();
        pickup.weapon = weapon;
        pickup.weaponId = name.Contains("Wrench") ? "wrench" : "hammer";

        var holder = new GameObject("Model");
        holder.transform.SetParent(root.transform, false);
        holder.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        holder.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
        InstantiateModel(fbxPath, holder.transform, "Weapon");

        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.8f, 0.45f);
        light.intensity = 0.6f;
        light.range = 2.5f;

        return SavePrefab(root, name);
    }

    static GameObject AddProp(GameObject parent, string objName, string childName,
        Vector3 position, Material material, bool addCollider = true)
    {
        string path = MeshDir + "/" + objName + ".obj";
        GameObject instance = InstantiateModel(path, parent.transform, childName);
        if (instance == null) return null;
        instance.transform.localPosition = position;
        if (material != null)
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                renderer.sharedMaterials = mats;
            }
        if (addCollider)
        {
            Bounds bounds = ComputeBounds(instance);
            var box = instance.AddComponent<BoxCollider>();
            // Bounds are in world space; instance sits at `position` under an
            // unrotated, unscaled parent, so convert by subtracting position.
            box.center = bounds.center - position;
            box.size = bounds.size;
            Say($"{childName}: bounds size={bounds.size} center={bounds.center}");
        }
        return instance;
    }

    static Bounds ComputeBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    static GameObject BuildCityBlockPrefab()
    {
        var root = new GameObject("CityBlock");
        Material facade = ToonMaterial("City_Facade", Color.white, "Assets/Resources/Textures/facade.png");
        Material brick = ToonMaterial("City_Brick", Color.white, "Assets/Resources/Textures/brick.png");
        Material store = ToonMaterial("City_Store", Color.white, "Assets/Resources/Textures/sign_store.png");

        float x = 0f;
        foreach (var (obj, child, mat) in new[]
        {
            ("city_building_a", "BuildingA", facade),
            ("city_convenience_store", "ConvenienceStore", store),
            ("city_building_b", "BuildingB", brick),
        })
        {
            GameObject prop = AddProp(root, obj, child, new Vector3(x, 0f, 0f), mat);
            if (prop != null)
            {
                Bounds b = ComputeBounds(prop);
                x += b.size.x + 1.5f;
                // Centre the row roughly on the origin afterwards via child offsets.
            }
        }
        float shift = -x / 2f;
        foreach (Transform child in root.transform)
            child.localPosition += new Vector3(shift, 0f, 0f);
        return SavePrefab(root, "CityBlock");
    }

    static GameObject BuildStreetPropsPrefab()
    {
        var root = new GameObject("StreetProps");
        Material props = ToonMaterial("Street_Props", new Color(0.85f, 0.88f, 0.92f),
            "Assets/Resources/Textures/sidewalk.png");
        AddProp(root, "city_street_props", "Props", Vector3.zero, props);

        // Two lamp posts flanking the props so the prefab reads as a street set
        // even before the OBJ props are art-directed.
        Material pole = ToonMaterial("Street_LampPole", new Color(0.25f, 0.27f, 0.32f));
        Material lampHead = ToonMaterial("Street_LampHead", new Color(1f, 0.9f, 0.6f));
        foreach (float x in new[] { -4f, 4f })
        {
            var lamp = new GameObject(x < 0 ? "LampPost_L" : "LampPost_R");
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(x, 0f, 1.5f);

            var poleGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            poleGo.name = "Pole";
            poleGo.transform.SetParent(lamp.transform, false);
            poleGo.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            poleGo.transform.localScale = new Vector3(0.12f, 1.8f, 0.12f);
            poleGo.GetComponent<Renderer>().sharedMaterial = pole;

            var headGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            headGo.name = "Head";
            headGo.transform.SetParent(lamp.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 3.7f, 0f);
            headGo.transform.localScale = Vector3.one * 0.35f;
            headGo.GetComponent<Renderer>().sharedMaterial = lampHead;
            UnityEngine.Object.DestroyImmediate(headGo.GetComponent<Collider>());

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(lamp.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 3.6f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.85f, 0.6f);
            light.intensity = 0.8f;
            light.range = 7f;
        }
        return SavePrefab(root, "StreetProps");
    }

    // ------------------------------------------------------------ input asset
    static void WriteInputActionsIfMissing()
    {
        string path = InputDir + "/PlayerInput.inputactions";
        string[] existing = Directory.Exists(InputDir)
            ? Directory.GetFiles(InputDir, "*.inputactions") : new string[0];
        if (existing.Length > 0)
        { Say("Input Actions asset already exists, keeping: " + string.Join(", ", existing)); return; }
        File.WriteAllText(path, InputActionsJson);
        AssetDatabase.ImportAsset(path);
        Say("Input Actions asset written: " + path +
            " (imports as InputActionAsset once com.unity.inputsystem is installed)");
    }

    const string InputActionsJson = @"{
    ""name"": ""PlayerInput"",
    ""maps"": [
        {
            ""name"": ""Player"",
            ""id"": ""a1b2c3d4-0001-4000-8000-000000000001"",
            ""actions"": [
                { ""name"": ""Move"", ""type"": ""Value"", ""id"": ""a1b2c3d4-0002-4000-8000-000000000002"", ""expectedControlType"": ""Vector2"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": true },
                { ""name"": ""Attack"", ""type"": ""Button"", ""id"": ""a1b2c3d4-0003-4000-8000-000000000003"", ""expectedControlType"": ""Button"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": false },
                { ""name"": ""Jump"", ""type"": ""Button"", ""id"": ""a1b2c3d4-0004-4000-8000-000000000004"", ""expectedControlType"": ""Button"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": false },
                { ""name"": ""Interact"", ""type"": ""Button"", ""id"": ""a1b2c3d4-0005-4000-8000-000000000005"", ""expectedControlType"": ""Button"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": false },
                { ""name"": ""SwitchWeapon"", ""type"": ""Button"", ""id"": ""a1b2c3d4-0006-4000-8000-000000000006"", ""expectedControlType"": ""Button"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": false },
                { ""name"": ""Pause"", ""type"": ""Button"", ""id"": ""a1b2c3d4-0007-4000-8000-000000000007"", ""expectedControlType"": ""Button"", ""processors"": """", ""interactions"": """", ""initialStateCheck"": false }
            ],
            ""bindings"": [
                { ""name"": ""WASD"", ""id"": ""a1b2c3d4-0010-4000-8000-000000000010"", ""path"": ""2DVector"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": true, ""isPartOfComposite"": false },
                { ""name"": ""up"", ""id"": ""a1b2c3d4-0011-4000-8000-000000000011"", ""path"": ""<Keyboard>/w"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""down"", ""id"": ""a1b2c3d4-0012-4000-8000-000000000012"", ""path"": ""<Keyboard>/s"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""left"", ""id"": ""a1b2c3d4-0013-4000-8000-000000000013"", ""path"": ""<Keyboard>/a"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""right"", ""id"": ""a1b2c3d4-0014-4000-8000-000000000014"", ""path"": ""<Keyboard>/d"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""Arrows"", ""id"": ""a1b2c3d4-0015-4000-8000-000000000015"", ""path"": ""2DVector"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": true, ""isPartOfComposite"": false },
                { ""name"": ""up"", ""id"": ""a1b2c3d4-0016-4000-8000-000000000016"", ""path"": ""<Keyboard>/upArrow"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""down"", ""id"": ""a1b2c3d4-0017-4000-8000-000000000017"", ""path"": ""<Keyboard>/downArrow"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""left"", ""id"": ""a1b2c3d4-0018-4000-8000-000000000018"", ""path"": ""<Keyboard>/leftArrow"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": ""right"", ""id"": ""a1b2c3d4-0019-4000-8000-000000000019"", ""path"": ""<Keyboard>/rightArrow"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": true },
                { ""name"": """", ""id"": ""a1b2c3d4-0020-4000-8000-000000000020"", ""path"": ""<Gamepad>/leftStick"", ""interactions"": """", ""processors"": ""StickDeadzone"", ""groups"": ""Gamepad"", ""action"": ""Move"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0021-4000-8000-000000000021"", ""path"": ""<Mouse>/leftButton"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Attack"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0022-4000-8000-000000000022"", ""path"": ""<Keyboard>/j"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Attack"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0023-4000-8000-000000000023"", ""path"": ""<Gamepad>/buttonWest"", ""interactions"": """", ""processors"": """", ""groups"": ""Gamepad"", ""action"": ""Attack"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0024-4000-8000-000000000024"", ""path"": ""<Keyboard>/space"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Jump"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0025-4000-8000-000000000025"", ""path"": ""<Gamepad>/buttonSouth"", ""interactions"": """", ""processors"": """", ""groups"": ""Gamepad"", ""action"": ""Jump"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0026-4000-8000-000000000026"", ""path"": ""<Keyboard>/e"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Interact"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0027-4000-8000-000000000027"", ""path"": ""<Gamepad>/buttonNorth"", ""interactions"": """", ""processors"": """", ""groups"": ""Gamepad"", ""action"": ""Interact"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0028-4000-8000-000000000028"", ""path"": ""<Keyboard>/q"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""SwitchWeapon"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0029-4000-8000-000000000029"", ""path"": ""<Gamepad>/rightShoulder"", ""interactions"": """", ""processors"": """", ""groups"": ""Gamepad"", ""action"": ""SwitchWeapon"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0030-4000-8000-000000000030"", ""path"": ""<Keyboard>/escape"", ""interactions"": """", ""processors"": """", ""groups"": ""KeyboardMouse"", ""action"": ""Pause"", ""isComposite"": false, ""isPartOfComposite"": false },
                { ""name"": """", ""id"": ""a1b2c3d4-0031-4000-8000-000000000031"", ""path"": ""<Gamepad>/start"", ""interactions"": """", ""processors"": """", ""groups"": ""Gamepad"", ""action"": ""Pause"", ""isComposite"": false, ""isPartOfComposite"": false }
            ]
        }
    ],
    ""controlSchemes"": [
        { ""name"": ""KeyboardMouse"", ""bindingGroup"": ""KeyboardMouse"", ""devices"": [ { ""devicePath"": ""<Keyboard>"", ""isOptional"": false, ""isOR"": false }, { ""devicePath"": ""<Mouse>"", ""isOptional"": false, ""isOR"": false } ] },
        { ""name"": ""Gamepad"", ""bindingGroup"": ""Gamepad"", ""devices"": [ { ""devicePath"": ""<Gamepad>"", ""isOptional"": false, ""isOR"": false } ] }
    ]
}
";

    // --------------------------------------------------------------- verify
    [MenuItem("Luo2/Project Setup/Verify Assets")]
    public static void Verify()
    {
        var problems = new List<string>();

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) problems.Add("missing " + ControllerPath);
        else
        {
            string[] states = controller.layers[0].stateMachine.states
                .Select(s => s.state.name).OrderBy(n => n).ToArray();
            Say("verify controller states: " + string.Join(",", states));
            foreach (string s in new[] { "Idle", "Run", "Attack", "Hurt", "Dead" })
                if (!states.Contains(s)) problems.Add("controller missing state " + s);
            foreach (var state in controller.layers[0].stateMachine.states)
                if (state.state.motion == null) problems.Add("state without motion: " + state.state.name);
            string[] parms = controller.parameters.Select(p => p.name + ":" + p.type).ToArray();
            Say("verify controller params: " + string.Join(",", parms));
        }

        foreach (string name in new[] { "Player_Luo", "Player_Xia", "Villager" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
            if (prefab == null) { problems.Add("missing prefab " + name); continue; }
            var cc = prefab.GetComponent<CharacterController>();
            var anim = prefab.GetComponent<Animator>();
            var driver = prefab.GetComponent<HeroAnimatorDriver>();
            Say($"verify {name}: CharacterController={cc != null} Animator={anim != null} " +
                $"controller={(anim != null && anim.runtimeAnimatorController != null)} " +
                $"avatarHuman={(anim != null && anim.avatar != null && anim.avatar.isHuman)} " +
                $"driver={driver != null} renderers={prefab.GetComponentsInChildren<Renderer>(true).Length} " +
                $"weaponSocket={FindDeep(prefab.transform, "WeaponSocket") != null}");
            if (cc == null || anim == null || anim.runtimeAnimatorController == null || driver == null)
                problems.Add(name + " missing required components");
            if (anim != null && (anim.avatar == null || !anim.avatar.isHuman))
                problems.Add(name + " avatar is not Humanoid");
        }

        foreach (string name in new[] { "Pickup_Weapon", "Pickup_Wrench", "CityBlock", "StreetProps" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
            if (prefab == null) { problems.Add("missing prefab " + name); continue; }
            Say($"verify {name}: renderers={prefab.GetComponentsInChildren<Renderer>(true).Length} " +
                $"colliders={prefab.GetComponentsInChildren<Collider>(true).Length}");
            if (prefab.GetComponentsInChildren<Renderer>(true).Length == 0)
                problems.Add(name + " has no renderers");
        }
        var pickup = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Pickup_Weapon.prefab");
        if (pickup != null && pickup.GetComponent<WeaponPickup>()?.weapon == null)
            problems.Add("Pickup_Weapon has no WeaponData");

        bool hasWeaponData =
            File.Exists(Root + "/ScriptableObjects/Weapons/Weapon_Hammer.asset") ||
            File.Exists(WeaponDataDir + "/Weapon_Hammer.asset");
        bool hasEnemyData =
            File.Exists(Root + "/ScriptableObjects/Enemies/Enemy_Villager.asset") ||
            File.Exists(EnemyDataDir + "/Enemy_Villager.asset");
        bool hasInput = Directory.Exists(InputDir) &&
            Directory.GetFiles(InputDir, "*.inputactions").Length > 0;
        Say($"verify data: weaponData={hasWeaponData} enemyData={hasEnemyData} inputActions={hasInput}");
        if (!hasWeaponData) problems.Add("missing weapon data asset");
        if (!hasEnemyData) problems.Add("missing enemy data asset");
        if (!hasInput) problems.Add("missing .inputactions asset");

        foreach (string fbx in new[] { LuoFbx, XiaFbx })
        {
            var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
            Say($"verify import {fbx}: animationType={importer?.animationType} avatarSetup={importer?.avatarSetup}");
            if (importer == null || importer.animationType != ModelImporterAnimationType.Human)
                problems.Add(fbx + " is not Humanoid");
        }

        if (problems.Count > 0)
            throw new Exception("[ProjectSetup] VERIFY FAILED: " + string.Join("; ", problems));
        Say("verify: all checks passed");
    }
}
