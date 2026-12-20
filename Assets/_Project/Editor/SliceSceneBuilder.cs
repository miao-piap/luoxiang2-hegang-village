using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Luo2.Gameplay2D;
using Luo2;
using Luo2.Rig2D;

/// Builds the 2-minute vertical slice scene (Luo2_Slice):
/// Rig2D heroes + Gameplay2D layer + city street + villagers +
/// weapon pickups (locked at start) + icon HUD.
///   -executeMethod SliceSceneBuilder.BuildScene
///   -executeMethod SliceSceneBuilder.BuildLinuxPlayer
public static partial class SliceSceneBuilder
{
    const string Art = "Assets/_Project/Art2D";
    const string SliceArt = "Assets/_Project/ArtSlice";
    const string ScenePath = "Assets/_Project/Scenes/Luo2_2D_Slice.unity"; // "2D" keeps the 3D Bootstrap out

    public static void BuildScene()
    {
        Directory.CreateDirectory(SliceArt);
        var groundSprite = MakeSprite("ground", 256, 64, (x, y) =>
            y > 58 ? new Color(0.62f, 0.63f, 0.66f)              // sidewalk lip
            : y > 54 ? new Color(0.35f, 0.36f, 0.40f)
            : (x % 64 < 30 && y > 18 && y < 24)
                ? new Color(0.95f, 0.78f, 0.25f)                  // road dashes
                : new Color(0.16f, 0.17f, 0.20f));                // asphalt
        var glowSprite = MakeSprite("glow", 128, 128, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(64, 64)) / 64f;
            return new Color(1f, 0.82f, 0.35f, Mathf.Clamp01(1f - d) * 0.55f);
        });

        var scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---- city street: modeled 2.5D diorama (all geometry,
        // unified dusk style; heroes walk on y=0, see
        // DioramaStreetBuilder / Docs/DIORAMA-25D-STREET.md) ----
        var streetBg = DioramaStreetBuilder.BuildStreet();
        var levelGo = new GameObject("CityLevel");
        var level = levelGo.AddComponent<CityLevel2D>();
        level.backgroundSprites = new Sprite[0];
        level.streetLength = 104f;   // + final chapter arena   // street + village gate + inner
        level.groundSprite = null;   // street floor art replaces it
        level.platformSprite = null;   // per-platform art below
        // all platforms are modeled geometry now (street
        // awnings + village firewood/wall/roof/...); null = no
        // flat sprite art over the modeled scenery
        level.platformSprites = new Sprite[20];
        level.platformFlipX = new[]
            { false, false, false, false, false, false, true,
              false, false, false, false, false,
              false, false, false, false, false, false, false, false };
        level.groundTint = Color.white;
        level.platforms = new[]
        {
            new Vector3(7.5f, 1.7f, 3.4f), new Vector3(11f, 2.8f, 3.4f),
            new Vector3(15.5f, 1.7f, 3.4f), new Vector3(20f, 3.2f, 4.2f),
            new Vector3(24.5f, 1.9f, 3.4f), new Vector3(29f, 2.8f, 3.4f),
            new Vector3(33f, 1.7f, 3.4f),
            // gate climb chain (manifest heights, Luo can walk it,
            // Xia double-jumps shortcuts); narrow colliders where
            // the manifest says so (tricycle cargo / rack rod)
            new Vector3(47.5f, 1.25f, 3.5f),
            new Vector3(51f, 1.95f, 2.2f),
            new Vector3(54.5f, 2.7f, 3.5f),
            new Vector3(58f, 3.5f, 3.0f),
            new Vector3(61.5f, 3.5f, 4.0f),
            // inner climb chain (well rim / haystack top narrow)
            new Vector3(64f, 1.25f, 3.5f),
            new Vector3(67.5f, 1.6f, 1.25f),
            new Vector3(71f, 1.9f, 3.5f),
            new Vector3(74.5f, 2.6f, 1.2f),
            new Vector3(77.5f, 3.4f, 3.5f),
            new Vector3(81f, 3.9f, 4.0f),
            new Vector3(84.5f, 2.7f, 2.0f),
            new Vector3(78.8f, 1.1f, 3.2f),
        };
        DioramaStreetBuilder.BuildPlatforms(
            streetBg, level.platforms, 7);
        // ---- village gate/inner/final: modeled 2.5D diorama,
        // same unified style as the street ----
        var villageBg = DioramaVillageBuilder.BuildVillage();
        DioramaVillageBuilder.BuildPlatforms(
            villageBg, level.platforms, 7, 13);

        // ---- heroes (Rig2D prefabs + Gameplay2D layer) ----
        var luo = MakeHero("LuoXiang", new Vector3(0f, 0.05f, 0f));
        var xia = MakeHero("XiaWeisong", new Vector3(0f, 0.05f, 0f));
        // single hero on screen: standby hero authored inactive
        // so it never renders beside Luo (editor/first frame);
        // HeroSwap2D.Awake wakes it and hides its renderers
        xia.gameObject.SetActive(false);

        // ---- controlled villagers: 32 catalog kinds, strict chapters ----
        // Ch1 street x<=20 (8 kinds), Ch2 alley/rooftop/gate-climb
        // 20<x<58 (8 villager kinds + He Shangsheng boss), Ch3 village
        // 58<=x<86 (11 kinds, below), Final x>=86 all 32 in waves.
        // Prefabs: Villager/VillageEnemy builders (old 6) +
        // EnemyRosterBuilder.BuildAll (new 25). Stats from catalog.
        var villagers = new List<VillagerAttack2D>();
        var finalVillagers = new List<VillagerAttack2D>();

        VillagerAttack2D SpawnEnemy(string id, float x, string prefix,
                                    bool dormant)
        {
            if (!EnemyCatalog2D.TryGet(id, out var def))
            {
                Debug.LogError("[Slice] unknown enemy id " + id);
                return null;
            }
            string prefabName = id == "HeShangSheng" && dormant
                ? "HeShangShengFinal2D" : id + "2D";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/_Project/Prefabs/Rig2D/{prefabName}.prefab");
            if (prefab == null)
            {
                Debug.LogError("[Slice] missing enemy prefab " + id
                    + "2D - run EnemyRosterBuilder.BuildAll first");
                return null;
            }
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            g.name = prefix + id;
            g.transform.position = new Vector3(x, 0.05f, 0f);
            if (id == "Guard")
            {
                var ctrl = AssetDatabase
                    .LoadAssetAtPath<RuntimeAnimatorController>(
                    "Assets/_Project/Animations/Rig2D/Villager_Guard.controller");
                var anim = g.GetComponentInChildren<Animator>();
                if (ctrl != null && anim != null)
                    anim.runtimeAnimatorController = ctrl;
            }
            var npc = g.GetComponent<Npc2D>();
            npc.enemyId = id;
            if (!def.IsNew)
                npc.kind = id switch
                {
                    "Dancer" => VillagerKind.Dancer,
                    "Delivery" => VillagerKind.Delivery,
                    "Cleaner" => VillagerKind.Cleaner,
                    "HoeFarmer" => VillagerKind.HoeFarmer,
                    "LanternPatrol" => VillagerKind.LanternPatrol,
                    _ => VillagerKind.Guard,
                };
            npc.hp = npc.maxHp = def.Hp; npc.poiseMax = def.Poise;
            npc.speed = def.Speed;
            npc.aggroRange = 4.5f;
            npc.target = luo.transform;
            var atk = g.AddComponent<VillagerAttack2D>();
            if (dormant) g.SetActive(false);
            return atk;
        }

        var streetSpawns = new[]
        {
            // Ch1: dancer pair first (aura lesson), guard after the
            // wrench pickup (x13.9) for the shield lesson.
            ("Dancer", 6.5f), ("Dancer", 9f),
            ("ConvenienceClerk", 10.6f), ("FitnessCoach", 12.2f),
            ("Guard", 15f), ("Repairman", 16.4f),
            ("TrafficAssistant", 17.8f), ("NightMarketVendor", 19.2f),
            ("PropertyManager", 19.8f),
            // Ch2: alley/rooftop, then gate-climb approach; boss at
            // x35.2 wakes only when this whole list is down.
            ("Cleaner", 21.5f), ("Electrician", 23.5f),
            ("Delivery", 27f), ("ParcelThrower", 29.5f),
            ("RooftopPouncer", 31.5f), ("Delivery", 33f),
            ("BbqVendor", 42f), ("AcRepairTech", 48f),
            ("PigeonFeeder", 54f),
        };
        foreach (var (id, x) in streetSpawns)
        {
            var atk = SpawnEnemy(id, x, "Villager_", false);
            if (atk != null) villagers.Add(atk);
        }

        // ---- street-end mini-boss: He Shangsheng, dormant until
        // the street is cleared (BossRig2DBuilder.BuildAll first) ----
        BossHeShangSheng2D boss = null;
        var bossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/Rig2D/HeShangSheng2D.prefab");
        if (bossPrefab == null)
            Debug.LogError("[Slice] missing HeShangSheng2D prefab"
                + " - run BossRig2DBuilder.BuildAll first");
        else
        {
            var bg2 = (GameObject)PrefabUtility
                .InstantiatePrefab(bossPrefab);
            bg2.name = "Boss_HeShangSheng";
            bg2.transform.position = new Vector3(35.2f, 0.05f, 0f);
            boss = bg2.GetComponent<BossHeShangSheng2D>();
            boss.target = luo.transform;
            bg2.SetActive(false);   // drops in when the street clears
        }

        // ---- village scenery (gate -> inner), gate barrier,
        // village enemies dormant until the boss falls ----
        // Q09: door frames shipped filterMode=Point; at non-1:1
        // display that aliases - Bilinear, GUID/pivot untouched
        foreach (var n in new[]
                 {
                     "prop_door_couplet_closed",
                     "prop_door_couplet_blank",
                     "prop_door_couplet_open",
                     "prop_door_couplet_leaf",
                     "prop_door_couplet_open_bg",
                 })
        {
            string path = $"{Art}/VillageInner/{n}.png";
            var imp = AssetImporter.GetAtPath(path)
                      as TextureImporter;
            if (imp != null && imp.filterMode != FilterMode.Bilinear)
            {
                imp.filterMode = FilterMode.Bilinear;
                imp.SaveAndReimport();
            }
        }
        var villageGo = new GameObject("VillageLevel");
        var villageLevel = villageGo.AddComponent<VillageLevel2D>();
        villageLevel.streetBackground = streetBg;
        {
            var names = new List<string>();
            var sprites = new List<Sprite>();
            foreach (var dir in new[] { "VillageGate", "VillageInner" })
            foreach (var path in Directory.GetFiles(
                         $"{Art}/{dir}", "*.png"))
            {
                string n = Path.GetFileNameWithoutExtension(path);
                if (n.StartsWith("Hoe") || n.StartsWith("CarryingPole"))
                    continue;   // candidate weapons, not placed yet
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(
                    path.Replace('\\', '/'));
                if (sp == null)
                {
                    Debug.LogError("[Slice] village sprite null " + path);
                    continue;
                }
                names.Add(n); sprites.Add(sp);
            }
            villageLevel.spriteNames = names.ToArray();
            villageLevel.sprites = sprites.ToArray();
            Debug.Log($"[Slice] village sprites assigned: {names.Count}");
        }
        var barrier = new GameObject("VillageGateBarrier");
        barrier.transform.position = new Vector3(39.2f, 2.5f, 0f);
        barrier.AddComponent<BoxCollider2D>().size =
            new Vector2(0.6f, 7f);

        var villageVillagers = new List<VillagerAttack2D>();
        var villageSpawns = new[]
        {
            // Ch3 village: lantern first, hoe on the drying ground
            // (door guard), every ch3 kind exactly once.
            ("LanternPatrol", 63.5f), ("WellKeeper", 65.2f),
            ("JarThrower", 67f), ("PotLidBlocker", 69.2f),
            ("HoeFarmer", 71f), ("BambooCutter", 73f),
            ("StoveCook", 75f), ("GrainSackBrute", 77.5f),
            ("PaperEffigyMaker", 80f), ("BellRingerAcolyte", 82f),
            ("FirecrackerKid", 84f),
        };
        foreach (var (id, x) in villageSpawns)
        {
            var atk = SpawnEnemy(id, x, "Village_", true);
            if (atk == null) continue;
            var g = atk.gameObject;
            var enemyAudio = g.AddComponent<VillageEnemyAudio2D>();
            string loop = id == "HoeFarmer" ? "sfx_hoe_drag_loop"
                        : "sfx_lantern_patrol_bell_loop";
            string loopPath = "Assets/_Project/Audio2D/VillageInner/"
                              + loop + ".wav";
            SetAudioImport(loopPath,
                           AudioClipLoadType.DecompressOnLoad, 0.7f);
            enemyAudio.patrolLoop =
                AssetDatabase.LoadAssetAtPath<AudioClip>(loopPath);
            enemyAudio.patrolVolume = 0.5f;
            enemyAudio.target = luo.transform;
            villageVillagers.Add(atk);
        }

        // FINAL CHAPTER (x>=86): all 32 kinds staged dormant in
        // waves (FinalWaveDirector2D wakes 3-5 at a time, elites
        // last). He Shangsheng fields as a villager here; his boss
        // prefab is the ch2 mini-boss, so use the roster prefab if
        // present, else skip with an error from SpawnEnemy.
        for (int w = 0; w < EnemyCatalog2D.FinalWaves.Length; w++)
        {
            var wave = EnemyCatalog2D.FinalWaves[w];
            for (int i = 0; i < wave.Length; i++)
            {
                float x = 88f + i * 3.2f + (w % 2) * 1.1f;
                var atk = SpawnEnemy(wave[i], x, "Final_", true);
                if (atk != null) finalVillagers.Add(atk);
            }
        }
        var finalDirector = new GameObject("FinalWaveDirector")
            .AddComponent<FinalWaveDirector2D>();
        finalDirector.hero = luo.transform;
        finalDirector.arenaGateX = 86f;
        finalDirector.waveMembers = finalVillagers.ToArray();

        // ---- weapon pickups: nothing owned at start ----
        // authored PickupGlow layer under each pickup (breathing
        // pulse in WeaponUnlock2D), not the code-drawn glow
        var pickupGlow = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/Weapons/PickupGlow.png");
        // STRICT chapters (user decision 2026-12-20): a weapon is
        // only placed in its own chapter - Ch1 hammer/wrench/pistol,
        // Ch2 pipe/smg, Ch3 screwdriver/hoe/pole/shotgun/nailgun,
        // Final chainsaw (staged just before the arena) + road sign
        // (inside the arena entrance).
        MakePickup("hammer", "Hammer", "大锤", $"{Art}/Weapons/Hammer_Pickup.png",
            new Vector3(3.2f, 0.62f, 0f), pickupGlow);
        // wrench node pulled early (alley toolbox, ~1:55 in the full
        // run): Xia must not stay bare-handed until mid-game. It sits
        // past the dancer pair, before the guard, so the first
        // wrench swing can help crack his shield.
        MakePickup("wrench", "Wrench", "扳手", $"{Art}/Weapons/Wrench_Pickup.png",
            new Vector3(13.9f, 0.62f, 0f), pickupGlow);        // swap to Xia
        // Ch2: steel pipe on the sign-beam platform (x29) - Luo's
        // chapter reward before the He Shangsheng mini-boss.
        MakePickup("pipe", "Steel Pipe", "钢管", $"{Art}/Weapons/SteelPipe_Pickup.png",
            new Vector3(29f, 3.45f, 0f), pickupGlow);          // on a platform
        // Final chapter: road sign on the ground just inside the
        // all-enemies arena entrance (x>=86), grabbable as the
        // first final-chapter fight starts.
        MakePickup("sign", "Road Sign", "路牌", $"{Art}/Weapons/RoadSign_Pickup.png",
            new Vector3(87.3f, 0.62f, 0f), pickupGlow);
        // Xia's later weapons wait in the village (roof rewards,
        // still earned by pickup, never owned at start)
        MakePickup("screwdriver", "Screwdriver", "螺丝刀",
            $"{Art}/Weapons/Screwdriver_Pickup.png",
            new Vector3(61.5f, 4.15f, 0f), pickupGlow);
        MakePickup("nailgun", "Nail Gun", "射钉枪",
            $"{Art}/Weapons/NailGun_Pickup.png",
            new Vector3(81f, 4.55f, 0f), pickupGlow);
        // chapter weapons (all pickup-earned, never owned at start):
        // Ch1 pistol (alley), Ch2 smg (rooftop), Ch3 hoe/pole/shotgun
        // (village), Final chainsaw before the all-enemies arena
        MakePickup("pistol", "Pistol", "手枪",
            $"{Art}/Weapons/Pistol_Pickup.png",
            new Vector3(20f, 3.45f, 0f), pickupGlow);
        MakePickup("smg", "SMG", "冲锋枪",
            $"{Art}/Weapons/SMG_Pickup.png",
            new Vector3(54.5f, 3.6f, 0f), pickupGlow);
        MakePickup("hoe", "Hoe", "锄头",
            $"{Art}/Weapons/Hoe_Pickup.png",
            new Vector3(67.5f, 2.5f, 0f), pickupGlow);
        MakePickup("pole", "Carrying Pole", "扁担",
            $"{Art}/Weapons/CarryingPole_Pickup.png",
            new Vector3(74.5f, 3.5f, 0f), pickupGlow);
        MakePickup("shotgun", "Shotgun", "霰弹枪",
            $"{Art}/Weapons/Shotgun_Pickup.png",
            new Vector3(77.5f, 4.3f, 0f), pickupGlow);
        MakePickup("chainsaw", "Chainsaw", "电锯",
            $"{Art}/Weapons/Chainsaw_Pickup.png",
            new Vector3(84.5f, 3.6f, 0f), pickupGlow);

        // ---- camera + HUD + swap + bootstrap ----
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 3.1f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.2f, 0.32f);
        camGo.transform.position = new Vector3(0f, 1.55f, -10f);
        camGo.AddComponent<AudioListener>();
        var rig = camGo.AddComponent<CameraRig2D>();
        rig.height = 1.55f;
        rig.minX = -1f; rig.maxX = 37f;

        var hud = new GameObject("Hud").AddComponent<Hud2D>();
        var hints = new GameObject("TutorialHints")
            .AddComponent<TutorialHints2D>();
        BuildHudIcons(hud, hints);

        var swapGo = new GameObject("HeroSwap");
        var swap = swapGo.AddComponent<HeroSwap2D>();
        swap.heroA = luo.GetComponent<HeroMotor2D>();
        swap.heroB = xia.GetComponent<HeroMotor2D>();
        swap.combatA = luo.GetComponent<MeleeCombat2D>();
        swap.combatB = xia.GetComponent<MeleeCombat2D>();
        swap.nameA = "LUO"; swap.nameB = "XIA";
        swap.cameraRig = rig;
        swap.hud = hud;

        var boot = new GameObject("SliceBootstrap").AddComponent<SliceBootstrap2D>();
        boot.heroA = swap.heroA; boot.heroB = swap.heroB;
        boot.combatA = swap.combatA; boot.combatB = swap.combatB;
        boot.healthA = luo.GetComponent<HeroHealth2D>();
        boot.healthB = xia.GetComponent<HeroHealth2D>();
        boot.swap = swap; boot.hud = hud; boot.cameraRig = rig;
        boot.hints = hints;
        hints.heroA = swap.heroA; hints.heroB = swap.heroB;
        hints.combatA = swap.combatA; hints.combatB = swap.combatB;
        hints.swap = swap;
        var enemyList = new List<Transform>();
        foreach (var v in villagers) enemyList.Add(v.transform);
        foreach (var v in villageVillagers) enemyList.Add(v.transform);
        foreach (var v in finalVillagers) enemyList.Add(v.transform);
        if (boss != null) enemyList.Add(boss.transform);
        hints.enemies = enemyList.ToArray();
        boot.villagers = villagers.ToArray();
        boot.villageVillagers = villageVillagers.ToArray();
        boot.finalVillagers = finalVillagers.ToArray();
        boot.finalDirector = finalDirector;
        boot.villageLevel = villageLevel;
        boot.villageBarrier = barrier;
        boot.boss = boss;
        var flow = new GameObject("GameFlow").AddComponent<GameFlow2D>();
        flow.hud = hud; flow.hints = hints;
        BuildGameFlow(flow);
        boot.flow = flow;
        // phone touch layer (hidden on desktop, see TouchControls2D)
        var touch = new GameObject("TouchControls")
            .AddComponent<TouchControls2D>();
        touch.heroA = swap.heroA; touch.heroB = swap.heroB;
        touch.combatA = swap.combatA; touch.combatB = swap.combatB;
        touch.swap = swap; touch.flow = flow;
        touch.hud = hud; touch.hints = hints;
        BuildTouchControls(touch);
        boot.touch = touch;
        BuildBreakables(boot, hud);
        BuildCheckpoints(boot, hud, flow);
        BuildAudioVfx(boot);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[]
            { new EditorBuildSettingsScene(ScenePath, true) };
        PlayerSettings.companyName = "HeGang";
        PlayerSettings.productName = "Luo Xiang and Xia Weisong 2";
        PlayerSettings.runInBackground = true;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        AssetDatabase.SaveAssets();
        Debug.Log("[Slice] scene built " + ScenePath);
    }
}
