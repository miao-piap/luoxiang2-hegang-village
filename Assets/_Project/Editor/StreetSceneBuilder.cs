using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.U2D.Animation;
using Luo2.Gameplay2D;

namespace Luo2.EditorTools
{
    /// Applies the layered anime street (sky / far skyline / shopfronts /
    /// sidewalk floor / road / brick foreground) to Luo2_2D, with
    /// parallax factors back-to-front 0.05 / 0.35 / 0.8 / 1 / 1 / 1.15.
    /// Heroes stand on the sidewalk top edge (y=0, ground collider top).
    /// No floating text: removes the old help-text HUD and the flat
    /// stretched-sprite ground visual.
    public static class StreetSceneBuilder
    {
        const string Art = "Assets/_Project/Art2D/Street";
        const string ScenePath = "Assets/_Project/Scenes/Luo2_2D.unity";

        static Sprite Load(string name)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>($"{Art}/{name}.png");
            if (s == null) Debug.LogError($"[Street] missing sprite {name}");
            return s;
        }

        static void Layer(Transform root, string name, Sprite[] sprites, float factor,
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
                tile.transform.localScale = new Vector3(tileW / b.x, height / b.y, 1f);
            }
        }

        public static void Apply()
        {
            AssetDatabase.Refresh();
            foreach (var name in new[] { "sky_dusk", "far_skyline", "shops_row", "shops_alley",
                                         "floor_sidewalk", "floor_road", "fg_brick" })
            {
                string path = $"{Art}/{name}.png";
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                if (imp.textureType != TextureImporterType.Sprite || imp.spritePixelsPerUnit != 100f)
                {
                    imp.textureType = TextureImporterType.Sprite;
                    imp.spriteImportMode = SpriteImportMode.Single;
                    imp.spritePixelsPerUnit = 100f;
                    imp.wrapMode = TextureWrapMode.Repeat;
                    imp.mipmapEnabled = false;
                    imp.SaveAndReimport();
                }
            }
            var scene = EditorSceneManager.OpenScene(ScenePath);

            foreach (var n in new[] { "Background", "StreetBackground", "HUD" })
            {
                var old = GameObject.Find(n);
                if (old != null) Object.DestroyImmediate(old);
            }
            var ground = GameObject.Find("Ground");
            if (ground != null)
            {
                var sr = ground.GetComponent<SpriteRenderer>();
                if (sr != null) Object.DestroyImmediate(sr);   // collider stays, floor art replaces visual
            }

            var root = new GameObject("StreetBackground").transform;
            Layer(root, "Sky", new[] { Load("sky_dusk") }, 0.05f, 14f, 6.8f, 1.55f, -120, Color.white);
            Layer(root, "FarSkyline", new[] { Load("far_skyline") }, 0.35f, 11f, 3.0f, 3.35f, -110,
                  new Color(0.82f, 0.88f, 1f));
            Layer(root, "Shops", new[] { Load("shops_row"), Load("shops_alley") }, 0.8f, 9.47f, 4.0f, 2.0f, -100,
                  Color.white);
            Layer(root, "Sidewalk", new[] { Load("floor_sidewalk") }, 1f, 2.88f, 0.46f, -0.23f, -40, Color.white);
            Layer(root, "Road", new[] { Load("floor_road") }, 1f, 2.88f, 0.78f, -0.85f, -30, Color.white);
            Layer(root, "BrickForeground", new[] { Load("fg_brick") }, 1.15f, 2.88f, 0.6f, -1.52f, 80, Color.white);

            var cam = Camera.main;
            if (cam != null)
            {
                cam.orthographicSize = 3.1f;
                cam.backgroundColor = new Color(0.16f, 0.2f, 0.32f);
                var p = cam.transform.position;
                cam.transform.position = new Vector3(p.x, 1.55f, -10f);
                var follow = cam.GetComponent<MonoBehaviour>();
                foreach (var mb in cam.GetComponents<MonoBehaviour>())
                {
                    var f = mb.GetType().GetField("height");
                    if (f != null && f.FieldType == typeof(float)) f.SetValue(mb, 1.55f);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Street] applied layered street to " + ScenePath);
        }

        public static void Screenshot()
        {
            Apply();
            var cam = Camera.main;
            cam.transform.position = new Vector3(1.4f, 1.55f, -10f);
            // settle parallax strips for this camera x (edit mode: no LateUpdate)
            foreach (var px in Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsSortMode.None))
            {
                float cx = cam.transform.position.x;
                float x = cx - Mathf.Repeat(cx * px.factor, px.wrapPeriod);
                px.transform.position = new Vector3(x, px.baseY, 0f);
                foreach (Transform tile in px.transform)
                {
                    var p = tile.position;
                    tile.position = new Vector3(p.x, px.baseY, 0f);
                }
            }
            foreach (var skin in Object.FindObjectsByType<SpriteSkin>(FindObjectsSortMode.None))
                skin.OnPreviewUpdate();
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            string outDir = Path.Combine(System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.UserProfile),
                "workspace/your_files/luoxiang2-unity3d/shots");
            Directory.CreateDirectory(outDir);
            File.WriteAllBytes(Path.Combine(outDir, "street_bg.png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            Debug.Log("[Street] screenshot street_bg.png");
        }
    }
}
