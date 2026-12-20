using System.IO;
using UnityEngine;

namespace Luo2.HotUpdate
{
    /// Read side of the hot-update pack.
    ///
    /// Files from hotupdate.zip land in
    ///   Application.persistentDataPath/hotupdate/content/<path>
    /// and game code reads them through here, falling back to the
    /// built-in asset when no override exists, e.g.:
    ///
    ///   var sprite = HotUpdateContent.TryLoadSprite("ui/menu_logo.png")
    ///                ?? builtInLogo;
    ///   var text   = HotUpdateContent.TryReadText("config/balance.json");
    ///
    /// Only data can be hot-updated this way (text, images, audio).
    /// New code or new prefabs/scenes need a new APK; the checker
    /// offers that download when the release tag is newer.
    public static class HotUpdateContent
    {
        public const string VersionPlayerPrefsKey = "luo2_hot_content_version";

        public static string RootDir =>
            Path.Combine(Application.persistentDataPath, "hotupdate");
        public static string ContentDir => Path.Combine(RootDir, "content");

        /// Content version currently on the device (0 = none downloaded).
        public static int InstalledContentVersion =>
            PlayerPrefs.GetInt(VersionPlayerPrefsKey, 0);

        /// Resolve a pack-relative path, rejecting anything that
        /// tries to escape the content folder.
        public static bool TryResolve(string relativePath, out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrEmpty(relativePath)) return false;
            string root = Path.GetFullPath(ContentDir);
            string full = Path.GetFullPath(Path.Combine(root, relativePath));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar,
                    System.StringComparison.Ordinal))
                return false;
            fullPath = full;
            return true;
        }

        public static bool Exists(string relativePath) =>
            TryResolve(relativePath, out var full) && File.Exists(full);

        public static string TryReadText(string relativePath)
        {
            if (!Exists(relativePath)) return null;
            TryResolve(relativePath, out var full);
            try { return File.ReadAllText(full); }
            catch (System.Exception e)
            {
                Debug.LogWarning("[HotUpdate] read failed " + relativePath + ": " + e.Message);
                return null;
            }
        }

        public static byte[] TryReadBytes(string relativePath)
        {
            if (!Exists(relativePath)) return null;
            TryResolve(relativePath, out var full);
            try { return File.ReadAllBytes(full); }
            catch (System.Exception e)
            {
                Debug.LogWarning("[HotUpdate] read failed " + relativePath + ": " + e.Message);
                return null;
            }
        }

        /// Load a PNG/JPG from the pack as a Sprite (null if absent).
        public static Sprite TryLoadSprite(string relativePath, float pixelsPerUnit = 100f)
        {
            var bytes = TryReadBytes(relativePath);
            if (bytes == null) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes))
            {
                Object.Destroy(tex);
                Debug.LogWarning("[HotUpdate] bad image " + relativePath);
                return null;
            }
            tex.name = "hotupdate:" + relativePath;
            return Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f), pixelsPerUnit);
        }
    }
}
