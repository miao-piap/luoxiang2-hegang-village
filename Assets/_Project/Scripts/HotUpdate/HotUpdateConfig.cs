using UnityEngine;

namespace Luo2.HotUpdate
{
    /// Hot-update settings. The remote load path is baked into the
    /// shipped build's Addressables catalog and CANNOT change after
    /// release, so it is version-gated (v1) from day one: a future
    /// binary with incompatible code points at v2 instead of
    /// corrupting v1 clients. See Docs/HOT-UPDATE-GITHUB.md.
    [CreateAssetMenu(menuName = "Luo2/Hot Update Config", fileName = "HotUpdateConfig")]
    public class HotUpdateConfig : ScriptableObject
    {
        [Header("GitHub hosting (fill in before first release build)")]
        [Tooltip("Public repo that will host ServerData/. Must be public: " +
                 "raw/Pages URLs of a private repo need a token, and a " +
                 "token must never ship inside the game.")]
        public string githubOwner = "miao-piap";
        public string githubRepo = "luoxiang2-content"; // TODO: confirm name at upload time
        [Tooltip("Branch served by raw.githubusercontent.com / GitHub Pages.")]
        public string branch = "main";
        [Tooltip("Content generation. Bump only with a new binary release.")]
        public string contentVersion = "v1";

        [Header("Behaviour")]
        [Tooltip("Check on startup, but never block entering the game: " +
                 "chapter 1 is fully local and playable offline.")]
        public bool checkOnStartup = true;
        [Tooltip("Seconds to wait for the catalog before giving up and " +
                 "playing the local version (GitHub can be slow).")]
        public float catalogTimeoutSeconds = 8f;
        [Tooltip("Ask before downloading more than this many MB " +
                 "(icon prompt in HUD, no floating text).")]
        public float askAboveMegabytes = 20f;

        /// e.g. https://raw.githubusercontent.com/miao-piap/luoxiang2-content/main/ServerData/v1
        /// Addressables appends /[BuildTarget] via the profile's
        /// RemoteLoadPath; keep the two in sync (see doc).
        public string RemoteBaseUrl =>
            $"https://raw.githubusercontent.com/{githubOwner}/{githubRepo}/{branch}/ServerData/{contentVersion}";

        /// Small version manifest checked before the catalog, so a
        /// too-old binary can be told to reinstall instead of
        /// downloading content it cannot load.
        public string VersionManifestUrl => RemoteBaseUrl + "/version.json";
    }
}
