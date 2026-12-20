using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
#if LUO2_ADDRESSABLES
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif

namespace Luo2.HotUpdate
{
    /// Startup hot-update check.
    ///
    /// Compiles today as a no-op (Addressables package not installed
    /// yet, first version ships fully local). When the package is
    /// added, define LUO2_ADDRESSABLES in Player Settings and this
    /// becomes the real flow:
    ///   version.json -> CheckForCatalogUpdates -> UpdateCatalogs
    ///   -> GetDownloadSizeAsync -> (ask if big) -> download.
    /// Any failure (offline, GitHub slow/blocked, timeout) falls
    /// back to the local build silently: the game must always start.
    public class HotUpdateChecker : MonoBehaviour
    {
        public HotUpdateConfig config;

        /// (state, progress01, downloadMegabytes) for the icon HUD.
        public event Action<string, float, float> OnState;
        /// true = safe to enter the game (updated or local fallback).
        public event Action<bool> OnReady;

        [Serializable]
        class VersionManifest
        {
            public string contentVersion;
            public string minAppVersion;
            public string notes;
        }

        void Start()
        {
            if (config == null || !config.checkOnStartup)
            {
                OnReady?.Invoke(true);
                return;
            }
            StartCoroutine(Check());
        }

        IEnumerator Check()
        {
            OnState?.Invoke("checking", 0f, 0f);

            // 1) Version manifest (plain HTTPS, works without the package).
            using (var req = UnityWebRequest.Get(config.VersionManifestUrl))
            {
                req.timeout = Mathf.CeilToInt(config.catalogTimeoutSeconds);
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    // Offline / GitHub unreachable: play local version.
                    OnState?.Invoke("offline-local", 1f, 0f);
                    OnReady?.Invoke(true);
                    yield break;
                }
                var manifest = JsonUtility.FromJson<VersionManifest>(req.downloadHandler.text);
                if (manifest != null && IsOlder(Application.version, manifest.minAppVersion))
                {
                    // Content needs a newer binary; do not download it.
                    OnState?.Invoke("needs-new-binary", 1f, 0f);
                    OnReady?.Invoke(true); // old content still playable
                    yield break;
                }
            }

#if LUO2_ADDRESSABLES
            // 2) Catalog update.
            var init = Addressables.InitializeAsync();
            yield return init;
            var check = Addressables.CheckForCatalogUpdates(false);
            yield return check;
            if (check.Status == AsyncOperationStatus.Succeeded && check.Result.Count > 0)
            {
                var update = Addressables.UpdateCatalogs(check.Result, false);
                yield return update;
                Addressables.Release(update);
            }
            Addressables.Release(check);

            // 3) Size first, ask before big downloads, then fetch the
            //    labels the menu needs. Chapter bundles download on
            //    demand when the player enters that chapter.
            var size = Addressables.GetDownloadSizeAsync("preload");
            yield return size;
            float mb = size.Result / (1024f * 1024f);
            Addressables.Release(size);
            if (mb > 0.01f)
            {
                OnState?.Invoke(mb > config.askAboveMegabytes ? "ask-download" : "downloading", 0f, mb);
                // TODO(HUD): if "ask-download", wait for the player's
                // tap on the download icon before continuing here.
                var dl = Addressables.DownloadDependenciesAsync("preload", false);
                while (!dl.IsDone)
                {
                    OnState?.Invoke("downloading", dl.PercentComplete, mb);
                    yield return null;
                }
                Addressables.Release(dl);
            }
            OnState?.Invoke("ready", 1f, 0f);
#else
            OnState?.Invoke("local-only", 1f, 0f);
#endif
            OnReady?.Invoke(true);
        }

        static bool IsOlder(string current, string minimum)
        {
            if (string.IsNullOrEmpty(minimum)) return false;
            return Version.TryParse(current, out var c)
                && Version.TryParse(minimum, out var m)
                && c < m;
        }
    }
}
