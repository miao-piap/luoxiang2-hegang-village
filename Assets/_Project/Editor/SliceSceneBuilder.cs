using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Luo2.Gameplay2D;
using Luo2.Rig2D;

/// Builds the 2-minute vertical slice scene (Luo2_Slice):
/// Rig2D heroes + Gameplay2D layer + city street + villagers +
/// weapon pickups (locked at start) + icon HUD.
///   -executeMethod SliceSceneBuilder.BuildScene
///   -executeMethod SliceSceneBuilder.BuildLinuxPlayer
public static class SliceSceneBuilder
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

        // ---- city street: 6-layer parallax anime street ----
        // (sky / far skyline / shops / sidewalk / road / brick fg,
        // same layout as StreetSceneBuilder; heroes walk on y=0)
        var streetBg = BuildStreetLayers();
        var levelGo = new GameObject("CityLevel");
        var level = levelGo.AddComponent<CityLevel2D>();
        level.backgroundSprites = new Sprite[0];
        level.streetLength = 104f;   // + final chapter arena   // street + village gate + inner
        level.groundSprite = null;   // street floor art replaces it
        level.platformSprite = null;   // per-platform art below
        const string Plat = Art + "/AwningPlatforms";
        Sprite PlatSprite(string n)
        {
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>($"{Plat}/{n}.png");
            if (sp == null) Debug.LogError("[Slice] missing platform " + n);
            return sp;
        }
        // allocation per AWNING-PLATFORM-ART-MANIFEST (no repeats
        // next to each other): 7.5 red awning / 11 AC row /
        // 15.5 balcony / 20 metal tile / 24.5 teal awning /
        // 29 sign beam / 33 balcony flipped
        Sprite VillageSprite(string dir, string n)
        {
            // meta already presets PPU256 + pivot; load as-is
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/{dir}/{n}.png");
            if (sp == null)
                Debug.LogError("[Slice] missing village sprite " + n);
            return sp;
        }
        Sprite Gate(string n) => VillageSprite("VillageGate", n);
        Sprite Inner(string n) => VillageSprite("VillageInner", n);
        level.platformSprites = new[]
        {
            PlatSprite("plat_awning_fabric"),
            PlatSprite("plat_ac_row"),
            PlatSprite("plat_balcony_clothesline"),
            PlatSprite("plat_awning_metal_tile"),
            PlatSprite("plat_awning_fabric_teal"),
            PlatSprite("plat_sign_beam"),
            PlatSprite("plat_balcony_clothesline"),
            // village gate climb: firewood -> tricycle -> yard wall
            // -> drying rack -> roof tiles (screwdriver reward)
            Gate("plat_firewood_stack"),
            Gate("plat_tricycle_cart"),
            Gate("plat_yard_wall"),
            Gate("plat_drying_rack"),
            Gate("plat_roof_tiles_tile"),
            // village inner climb: brick stack -> well -> drying
            // ground -> haystack -> scaffold -> roof ridge
            // (nailgun reward) -> pigsty wall; stone steps ground
            Inner("plat_brick_stack"),
            Inner("plat_well"),
            Inner("plat_drying_ground"),
            Inner("plat_haystack"),
            Inner("plat_bamboo_scaffold"),
            Inner("plat_roof_ridge_tile"),
            Inner("plat_pigsty_wall"),
            Inner("plat_stone_steps"),
        };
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

        // ---- heroes (Rig2D prefabs + Gameplay2D layer) ----
        var luo = MakeHero("LuoXiang", new Vector3(0f, 0.05f, 0f));
        var xia = MakeHero("XiaWeisong", new Vector3(-1.5f, 0.05f, 0f));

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



    // Smashable props + supply drops + collectibles (manifests
    // BREAKABLES-ART / BREAKABLES-EXTRA-ART / COLLECTIBLES-ART).
    // Placement: street teaches with a guaranteed-drop cardboard,
    // village props sit by the shop / drying ground / hall, the
    // water barrier is the only movement blocker (jumpable, off
    // the climb chains). Collectibles: bell shards high on the
    // street awning + inner scaffold, one hidden behind the shop
    // barrel; copper key hidden behind the street wood crate;
    // goblin flyer on the gate drying rack. Sprites load as-is
    // (PPU256 + ground pivots preset in their metas).
    static void BuildBreakables(SliceBootstrap2D boot, Hud2D hud)
    {
        Sprite Load(string path)
        {
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
                Debug.LogError("[Slice] missing breakable art " + path);
            return sp;
        }
        var root = new GameObject("Breakables");
        var director = root.AddComponent<BreakablesDirector2D>();
        director.hud = hud;
        director.supplyGlow = Load($"{Art}/Weapons/PickupGlow.png");
        director.supplyRing =
            Load($"{Art}/PropsZone1/fx_pickup_ring_f1.png");
        director.shardPickupSprite =
            Load($"{Art}/Collectibles/AwakeBellShard_Pickup.png");
        director.shardGlowSprite =
            Load($"{Art}/Collectibles/AwakeBellShard_Glow.png");
        director.bellRingFrames = new[]
        {
            Load($"{Art}/Collectibles/AwakeBellFull_Ring_01.png"),
            Load($"{Art}/Collectibles/AwakeBellFull_Ring_02.png"),
            Load($"{Art}/Collectibles/AwakeBellFull_Ring_03.png"),
        };
        director.healSparkleFrames = new[]
        {
            Load($"{Art}/BreakablesBenefits/HealSparkle_01.png"),
            Load($"{Art}/BreakablesBenefits/HealSparkle_02.png"),
            Load($"{Art}/BreakablesBenefits/HealSparkle_03.png"),
        };
        boot.breakables = director;

        Breakable2D Prop(BreakableKind kind, float x, float hp,
                         Vector2 colSize, float colY, float dropChance,
                         bool guaranteed, string intact,
                         string cracked, string debris,
                         string[] shards, bool blocks = false)
        {
            var go = new GameObject("Breakable_" + kind + "_" + x);
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(x, 0f, 0f);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<BoxCollider2D>();
            var prop = go.AddComponent<Breakable2D>();
            prop.kind = kind;
            prop.maxHp = hp;
            prop.colliderSize = colSize;
            prop.colliderOffset = new Vector2(0f, colY);
            prop.dropChance = dropChance;
            prop.guaranteedDrop = guaranteed;
            prop.blocksMovement = blocks;
            prop.intactSprite = Load(intact);
            prop.crackedSprite = Load(cracked);
            prop.debrisSprite = debris != null ? Load(debris) : null;
            prop.shardSprites = new Sprite[shards.Length];
            for (int i = 0; i < shards.Length; i++)
                prop.shardSprites[i] = Load(shards[i]);
            // shard flight per material (manifest table)
            switch (kind)
            {
                case BreakableKind.WoodBarrel:
                case BreakableKind.WoodCrate:
                    prop.shardSpeedMin = 2.8f; prop.shardSpeedMax = 4.4f;
                    prop.shardSpin = 420f; prop.shardBounce = 0.45f;
                    prop.shardLife = 1.3f;
                    break;
                case BreakableKind.WaterBarrier:
                    prop.shardSpeedMin = 2.4f; prop.shardSpeedMax = 3.8f;
                    prop.shardGravityMul = 0.9f; prop.shardSpin = 360f;
                    prop.shardBounce = 0.5f; prop.shardLife = 1.3f;
                    break;
                case BreakableKind.HayBale:
                case BreakableKind.GrainSacks:
                    prop.shardSpeedMin = 2f; prop.shardSpeedMax = 3.4f;
                    prop.shardGravityMul = 0.5f; prop.shardSpin = 200f;
                    prop.shardBounce = 0f; prop.shardLife = 1.5f;
                    break;
                case BreakableKind.Cardboard:
                    prop.shardSpeedMin = 2f; prop.shardSpeedMax = 3.4f;
                    prop.shardGravityMul = 0.6f; prop.shardSpin = 260f;
                    prop.shardBounce = 0f; prop.shardLife = 1.2f;
                    break;
                // wine jar / water jar: ceramic defaults
            }
            return prop;
        }
        string[] Shards(string prefix, int count)
        {
            var arr = new string[count];
            for (int i = 0; i < count; i++)
                arr[i] = prefix + (i + 1) + ".png";
            return arr;
        }
        const string Brk = Art + "/Breakables";
        const string Pz1 = Art + "/PropsZone1";
        Breakable2D Cardboard(float x, bool guaranteed) => Prop(
            BreakableKind.Cardboard, x, 10f, new Vector2(0.7f, 0.7f),
            0.35f, 0.4f, guaranteed,
            $"{Pz1}/prop_cardboard_intact.png",
            $"{Pz1}/prop_cardboard_cracked.png", null,
            Shards($"{Pz1}/prop_cardboard_shard", 3));
        Breakable2D WoodCrate(float x) => Prop(
            BreakableKind.WoodCrate, x, 35f, new Vector2(0.75f, 0.75f),
            0.38f, 0.5f, false,
            $"{Pz1}/prop_woodcrate_intact.png",
            $"{Pz1}/prop_woodcrate_cracked.png", null,
            Shards($"{Pz1}/prop_woodcrate_shard", 3));
        Breakable2D WineJar(float x, bool guaranteed) => Prop(
            BreakableKind.WineJar, x, 15f, new Vector2(0.7f, 0.75f),
            0.38f, 0.4f, guaranteed,
            $"{Brk}/WineJar_Intact.png", $"{Brk}/WineJar_Cracked.png",
            $"{Brk}/WineJar_Debris.png",
            Shards($"{Brk}/WineJar_Shard", 4));
        Breakable2D WoodBarrel(float x) => Prop(
            BreakableKind.WoodBarrel, x, 40f,
            new Vector2(0.66f, 0.78f), 0.39f, 0.5f, false,
            $"{Brk}/WoodBarrel_Intact.png",
            $"{Brk}/WoodBarrel_Cracked.png",
            $"{Brk}/WoodBarrel_Debris.png",
            Shards($"{Brk}/WoodBarrel_Shard", 4));
        Breakable2D HayBale(float x, bool guaranteed) => Prop(
            BreakableKind.HayBale, x, 20f, new Vector2(0.85f, 0.72f),
            0.36f, 0.3f, guaranteed,
            $"{Brk}/HayBale_Intact.png", $"{Brk}/HayBale_Cracked.png",
            $"{Brk}/HayBale_Debris.png",
            Shards($"{Brk}/HayBale_Shard", 4));

        // street: teach smashing early, crate hides the key,
        // barrier seals the boss-arena edge (jump or smash)
        Cardboard(5.6f, guaranteed: true);
        Cardboard(17.8f, guaranteed: false);
        WoodCrate(23.2f);   // street crate (smash lesson)
        Prop(BreakableKind.WaterBarrier, 31.8f, 60f,
             new Vector2(1.1f, 0.65f), 0.33f, 0f, false,
             $"{Brk}/WaterBarrier_Intact.png",
             $"{Brk}/WaterBarrier_Cracked.png",
             $"{Brk}/WaterBarrier_Debris.png",
             Shards($"{Brk}/WaterBarrier_Shard", 4), blocks: true);
        // village gate: shop-front jars + barrel, the big water
        // jar (was scenery), hay by the locust tree
        WineJar(49.3f, guaranteed: false);
        WineJar(50.05f, guaranteed: true);
        var shopBarrel = WoodBarrel(52.4f);
        Prop(BreakableKind.WaterJar, 53.9f, 25f,
             new Vector2(0.78f, 1.05f), 0.55f, 0.5f, false,
             $"{Art}/VillageGate/prop_water_jar.png",
             $"{Art}/VillageGate/prop_water_jar_cracked.png",
             $"{Art}/VillageGate/prop_water_jar_debris.png",
             Shards($"{Art}/VillageGate/prop_water_jar_shard", 4));
        HayBale(55.7f, guaranteed: false);
        // inner village: alley barrel, drying-ground hay row,
        // grain sacks (was scenery), hall-front jar + crate
        WoodBarrel(65.3f);
        HayBale(69.3f, guaranteed: false);
        HayBale(70.1f, guaranteed: true);
        Prop(BreakableKind.GrainSacks, 73.6f, 30f,
             new Vector2(1.35f, 1f), 0.5f, 0.6f, false,
             $"{Art}/VillageInner/prop_grain_sacks.png",
             $"{Art}/VillageInner/prop_grain_sacks_cracked.png",
             $"{Art}/VillageInner/prop_grain_sacks_debris.png",
             Shards($"{Art}/VillageInner/prop_grain_sacks_shard", 4));
        WineJar(80.5f, guaranteed: false);
        WoodCrate(83.9f);

        void Collect(CollectibleKind kind, float x, float y,
                     string pickup, string glow,
                     Breakable2D revealFrom)
        {
            var go = new GameObject("Collectible_" + kind + "_" + x);
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(x, y, 0f);
            var item = go.AddComponent<Collectible2D>();
            item.kind = kind;
            item.pickupSprite = Load(pickup);
            item.glowSprite = Load(glow);
            item.revealFrom = revealFrom;
        }
        const string Col = Art + "/Collectibles";
        // Q12: only bell shards are pickups (3 placed + elite /
        // water-jar drops). Key/flyer are static decor below.
        Collect(CollectibleKind.AwakeBellShard, 20f, 3.71f,
                $"{Col}/AwakeBellShard_Pickup.png",
                $"{Col}/AwakeBellShard_Glow.png", null);
        Collect(CollectibleKind.AwakeBellShard, 53.05f, 0.55f,
                $"{Col}/AwakeBellShard_Pickup.png",
                $"{Col}/AwakeBellShard_Glow.png", shopBarrel);
        Collect(CollectibleKind.AwakeBellShard, 77.5f, 3.91f,
                $"{Col}/AwakeBellShard_Pickup.png",
                $"{Col}/AwakeBellShard_Glow.png", null);
        // decor: dimmed, nailed, no glow/bob/pickup/count -
        // flyer pinned on the village notice board, copper key
        // hanging beside the inner-village door
        void Decor(string name, string path, float x, float y,
                   float scale, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(x, y, 0f);
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Load(path);
            sr.sortingOrder = order;
        }
        Decor("Decor_GoblinFlyer", $"{Col}/GoblinFlyer_Decor.png",
              47f, 1.45f, 0.55f, -54);
        Decor("Decor_CopperKey", $"{Col}/CopperKey_Decor.png",
              70.15f, 1.55f, 0.5f, -57);
        director.decorCount = 2;
        Debug.Log("[Slice] breakables + collectibles placed");
    }

    // Awake-bell checkpoint stands (CHECKPOINT-ART / -AUDIO
    // manifests): one per region entrance / mid / boss-front, on
    // the main road where they are easy to find, clear of enemy
    // spawns and breakables so respawning is safe. Sprites load
    // as-is (PPU256 + ground pivots preset in their metas - do
    // not SetSpriteImport, it would keep the pivot but the art
    // batch owns its import settings).
    static void BuildCheckpoints(SliceBootstrap2D boot, Hud2D hud,
                                 GameFlow2D flow)
    {
        Sprite Load(string name)
        {
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/Checkpoint/{name}.png");
            if (sp == null)
                Debug.LogError("[Slice] missing checkpoint art " + name);
            return sp;
        }
        var root = new GameObject("Checkpoints");
        var director = root.AddComponent<CheckpointsDirector2D>();
        director.hud = hud;
        director.flow = flow;
        boot.checkpoints = director;
        var bodyOff = Load("CheckpointBell_Inactive");
        var bodyOn = Load("CheckpointBell_Active");
        // street variant (modern lamp-post stand, same bell/ring)
        var streetOff = Load("CheckpointBellStreet_Inactive");
        var streetOn = Load("CheckpointBellStreet_Active");
        var glow = Load("CheckpointGlow");
        var ringOff = Load("CheckpointRing_Inactive");
        var ringOn = Load("CheckpointRing_Active");
        var spots = new[]
        {
            ("street_entry", 1.9f, true),   // teaches saving pre-hammer
            ("street_mid", 19.0f, true),    // past the dancer pair
            ("boss_front", 30.3f, true),    // before the water barrier
            ("village_gate", 41.9f, false), // inside the paifang
            ("village_inner", 61.9f, false),// past the alley arch
        };
        foreach (var (id, x, street) in spots)
        {
            var go = new GameObject("Checkpoint_" + id);
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(x, 0f, 0f);
            var cp = go.AddComponent<Checkpoint2D>();
            cp.id = id;
            cp.bodyInactive = street ? streetOff : bodyOff;
            cp.bodyActive = street ? streetOn : bodyOn;
            cp.glowSprite = glow;
            cp.ringInactive = ringOff;
            cp.ringActive = ringOn;
        }
        Debug.Log("[Slice] checkpoints placed: " + spots.Length);
    }

    // Icon-only HUD + tutorial hint textures (HUDTouch / Weapons
    // *_HUD / TelegraphHUD / Tutorial manifests). No baked text.
    static void BuildHudIcons(Hud2D hud, TutorialHints2D hints)
    {
        Texture2D Tex(string path)
        {
            SetSpriteImport(path, 100f);
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null) Debug.LogError("[Slice] missing HUD sprite " + path);
            return sp != null ? sp.texture : null;
        }
        const string Touch = Art + "/HUDTouch";
        hud.portraitLuo = Tex($"{Touch}/Portrait_LuoXiang.png");
        hud.portraitXia = Tex($"{Touch}/Portrait_XiaWeisong.png");
        hud.portraitLuoBuddy = Tex($"{Touch}/Portrait_LuoXiang_Buddy.png");
        hud.portraitXiaBuddy = Tex($"{Touch}/Portrait_XiaWeisong_Buddy.png");
        hud.portraitFrame = Tex($"{Touch}/HudPortraitFrame.png");
        hud.hpFrame = Tex($"{Touch}/HudHpFrame.png");
        hud.hpFill = Tex($"{Touch}/HudHpFill.png");
        hud.hpDelayFill = Tex($"{Touch}/HudHpDelayFill.png");
        hud.weaponSlot = Tex($"{Touch}/HudWeaponSlot.png");
        hud.weaponSlotSelected = Tex($"{Touch}/HudWeaponSlot_Selected.png");
        hud.nailOn = Tex($"{Touch}/HudNailDot_On.png");
        hud.nailOff = Tex($"{Touch}/HudNailDot_Off.png");
        hud.swapReadyFlash = Tex($"{Art}/TelegraphHUD/SwapReadyFlash.png");
        hud.bellIcon = Tex($"{Art}/TelegraphHUD/BellProgress_On.png");
        hud.perfectDodgeIcon = Tex($"{Art}/Tutorial/HintPerfectDodge.png");
        hud.weaponIconIds = new[]
            { "hammer", "pipe", "hoe", "pole", "shotgun", "sign", "chainsaw",
              "wrench", "pistol", "screwdriver", "smg", "nailgun" };
        hud.weaponIcons = new[]
        {
            Tex($"{Art}/Weapons/Hammer_HUD.png"),
            Tex($"{Art}/Weapons/SteelPipe_HUD.png"),
            Tex($"{Art}/Weapons/Hoe_HUD.png"),
            Tex($"{Art}/Weapons/CarryingPole_HUD.png"),
            Tex($"{Art}/Weapons/Shotgun_HUD.png"),
            Tex($"{Art}/Weapons/RoadSign_HUD.png"),
            Tex($"{Art}/Weapons/Chainsaw_HUD.png"),
            Tex($"{Art}/Weapons/Wrench_HUD.png"),
            Tex($"{Art}/Weapons/Pistol_HUD.png"),
            Tex($"{Art}/Weapons/Screwdriver_HUD.png"),
            Tex($"{Art}/Weapons/SMG_HUD.png"),
            Tex($"{Art}/Weapons/NailGun_HUD.png"),
        };
        hud.weaponIconsLocked = new[]
        {
            Tex($"{Art}/Weapons/Hammer_HUD_Locked.png"),
            Tex($"{Art}/Weapons/SteelPipe_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Hoe_HUD_Locked.png"),
            Tex($"{Art}/Weapons/CarryingPole_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Shotgun_HUD_Locked.png"),
            Tex($"{Art}/Weapons/RoadSign_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Chainsaw_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Wrench_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Pistol_HUD_Locked.png"),
            Tex($"{Art}/Weapons/Screwdriver_HUD_Locked.png"),
            Tex($"{Art}/Weapons/SMG_HUD_Locked.png"),
            Tex($"{Art}/Weapons/NailGun_HUD_Locked.png"),
        };
        // collectible slots + bell progress plaques: texture-only
        // (OnGUI), loaded raw so the PPU256 sprite metas of the
        // collectible art stay untouched
        Texture2D RawTex(string path)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null)
                Debug.LogError("[Slice] missing collect tex " + path);
            return tex;
        }
        const string Col = Art + "/Collectibles";
        hud.bellShardIconLit = RawTex($"{Col}/AwakeBellShard_IconLit.png");
        hud.bellShardIconDim = RawTex($"{Col}/AwakeBellShard_IconDim.png");
        // Q08 HUD checkpoint icon (Small pair, PPU256 as-is)
        hud.checkpointIconLit =
            RawTex($"{Art}/Checkpoint/CheckpointIconSmall_Lit.png");
        hud.checkpointIconDim =
            RawTex($"{Art}/Checkpoint/CheckpointIconSmall_Dim.png");
        const string Tut = Art + "/Tutorial";
        hints.hintMove = Tex($"{Tut}/HintMove.png");
        hints.hintJump = Tex($"{Tut}/HintJump.png");
        hints.hintPickup = Tex($"{Tut}/HintPickup.png");
        hints.hintAttack = Tex($"{Tut}/HintAttackCombo.png");
        hints.hintDodge = Tex($"{Tut}/HintDodge.png");
        hints.hintSwap = Tex($"{Tut}/HintSwap.png");
        hints.hintWeaponCycle = Tex($"{Tut}/HintWeaponCycle.png");
        hints.hintDoubleJump = Tex($"{Tut}/HintDoubleJump.png");
        hints.hintSlam = Tex($"{Tut}/HintSlamDown.png");
        hints.hintPointer = Tex($"{Tut}/HintPointerDown.png");
        hints.hintDone = Tex($"{Tut}/HintDone.png");
        hints.keycap = Tex($"{Tut}/HintKeycap.png");
        hints.keycapWide = Tex($"{Tut}/HintKeycapWide.png");
        // Q11 completion: perfect-dodge / plate (9-slice border
        // 48) / mouse / hold-charge (loaded, no trigger yet)
        hints.hintPerfectDodge = Tex($"{Tut}/HintPerfectDodge.png");
        hints.hintMouseLeft = Tex($"{Tut}/HintMouseLeft.png");
        hints.hintHoldCharge = Tex($"{Tut}/HintHoldCharge.png");
        {
            string platePath = $"{Tut}/HintPlate.png";
            SetSpriteImport(platePath, 100f,
                            new Vector4(48, 48, 48, 48));
            var plate = AssetDatabase.LoadAssetAtPath<Sprite>(
                platePath);
            hints.hintPlate = plate != null ? plate.texture : null;
        }
    }

    // Day-2 audio/VFX assembly: pooled SFX (40 clips), layered BGM
    // stems (base+combat only, never the bgm_* audition mixes),
    // flipbook VFX pools. Import settings per the manifests.
    static void BuildAudioVfx(SliceBootstrap2D boot)
    {
        const string Audio = "Assets/_Project/Audio2D";
        const string Vfx = "Assets/_Project/Art2D/VFX";
        var root = new GameObject("AudioVfx");

        var sfx = root.AddComponent<SfxPlayer2D>();
        var clipPaths = new System.Collections.Generic.List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip",
                                                      new[] { Audio }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileName(path);
            if (name.StartsWith("sfx_") && name.EndsWith(".wav")
                && !name.Contains("_loop"))
                clipPaths.Add(path);
        }
        clipPaths.Sort();
        var clips = new System.Collections.Generic.List<AudioClip>();
        foreach (var path in clipPaths)
        {
            SetAudioImport(path, AudioClipLoadType.DecompressOnLoad, 0.7f);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null) clips.Add(clip);
        }
        sfx.clips = clips.ToArray();
        SetAudioImport($"{Audio}/amb_street_dusk_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        SetAudioImport($"{Audio}/amb_rooftop_alley_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        sfx.ambientStreet = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/amb_street_dusk_loop.wav");
        sfx.ambientRooftop = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/amb_rooftop_alley_loop.wav");
        SetAudioImport($"{Audio}/BossVillage/amb_village_dusk_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        sfx.ambientVillageGate =
            AssetDatabase.LoadAssetAtPath<AudioClip>(
                $"{Audio}/BossVillage/amb_village_dusk_loop.wav");
        SetAudioImport($"{Audio}/VillageInner/amb_village_inner_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        sfx.ambientVillageInner =
            AssetDatabase.LoadAssetAtPath<AudioClip>(
                $"{Audio}/VillageInner/amb_village_inner_loop.wav");
        // chainsaw cut loop: _loop files are skipped above, load
        // by path onto the dedicated looping source instead
        SetAudioImport($"{Audio}/Weapons/sfx_chainsaw_cut_loop.wav",
                       AudioClipLoadType.DecompressOnLoad, 0.7f);
        sfx.chainsawLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/Weapons/sfx_chainsaw_cut_loop.wav");
        if (sfx.chainsawLoop == null)
            Debug.LogError("[Slice] chainsaw loop clip missing");
        Debug.Log($"[Slice] sfx clips assigned: {clips.Count}");

        var music = root.AddComponent<MusicDirector2D>();
        SetAudioImport($"{Audio}/Music/stem_base_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        SetAudioImport($"{Audio}/Music/stem_combat_loop.wav",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        music.stemBase = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/Music/stem_base_loop.wav");
        music.stemCombat = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/Music/stem_combat_loop.wav");
        // boss BGM: ogg only (wav is the master, manifest says pick one)
        SetAudioImport($"{Audio}/BossVillage/bgm_village_combat_loop.ogg",
                       AudioClipLoadType.CompressedInMemory, 0.8f);
        music.bossBgm = AssetDatabase.LoadAssetAtPath<AudioClip>(
            $"{Audio}/BossVillage/bgm_village_combat_loop.ogg");
        if (music.bossBgm == null)
            Debug.LogError("[Slice] boss BGM clip missing");
        // village inner BGM: ogg only (wav stays master)
        SetAudioImport(
            $"{Audio}/VillageInner/bgm_village_inner_explore_loop.ogg",
            AudioClipLoadType.CompressedInMemory, 0.8f);
        music.villageExploreBgm =
            AssetDatabase.LoadAssetAtPath<AudioClip>(
                $"{Audio}/VillageInner/bgm_village_inner_explore_loop.ogg");
        SetAudioImport(
            $"{Audio}/VillageInner/bgm_village_inner_combat_loop.ogg",
            AudioClipLoadType.CompressedInMemory, 0.8f);
        music.villageCombatBgm =
            AssetDatabase.LoadAssetAtPath<AudioClip>(
                $"{Audio}/VillageInner/bgm_village_inner_combat_loop.ogg");
        if (music.villageExploreBgm == null
            || music.villageCombatBgm == null)
            Debug.LogError("[Slice] village BGM clip missing");

        var vfx = root.AddComponent<VfxPlayer2D>();
        Sprite[] Frames(string prefix, int count)
        {
            var arr = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                string path = $"{Vfx}/{prefix}_{i + 1:00}.png";
                SetSpriteImport(path);
                arr[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (arr[i] == null)
                    Debug.LogError("[Slice] missing VFX sprite " + path);
            }
            return arr;
        }
        Sprite One(string name)
        {
            string path = $"{Vfx}/{name}.png";
            SetSpriteImport(path);
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null) Debug.LogError("[Slice] missing VFX sprite " + path);
            return sp;
        }
        Sprite[] Shards(string prefix) => new[]
            { One(prefix + "_A"), One(prefix + "_B"), One(prefix + "_C") };
        vfx.slashLuo = Frames("SlashLuoHeavy", 3);
        vfx.slashXia = Frames("SlashXiaLight", 2);
        vfx.sparkLight = Frames("HitSparkLight", 3);
        vfx.sparkHeavy = Frames("HitSparkHeavy", 4);
        vfx.ring = Frames("ImpactRing", 3);
        vfx.dustLand = Frames("DustLand", 4);
        vfx.dustDash = Frames("DustDash", 3);
        vfx.bellBurst = Frames("BellBurst", 3);
        vfx.bellHalo = Frames("BellHalo", 3);
        vfx.brakeSmoke = Frames("BrakeSmoke", 3);
        vfx.bellShards = Shards("BellShard");
        vfx.shieldShards = Shards("ShieldShard");
        vfx.shadowSprite = One("ShadowEllipse");
        vfx.crackSprite = One("ShieldCrackIcon");
        vfx.slamCrackSprite = One("SlamCrackGround");
        vfx.sweepWarnSprite = One("SweepWarnDash");
        // Q01 telegraph set (TelegraphHUD + VFX manifests, PPU256)
        const string Tele = Art + "/TelegraphHUD";
        Sprite TeleOne(string name)
        {
            string path = $"{Tele}/{name}.png";
            SetSpriteImport(path);
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
                Debug.LogError("[Slice] missing telegraph sprite " + path);
            return sp;
        }
        Sprite[] TeleFrames(string prefix, int count)
        {
            var arr = new Sprite[count];
            for (int i = 0; i < count; i++)
                arr[i] = TeleOne($"{prefix}_{i + 1:00}");
            return arr;
        }
        vfx.fanFlashSprite = TeleOne("FanFlashStar");
        vfx.hornWarnSprite = TeleOne("DeliveryHornWarn");
        vfx.sweatSprite = TeleOne("SweatDrop");
        vfx.dancerRing = TeleFrames("DancerSoundRing", 3);
        vfx.guardArcSprite = TeleOne("GuardShieldArc_Front");
        vfx.guardArcHitSprite = TeleOne("GuardShieldArc_Front_Hit");
        vfx.dancerWave = Frames("DancerSoundWave", 3);

        boot.sfx = sfx;
        boot.music = music;
        boot.vfx = vfx;

        // flash material asset: referencing it in the scene is what
        // makes the _FlashAmount shader ship in the player
        const string MatPath =
            "Assets/_Project/Materials/SpriteFlash2D.mat";
        var flashMat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (flashMat == null)
        {
            flashMat = new Material(Shader.Find("Luo2/SpriteFlash2D"));
            AssetDatabase.CreateAsset(flashMat, MatPath);
        }
        boot.flashMaterial = flashMat;
    }

    static void SetAudioImport(string path, AudioClipLoadType loadType,
                               float quality)
    {
        var imp = AssetImporter.GetAtPath(path) as AudioImporter;
        if (imp == null) return;
        var settings = imp.defaultSampleSettings;
        if (settings.loadType == loadType
            && settings.compressionFormat == AudioCompressionFormat.Vorbis
            && Mathf.Abs(settings.quality - quality) < 0.01f) return;
        settings.loadType = loadType;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = quality;
        imp.defaultSampleSettings = settings;
        imp.SaveAndReimport();
    }

    static void SetSpriteImport(string path, float ppu = 256f) =>
        SetSpriteImport(path, ppu, Vector4.zero);

    // border = 9-slice (x=left y=bottom z=right w=top, Unity order)
    static void SetSpriteImport(string path, float ppu, Vector4 border)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        if (imp.textureType == TextureImporterType.Sprite
            && imp.spritePixelsPerUnit == ppu && !imp.mipmapEnabled
            && imp.spriteBorder == border)
            return;
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        imp.spriteBorder = border;
        imp.mipmapEnabled = false;   // manifests: UI/VFX no mips
        imp.alphaIsTransparency = true;
        imp.filterMode = FilterMode.Bilinear;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
    }

    // Main menu + pause/result/fail flow art (Menu 32 +
    // PauseResult 51 manifests). Combined Btn* art keeps border
    // zero and is scaled uniformly in GameFlow2D (slicing would
    // squash the baked icon); plates/panels get manifest borders.
    static void BuildGameFlow(GameFlow2D flow)
    {
        Sprite Load(string dir, string name, Vector4 border = default)
        {
            string path = $"{Art}/{dir}/{name}.png";
            SetSpriteImport(path, 100f, border);
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null) Debug.LogError("[Slice] missing flow art " + path);
            return sp;
        }
        Sprite Menu(string n, Vector4 b = default) => Load("Menu", n, b);
        Sprite PR(string n, Vector4 b = default) => Load("PauseResult", n, b);
        var btnBorder = new Vector4(64, 48, 64, 48);
        var panelBorder = new Vector4(96, 96, 96, 96);
        var chipBorder = new Vector4(48, 40, 48, 40);

        flow.titleBg = Menu("TitleBg");
        flow.titlePlate = Menu("TitlePlate", new Vector4(96, 72, 96, 72));
        flow.btnPrimary = Menu("BtnPlatePrimary_Normal", btnBorder);
        flow.btnPrimaryPressed = Menu("BtnPlatePrimary_Pressed", btnBorder);
        flow.btnPrimaryDisabled = Menu("BtnPlatePrimary_Disabled", btnBorder);
        flow.btnPlate = Menu("BtnPlate_Normal", btnBorder);
        flow.btnPlatePressed = Menu("BtnPlate_Pressed", btnBorder);
        flow.btnPlateDisabled = Menu("BtnPlate_Disabled", btnBorder);
        flow.chipPlate = Menu("ChipPlate", chipBorder);
        flow.iconStart = Menu("IconStart");
        flow.iconSettings = Menu("IconSettings");
        flow.iconLanguage = Menu("IconLanguage");
        flow.iconVolume = Menu("IconVolume");
        flow.iconVolumeMute = Menu("IconVolumeMute");
        flow.bellLarge = Menu("BellAwake_Large");

        flow.dimOverlay = PR("DimOverlay");
        flow.headerPlate = PR("HeaderPlate", new Vector4(80, 56, 80, 56));
        flow.divider = PR("DividerOrnament", new Vector4(40, 16, 40, 16));
        flow.panelPause = PR("PanelPause", panelBorder);
        flow.panelResult = PR("PanelResult", panelBorder);
        flow.panelFail = PR("PanelFail", panelBorder);
        flow.btnResume = PR("BtnResume_Normal");
        flow.btnResumePressed = PR("BtnResume_Pressed");
        flow.btnRestart = PR("BtnRestart_Normal");
        flow.btnRestartPressed = PR("BtnRestart_Pressed");
        flow.btnSettings = PR("BtnSettings_Normal");
        flow.btnSettingsPressed = PR("BtnSettings_Pressed");
        flow.btnHome = PR("BtnHome_Normal");
        flow.btnHomePressed = PR("BtnHome_Pressed");
        flow.btnNext = PR("BtnNext_Normal");
        flow.btnNextPressed = PR("BtnNext_Pressed");
        flow.btnReplay = PR("BtnReplay_Normal");
        flow.btnReplayPressed = PR("BtnReplay_Pressed");
        flow.btnRetryBig = PR("BtnRetryBig_Normal");
        flow.btnRetryBigPressed = PR("BtnRetryBig_Pressed");
        flow.rating1 = PR("RatingBadge_1Star");
        flow.rating2 = PR("RatingBadge_2Star");
        flow.rating3 = PR("RatingBadge_3Star");
        flow.statPlate = PR("StatRowPlate", new Vector4(56, 44, 56, 44));
        flow.iconTime = PR("IconTime");
        flow.iconKOs = PR("IconKOs");
        flow.iconCombo = PR("IconCombo");
        flow.iconDowned = PR("IconDowned");
        flow.sliderTrack = PR("SliderTrack", new Vector4(32, 24, 32, 24));
        flow.sliderFill = PR("SliderFill", new Vector4(32, 24, 32, 24));
        flow.sliderKnob = PR("SliderKnob");
        flow.iconSpeaker = PR("IconSpeaker");
        flow.iconSpeakerMute = PR("IconSpeakerMute");

        // Q08 pause map icons: load as-is (PPU256 preset metas)
        flow.checkpointLit = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/Checkpoint/CheckpointIconSmall_Lit.png");
        flow.checkpointDim = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Art}/Checkpoint/CheckpointIconSmall_Dim.png");
        flow.checkpointCurrent =
            AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/Checkpoint/CheckpointIconCurrent.png");

        // open font only: Noto Sans CJK Bold subset (OFL)
        flow.font = AssetDatabase.LoadAssetAtPath<Font>(
            "Assets/_Project/Fonts/NotoSansCJK-Bold-Subset.ttf");
        if (flow.font == null) Debug.LogError("[Slice] flow font missing");
    }

    // Touch layer art (HUD-TOUCH-ART-MANIFEST): enamel fan buttons
    // + floating joystick, normal/pressed pairs, no baked text.
    static void BuildTouchControls(TouchControls2D touch)
    {
        Sprite Load(string dir, string name)
        {
            string path = $"{Art}/{dir}/{name}.png";
            SetSpriteImport(path, 100f);
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
                Debug.LogError("[Slice] missing touch art " + path);
            return sp;
        }
        Sprite T(string n) => Load("HUDTouch", n);
        touch.btnAttack = T("BtnAttack");
        touch.btnAttackPressed = T("BtnAttack_Pressed");
        touch.btnJump = T("BtnJump");
        touch.btnJumpPressed = T("BtnJump_Pressed");
        touch.btnDodge = T("BtnDodge");
        touch.btnDodgePressed = T("BtnDodge_Pressed");
        touch.btnSwapLuo = T("BtnSwap_LuoXiang");
        touch.btnSwapLuoPressed = T("BtnSwap_LuoXiang_Pressed");
        touch.btnSwapXia = T("BtnSwap_XiaWeisong");
        touch.btnSwapXiaPressed = T("BtnSwap_XiaWeisong_Pressed");
        touch.btnWeapon = T("BtnWeapon");
        touch.btnWeaponPressed = T("BtnWeapon_Pressed");
        touch.btnPause = T("BtnPause");
        touch.btnPausePressed = T("BtnPause_Pressed");
        touch.joyBase = T("JoyBase");
        touch.joyKnob = T("JoyKnob");
        touch.joyKnobPressed = T("JoyKnob_Pressed");
        touch.cooldownRing = T("HudCooldownRing");
        touch.joyBaseActive = Load("TouchControls", "JoyBase_Active");
        // Q11 guide overlays + interact button (PPU100, no mips
        // via SetSpriteImport)
        touch.guideRing = Load("TouchControls", "GuideRing");
        touch.guidePulse = Load("TouchControls", "GuidePulse");
        touch.guideTap = Load("TouchControls", "GuideTap");
        touch.guideArrow = Load("TouchControls", "GuideArrow");
        touch.guideDrag = Load("TouchControls", "GuideDrag");
        touch.btnInteract = Load("TouchControls", "BtnInteract");
        touch.btnInteractPressed =
            Load("TouchControls", "BtnInteract_Pressed");
    }

    // Layered street backdrop (Art2D/Street), parallax back-to-front
    // 0.05 / 0.35 / 0.8 / 1 / 1 / 1.15. Sidewalk top edge = y 0.
    static Transform BuildStreetLayers()
    {
        const string Street = "Assets/_Project/Art2D/Street";
        foreach (var name in new[] { "sky_dusk", "far_skyline", "shops_row",
                     "shops_alley", "floor_sidewalk", "floor_road", "fg_brick" })
        {
            string path = $"{Street}/{name}.png";
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            if (imp.textureType != TextureImporterType.Sprite
                || imp.spritePixelsPerUnit != 100f)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 100f;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }
        }
        Sprite Load(string n)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>($"{Street}/{n}.png");
            if (s == null) Debug.LogError("[Slice] missing street sprite " + n);
            return s;
        }
        var root = new GameObject("StreetBackground").transform;
        Sprite Seam(string n)
        {
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Art}/AwningPlatforms/{n}.png");
            if (sp == null) Debug.LogError("[Slice] missing seam " + n);
            return sp;
        }
        Layer(root, "Sky", new[] { Load("sky_dusk") }, 0.05f, 14f, 6.8f, 1.55f, -120, Color.white);
        // seamless far skyline / sidewalk / road tiles (manifest)
        Layer(root, "FarSkyline", new[] { Seam("seam_far_skyline_tile") }, 0.35f, 11f, 3.0f, 3.35f, -110,
              new Color(0.82f, 0.88f, 1f));
        // shops backing band behind the photo shops: seams reveal
        // same-tone facade instead of sky (manifest option 2)
        Layer(root, "ShopsBand", new[] { Seam("seam_shops_band_tile") }, 0.8f, 9.47f, 4.55f, 2.275f, -105,
              Color.white);
        var shops = Layer(root, "Shops", new[] { Load("shops_row"), Load("shops_alley") }, 0.8f, 9.47f, 4.55f, 2.275f, -100,
              Color.white);
        // seam patch pillars on every shops tile join, alternating
        // utility pole / wall column (manifest positions)
        var pole = Seam("seam_patch_pole");
        var column = Seam("seam_patch_wall_column");
        for (int i = -3; i <= 3; i++)
        {
            bool usePole = (i & 1) == 0;
            var pillar = new GameObject(usePole ? "SeamPole" : "SeamColumn");
            pillar.transform.SetParent(shops, false);
            pillar.transform.position = new Vector3((i + 0.5f) * 9.47f, 0f, 0f);
            var psr = pillar.AddComponent<SpriteRenderer>();
            psr.sprite = usePole ? pole : column;
            psr.sortingOrder = usePole ? -90 : -95;
        }
        Layer(root, "Sidewalk", new[] { Seam("seam_sidewalk_tile") }, 1f, 2.88f, 0.46f, -0.23f, -40, Color.white);
        Layer(root, "Road", new[] { Seam("seam_road_tile") }, 1f, 2.88f, 0.78f, -0.85f, -30, Color.white);
        Layer(root, "BrickForeground", new[] { Load("fg_brick") }, 1.15f, 2.88f, 0.6f, -1.52f, 80, Color.white);
        return root;
    }

    static Transform Layer(Transform root, string name, Sprite[] sprites, float factor,
                      float tileW, float height, float centerY, int order, Color tint)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(0f, centerY, 0f);
        var px = go.AddComponent<ParallaxLayer2D>();
        px.factor = factor;
        px.tileWidth = tileW;
        px.wrapPeriod = tileW * sprites.Length;
        px.baseY = centerY;
        int half = Mathf.CeilToInt(8f / tileW) + 1;
        for (int i = -half; i <= half; i++)
        {
            var sprite = sprites[((i % sprites.Length) + sprites.Length) % sprites.Length];
            if (sprite == null) continue;
            var tile = new GameObject($"{name}_tile{i}");
            tile.transform.SetParent(go.transform, false);
            tile.transform.position = new Vector3(i * tileW, centerY, 0f);
            var sr = tile.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            sr.color = tint;
            var b = sprite.bounds.size;
            tile.transform.localScale = new Vector3(tileW * 1.01f / b.x, height / b.y, 1f); // 1% overlap hides hairline seams
        }
        return go.transform;
    }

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
        gsr.sprite = glow; gsr.sortingOrder = 65;
        var iconGo = new GameObject("Icon");
        iconGo.transform.SetParent(go.transform, false);
        var sr = iconGo.AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
        sr.sortingOrder = 70;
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

    public static void BuildLinuxPlayer()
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
            options = BuildOptions.None,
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
