using UnityEngine;

namespace Luo2.HotUpdate
{
    /// Built-in hot-update settings (GitHub Releases as the server).
    ///
    /// How it works, end to end:
    ///   1. On startup HotUpdateChecker asks GitHub for the latest
    ///      release of <see cref="githubRepo"/>.
    ///   2. The release carries three assets:
    ///        hotupdate.json  - manifest (content version, zip hash)
    ///        hotupdate.zip   - content pack (text / images / audio)
    ///        *.apk           - full install package for code changes
    ///   3. If the manifest's contentVersion is newer than the one
    ///      stored on the device, the player is offered the zip.
    ///      It is downloaded, SHA-256 verified, unzipped into
    ///      persistentDataPath/hotupdate/content/ and read through
    ///      HotUpdateContent from the next launch on.
    ///   4. If the release tag is a newer app version, the player is
    ///      offered the APK download instead (code cannot hot-update).
    ///
    /// IMPORTANT: the repository must be PUBLIC. Release assets of a
    /// private repo need an auth token, and a token must never ship
    /// inside the game. Any failure (offline, GitHub unreachable,
    /// timeout) silently falls back to the built-in content: the
    /// game always starts. See Docs/HOT-UPDATE-GITHUB.md.
    [CreateAssetMenu(menuName = "Luo2/Hot Update Config", fileName = "HotUpdateConfig")]
    public class HotUpdateConfig : ScriptableObject
    {
        [Header("GitHub hosting (baked into the shipped build)")]
        [Tooltip("Repository owner. Changing this after release " +
                 "strands already-installed copies on the old repo.")]
        public string githubOwner = "miao-piap";
        [Tooltip("Public repository whose Releases host hotupdate.json, " +
                 "hotupdate.zip and the APK.")]
        public string githubRepo = "luoxiang2-hegang-village";

        [Header("Behaviour")]
        [Tooltip("Check on startup, but never block entering the game.")]
        public bool checkOnStartup = true;
        [Tooltip("Seconds to wait for GitHub before giving up and " +
                 "playing the built-in content (GitHub can be slow).")]
        public float catalogTimeoutSeconds = 8f;
        [Tooltip("Content version baked into this build. A downloaded " +
                 "pack only replaces it when strictly newer.")]
        public int builtInContentVersion = 1;

        [Header("Domestic download mirrors (fallback)")]
        [Tooltip("GitHub is slow or unreachable for many domestic " +
                 "players, so downloads retry through these mirror " +
                 "prefixes (mirror prefix + original github.com URL). " +
                 "Note: Tsinghua TUNA (mirrors.tuna.tsinghua.edu.cn) " +
                 "mirrors Linux/PyPI/npm packages, not arbitrary " +
                 "GitHub releases, so it cannot serve this repo; " +
                 "these GitHub download mirrors can. Add/remove " +
                 "prefixes here without touching checker code.")]
        public string[] downloadMirrorPrefixes =
        {
            "https://ghfast.top/",
            "https://github.moeyy.xyz/",
        };

        /// GitHub API endpoint for the newest release.
        public string LatestReleaseApiUrl =>
            $"https://api.github.com/repos/{githubOwner}/{githubRepo}/releases/latest";

        /// Human page for the newest release (APK download fallback).
        public string LatestReleasePageUrl =>
            $"https://github.com/{githubOwner}/{githubRepo}/releases/latest";

        /// Shared default so the checker works with no scene wiring:
        /// no config asset has to exist in the scene or Resources.
        public static HotUpdateConfig CreateDefault()
        {
            var cfg = CreateInstance<HotUpdateConfig>();
            cfg.hideFlags = HideFlags.HideAndDontSave;
            return cfg;
        }
    }
}
