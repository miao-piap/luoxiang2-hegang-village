using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Luo2.Gameplay2D;
using Luo2.Rig2D;

/// Builds prefabs for the 25 catalog enemies that have no prefab yet,
/// generically from Art2D/Layered/<Id>/rig.json (10-part street rigs
/// and 19-23-part village rigs). One builder for the whole roster:
/// stats/kind/controller come from the tables below, never per-enemy
/// code. Existing 7 prefabs are untouched.
///   -executeMethod EnemyRosterBuilder.BuildAll
public static class EnemyRosterBuilder
{
    const string Layered = "Assets/_Project/Art2D/Layered";
    const string PrefabDir = "Assets/_Project/Prefabs/Rig2D";
    const string AnimDir = "Assets/_Project/Animations/Rig2D";
    const float PPU = 256f;

    // Movement/defence archetype + animator controller per enemy.
    // Attack behaviour itself is catalog-driven (EnemyMechanic2D).
    static readonly Dictionary<string, (VillagerKind, string)> Archetype =
        new Dictionary<string, (VillagerKind, string)>
    {
        // ch1 street
        { "ConvenienceClerk", (VillagerKind.Guard, "Villager_Guard") },
        { "TrafficAssistant", (VillagerKind.Guard, "Villager_Guard") },
        { "FitnessCoach",     (VillagerKind.Dancer, "Villager_Dancer") },
        { "NightMarketVendor",(VillagerKind.Cleaner, "Villager_Cleaner") },
        { "PropertyManager",  (VillagerKind.Guard, "Villager_Guard") },
        { "Repairman",        (VillagerKind.Cleaner, "Villager_Cleaner") },
        // ch2 alley/rooftop
        { "Electrician",      (VillagerKind.Cleaner, "Villager_Cleaner") },
        { "RooftopPouncer",   (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "BbqVendor",        (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "ParcelThrower",    (VillagerKind.Delivery, "Villager_Delivery") },
        { "AcRepairTech",     (VillagerKind.Cleaner, "Villager_Cleaner") },
        { "PigeonFeeder",     (VillagerKind.Dancer, "Villager_Dancer") },
        // ch3 village
        { "JarThrower",       (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "PotLidBlocker",    (VillagerKind.Guard, "Villager_LanternPatrol") },
        { "StoveCook",        (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "GrainSackBrute",   (VillagerKind.HoeFarmer, "Villager_Guard") },
        { "BambooCutter",     (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "WellKeeper",       (VillagerKind.LanternPatrol, "Villager_LanternPatrol") },
        { "PaperEffigyMaker", (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "BellRingerAcolyte",(VillagerKind.LanternPatrol, "Villager_LanternPatrol") },
        { "FirecrackerKid",   (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        // final elites
        { "BellGuardian",     (VillagerKind.Guard, "Villager_Guard") },
        { "VillageChief",     (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
        { "TwinLanternSister",(VillagerKind.LanternPatrol, "Villager_LanternPatrol") },
        { "TabletKeeper",     (VillagerKind.LanternPatrol, "Villager_LanternPatrol") },
        // final-wave villager version (boss prefab has no Npc2D)
        { "HeShangSheng",     (VillagerKind.HoeFarmer, "Villager_HoeFarmer") },
    };

    // Expression/overlay parts are not bones.
    static readonly HashSet<string> NonBone = new HashSet<string>
    {
        "headControlled", "headWarn", "headHurt", "headDown",
        "headAwake", "headSmug", "markBellRune", "weapon",
        "contact_shadow",
    };

    struct Part
    {
        public string name, parent;
        public Vector2 pivot;
        public int[] bbox;
        public int order;
    }

    public static void BuildAll()
    {
        Directory.CreateDirectory(PrefabDir);
        if (!EnemyCatalog2D.Validate(out string err))
            throw new Exception("[Roster] catalog invalid: " + err);
        int built = 0;
        foreach (var def in EnemyCatalog2D.All)
        {
            if (!def.IsNew && def.Id != "HeShangSheng") continue;
            ImportTextures(def.Id);
            BuildCharacter(def);
            built++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Roster] BUILD DONE {built} prefabs");
    }

    static void ImportTextures(string id)
    {
        foreach (var path in Directory.GetFiles($"{Layered}/{id}", "*.png"))
        {
            var imp = AssetImporter.GetAtPath(path.Replace('\\', '/'))
                      as TextureImporter;
            if (imp == null) continue;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = PPU;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            imp.mipMapsPreserveCoverage = true;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        AssetDatabase.Refresh();
    }

    static Dictionary<string, Part> ReadRig(string id)
    {
        string json = File.ReadAllText($"{Layered}/{id}/rig.json");
        var parts = new Dictionary<string, Part>();
        var rx = new Regex(
            "\"(\\w+)\"\\s*:\\s*\\{\\s*\"file\"[^}]*" +
            "\"pivot\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+)\\s*\\][^}]*" +
            "\"bbox\"\\s*:\\s*\\[\\s*(\\d+),\\s*(\\d+),\\s*(\\d+),\\s*(\\d+)\\s*\\][^}]*" +
            "\"order\"\\s*:\\s*(\\d+)[^}]*" +
            "\"parent\"\\s*:\\s*\"(\\w+)\"");
        foreach (Match m in rx.Matches(json))
        {
            var p = new Part
            {
                name = m.Groups[1].Value,
                pivot = new Vector2(int.Parse(m.Groups[2].Value),
                                    int.Parse(m.Groups[3].Value)),
                bbox = new[]
                {
                    int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value),
                    int.Parse(m.Groups[6].Value), int.Parse(m.Groups[7].Value),
                },
                order = int.Parse(m.Groups[8].Value),
                parent = m.Groups[9].Value,
            };
            parts[p.name] = p;
        }
        if (!parts.ContainsKey("torso") || !parts.ContainsKey("weapon"))
            throw new Exception($"[Roster] rig parse incomplete {id}: " +
                                string.Join(",", parts.Keys));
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

    static void BuildCharacter(EnemyDef def)
    {
        string id = def.Id;
        var parts = ReadRig(id);
        bool villageRig = parts.ContainsKey("shoeNear");
        var (kind, ctrlName) = Archetype[id];

        var root = new GameObject(id + "2D");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var hips = new GameObject("hips");
        hips.transform.SetParent(visual.transform, false);
        hips.transform.localPosition = ImgToWorld(parts["torso"].pivot);
        var bones = new Dictionary<string, Transform>
            { { "hips", hips.transform } };
        SpriteRenderer headSr = null;

        // parents before children: sort by hierarchy depth
        var names = new List<string>();
        foreach (var n in parts.Keys)
            if (!NonBone.Contains(n)) names.Add(n);
        names.Sort((a, b) => Depth(parts, a).CompareTo(Depth(parts, b)));

        foreach (var name in names)
        {
            var part = parts[name];
            Transform bone;
            if (name == "torso" && !villageRig)
            {
                bone = hips.transform;   // street rig: torso on hips
            }
            else
            {
                string parentName = ParentOf(parts, name, villageRig);
                var go = new GameObject(name);
                go.transform.SetParent(bones[parentName], false);
                go.transform.localPosition = ImgToWorld(part.pivot)
                    - WorldOf(bones[parentName], visual.transform);
                bone = go.transform;
            }
            bones[name] = bone;

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Layered}/{id}/{name}.png");
            if (sprite == null)
                throw new Exception($"[Roster] missing sprite {id}/{name}");
            var sgo = new GameObject(name + "_sprite");
            sgo.transform.SetParent(bone, false);
            var center = new Vector2((part.bbox[0] + part.bbox[2]) / 2f,
                                     (part.bbox[1] + part.bbox[3]) / 2f);
            sgo.transform.localPosition = new Vector3(
                (center.x - part.pivot.x) / PPU,
                -(center.y - part.pivot.y) / PPU, 0f);
            var sr = sgo.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = part.order;
            if (name.Contains("Far"))
                sr.color = new Color(0.82f, 0.85f, 0.92f);
            if (name == "head") headSr = sr;
        }

        // contact shadow under feet (sample pipeline output)
        var shadow = AssetDatabase.LoadAssetAtPath<Sprite>(
            $"{Layered}/{id}/contact_shadow.png");
        if (shadow != null)
        {
            var sgo = new GameObject("contactShadow");
            sgo.transform.SetParent(root.transform, false);
            sgo.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            var sr = sgo.AddComponent<SpriteRenderer>();
            sr.sprite = shadow;
            sr.sortingOrder = 4;
        }

        // bell-rune overlay on the head bone
        SpriteRenderer runeSr = null;
        if (parts.TryGetValue("markBellRune", out var runePart))
        {
            var c = new Vector2((runePart.bbox[0] + runePart.bbox[2]) / 2f,
                                (runePart.bbox[1] + runePart.bbox[3]) / 2f);
            var go = new GameObject("markBellRune");
            go.transform.SetParent(bones["head"], false);
            go.transform.localPosition = ImgToWorld(c)
                - WorldOf(bones["head"], visual.transform);
            go.transform.localScale = Vector3.one * 0.42f;
            runeSr = go.AddComponent<SpriteRenderer>();
            runeSr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Layered}/{id}/markBellRune.png");
            runeSr.sortingOrder = 45;
        }

        // weapon separate on the hand socket; hand (53) covers grip
        string handBone = villageRig ? "handNear" : "armNearFore";
        var hand = new GameObject("handSocket");
        hand.transform.SetParent(bones[handBone], false);
        hand.transform.localPosition = ImgToWorld(parts["weapon"].pivot)
            - WorldOf(bones[handBone], visual.transform);
        var socket = hand.AddComponent<WeaponSocket2D>();
        socket.sortingOrder = villageRig ? 52 : 60;
        var wp = parts["weapon"];
        var wc = new Vector2((wp.bbox[0] + wp.bbox[2]) / 2f,
                             (wp.bbox[1] + wp.bbox[3]) / 2f);
        var woffset = new Vector3((wc.x - wp.pivot.x) / PPU,
                                  -(wc.y - wp.pivot.y) / PPU, 0f);
        socket.weapons.Add(new WeaponSocket2D.WeaponEntry
        {
            id = def.Mechanic, displayName = def.NameEn,
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                $"{Layered}/{id}/weapon.png"),
            localOffset = woffset, damage = 0f, range = def.Range,
            unlocked = true,
        });
        socket.currentIndex = 0;
        var wsr = hand.AddComponent<SpriteRenderer>();
        wsr.sprite = socket.weapons[0].sprite;
        wsr.sortingOrder = socket.sortingOrder;
        socket.gripLocalPosition = hand.transform.localPosition;
        hand.transform.localPosition += woffset;

        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController =
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                $"{AnimDir}/{ctrlName}.controller");
        if (animator.runtimeAnimatorController == null)
            throw new Exception("[Roster] missing controller " + ctrlName);
        var rb = root.AddComponent<Rigidbody2D>();
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var col = root.AddComponent<CapsuleCollider2D>();
        col.size = new Vector2(0.55f, 1.75f);
        col.offset = new Vector2(0f, 0.875f);

        var npc = root.AddComponent<Npc2D>();
        npc.kind = kind;
        npc.enemyId = id;
        npc.animator = animator;
        npc.visual = visual.transform;
        npc.hp = npc.maxHp = def.Hp;
        npc.poiseMax = def.Poise;
        npc.speed = def.Speed;
        npc.headRenderer = headSr;
        npc.headControlled = LoadOpt(id, "headControlled");
        npc.headWarn = LoadOpt(id, "headWarn");
        npc.headHurt = LoadOpt(id, "headHurt");
        npc.headAwake = LoadOpt(id, "headAwake");
        npc.runeRenderer = runeSr;
        npc.weaponDropSprite = socket.weapons[0].sprite;
        root.transform.localScale = Vector3.one * def.Scale;

        string path = $"{PrefabDir}/{(id == "HeShangSheng" ? "HeShangShengFinal" : id)}2D.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log($"[Roster] prefab {path} ch{def.Chapter} {def.Mechanic}");
    }

    static Sprite LoadOpt(string id, string name) =>
        AssetDatabase.LoadAssetAtPath<Sprite>($"{Layered}/{id}/{name}.png");

    static string ParentOf(Dictionary<string, Part> parts, string name,
                           bool villageRig)
    {
        if (!villageRig)
        {
            // street clips animate Visual/hips/<part> directly
            return name switch
            {
                "armNearFore" => "armNearUpper",
                "legNearShin" => "legNearThigh",
                "legFarShin" => "legFarThigh",
                _ => "hips",
            };
        }
        string p = parts[name].parent;
        return p == "hand" ? "handNear" : p;
    }

    static int Depth(Dictionary<string, Part> parts, string name)
    {
        int d = 0;
        string cur = name;
        while (parts.TryGetValue(cur, out var p) && p.parent != "hips"
               && p.parent != cur && d < 8)
        {
            cur = p.parent;
            d++;
        }
        return d;
    }
}
