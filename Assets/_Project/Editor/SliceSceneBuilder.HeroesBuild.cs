using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Luo2.Gameplay2D;
using Luo2;
using Luo2.Rig2D;

public static partial class SliceSceneBuilder
{
    static GameObject MakeHero(string character, Vector3 pos)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            $"Assets/_Project/Prefabs/Rig2D/{character}2D.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.position = pos;
        var old = go.GetComponent<Hero2DController>();
        if (old != null) old.enabled = false;   // Gameplay2D layer drives now
        var animator = go.GetComponentInChildren<Animator>();
        var visual = go.transform.Find("Visual");
        var motor = go.AddComponent<HeroMotor2D>();
        motor.animator = animator; motor.visual = visual;
        var combat = go.AddComponent<MeleeCombat2D>();
        combat.animator = animator; combat.motor = motor;
        combat.heroId = character == "LuoXiang" ? "Luo" : "Xia";
        combat.heavyHero = character == "LuoXiang";
        if (character == "LuoXiang")
        {
            // slow heavy rhythm: 0.45s swings, 0.22s-class windup
            combat.comboCooldown = new[] { 0.45f, 0.45f, 0.62f };
            combat.strikeDelay = 0.2f;
            combat.baseDamage = SoftLockTuning.LuoBaseDamage;
            combat.basePoiseDamage = SoftLockTuning.LuoBasePoise;
            combat.bareDamage = SoftLockTuning.LuoBareDamage;
            combat.barePoiseDamage = SoftLockTuning.LuoBarePoise;
        }
        else
        {
            // fast light rhythm: 0.16s swings, 0.08s-class windup
            combat.comboCooldown = new[] { 0.16f, 0.16f, 0.3f };
            combat.strikeDelay = 0.09f;
            combat.baseDamage = SoftLockTuning.XiaBaseDamage;
            combat.basePoiseDamage = SoftLockTuning.XiaBasePoise;
            combat.bareDamage = SoftLockTuning.XiaBareDamage;
            combat.barePoiseDamage = SoftLockTuning.XiaBarePoise;
        }
        combat.weaponSocket = go.GetComponentInChildren<WeaponSocket2D>();
        combat.nailProjectileSprite = AssetDatabase
            .LoadAssetAtPath<Sprite>($"{Art}/Weapons/NailProjectile.png");
        combat.nailStuckSprite = AssetDatabase
            .LoadAssetAtPath<Sprite>($"{Art}/Weapons/NailStuck.png");
        go.AddComponent<HeroHealth2D>();
        return go;
    }

    static void MakePickup(string id, string en, string zh, string spritePath,
                           Vector3 pos, Sprite glow)
    {
        var go = new GameObject("Pickup_" + id);
        go.transform.position = pos;
        // PickupGlow under the icon: halo + star glints + ground
        // shadow in one layer; WeaponUnlock2D pulses it while the
        // icon bobs above (shadow stays planted on the floor)
        var glowGo = new GameObject("Glow");
        glowGo.transform.SetParent(go.transform, false);
        glowGo.transform.localPosition = new Vector3(0f, -0.3f, 0f);
        glowGo.transform.localScale = Vector3.one * 2.1f;
        var gsr = glowGo.AddComponent<SpriteRenderer>();
        gsr.sprite = glow; gsr.sortingOrder = SortingLayers.Pickup;
        var iconGo = new GameObject("Icon");
        iconGo.transform.SetParent(go.transform, false);
        var sr = iconGo.AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
        sr.sortingOrder = SortingLayers.CharacterFront;
        if (sr.sprite != null && sr.sprite.bounds.size.y > 0f)
        {
            float k = 0.72f / sr.sprite.bounds.size.y;
            go.transform.localScale = Vector3.one * k;
        }
        var trig = go.AddComponent<CircleCollider2D>();
        trig.isTrigger = true; trig.radius = 0.6f;
        var unlock = go.AddComponent<WeaponUnlock2D>();
        unlock.weaponId = id; unlock.displayNameEn = en; unlock.displayNameZh = zh;
    }

    static Sprite MakeSprite(string name, int w, int h,
                             System.Func<int, int, Color> pixel)
    {
        string path = $"{SliceArt}/{name}.png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            tex.SetPixel(x, y, pixel(x, y));
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 100f;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    public static void BuildLinuxPlayer() => BuildLinux(false);

    // Tester build: DEVELOPMENT_BUILD so the scripted AutoTest
    // playthrough (-luo2-slice-test) is compiled in. Release
    // builds (Linux/Android) exclude AutoTest per architecture
    // plan P1; never ship this build to players.
    public static void BuildLinuxPlayerDev() => BuildLinux(true);

    static void BuildLinux(bool development)
    {
        BuildScene();
        string outDir = Path.Combine(
            System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.UserProfile),
            "workspace/projects/luoxiang2-unity3d/Build/Slice");
        Directory.CreateDirectory(outDir);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.Combine(outDir, "Luo2Slice"),
            target = BuildTarget.StandaloneLinux64,
            options = development
                ? BuildOptions.Development
                : BuildOptions.None,
        });
        Debug.Log("[Slice] player build " + report.summary.result
                  + " size=" + report.summary.totalSize);
        if (report.summary.result !=
            UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }

    public static void BuildAndroidPlayer()
    {
        BuildScene();
        PlayerSettings.SetApplicationIdentifier(
            UnityEditor.Build.NamedBuildTarget.Android,
            "com.luoxiang.hegang");
        PlayerSettings.Android.targetArchitectures =
            AndroidArchitecture.ARMv7;
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        PlayerSettings.SetScriptingBackend(
            UnityEditor.Build.NamedBuildTarget.Android,
            ScriptingImplementation.Mono2x);
        // Landscape only (both sides): portrait crops the
        // side-scroller to an unplayable sliver. Set here so a
        // rebuild can never regress to full-sensor rotation.
        PlayerSettings.defaultInterfaceOrientation =
            UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.bundleVersion = "1.0.2";
        PlayerSettings.Android.bundleVersionCode = 3;
        string outDir = "/home/hatch/luo2build/Build/Android";
        Directory.CreateDirectory(outDir);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.Combine(outDir,
                "luoxiang2-hegang.apk"),
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        Debug.Log("[Slice] android build " + report.summary.result
                  + " size=" + report.summary.totalSize);
        if (report.summary.result !=
            UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }
}
