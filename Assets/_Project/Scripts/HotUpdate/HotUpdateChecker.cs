using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace Luo2.HotUpdate
{
    /// Built-in hot update, GitHub Releases as the server.
    ///
    /// Boots itself (RuntimeInitializeOnLoadMethod) so no scene
    /// wiring is needed and every shipped build carries it.
    /// Flow: latest release -> hotupdate.json manifest -> if the
    /// content pack is newer, offer hotupdate.zip (download,
    /// SHA-256 verify, unzip, apply next launch). If the release
    /// tag is a newer app version, offer the APK instead, because
    /// code cannot be hot-updated. Any failure (offline, GitHub
    /// slow/blocked, private repo, timeout) is silent: the game
    /// always starts on built-in content.
    public class HotUpdateChecker : MonoBehaviour
    {
        public HotUpdateConfig config;

        /// (state, progress01, downloadMegabytes) for HUD listeners.
        public event Action<string, float, float> OnState;
        /// true = safe to enter the game (updated or local fallback).
        public event Action<bool> OnReady;

        [Serializable]
        class ReleaseAsset
        {
            public string name;
            public string browser_download_url;
            public long size;
        }

        [Serializable]
        class ReleaseInfo
        {
            public string tag_name;
            public string html_url;
            public ReleaseAsset[] assets;
        }

        [Serializable]
        class Manifest
        {
            public int contentVersion;
            public string minAppVersion;
            public string zipSha256;
            public long zipSize;
            public string notesEn;
            public string notesZh;
        }

        enum Prompt { None, Content, Apk, Done, Failed }
        Prompt _prompt = Prompt.None;
        Manifest _manifest;
        string _zipUrl;
        string _apkUrl;
        string _status = "";
        float _progress;
        bool _busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<HotUpdateChecker>() != null) return;
            var go = new GameObject("HotUpdateChecker");
            DontDestroyOnLoad(go);
            go.AddComponent<HotUpdateChecker>();
        }

        void Start()
        {
            if (config == null) config = HotUpdateConfig.CreateDefault();
            if (!config.checkOnStartup)
            {
                OnReady?.Invoke(true);
                return;
            }
            StartCoroutine(Check());
        }

        /// Direct URL first, then domestic mirror prefixes
        /// (config.downloadMirrorPrefixes). Mirrors only proxy
        /// github.com download URLs, so other hosts stay direct.
        string[] Candidates(string url)
        {
            if (string.IsNullOrEmpty(url)
                || !url.StartsWith("https://github.com/", StringComparison.Ordinal)
                || config.downloadMirrorPrefixes == null
                || config.downloadMirrorPrefixes.Length == 0)
                return new[] { url };
            var list = new System.Collections.Generic.List<string> { url };
            foreach (var prefix in config.downloadMirrorPrefixes)
                if (!string.IsNullOrEmpty(prefix)) list.Add(prefix + url);
            return list.ToArray();
        }

        string LatestAssetUrl(string assetName) =>
            $"https://github.com/{config.githubOwner}/{config.githubRepo}" +
            $"/releases/latest/download/{assetName}";

        /// GET the first candidate URL that succeeds; done(null) if
        /// every route fails (offline / blocked / repo not public).
        IEnumerator Fetch(string[] urls, int timeoutSeconds,
            Action<byte[]> done, Action<float> progress = null)
        {
            foreach (var url in urls)
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = timeoutSeconds;
                    req.SetRequestHeader("User-Agent", "Luo2-HotUpdate");
                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        progress?.Invoke(req.downloadProgress);
                        yield return null;
                    }
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        done(req.downloadHandler.data);
                        yield break;
                    }
                    Debug.Log("[HotUpdate] fetch failed " + url + ": " + req.error);
                }
            }
            done(null);
        }

        IEnumerator Check()
        {
            OnState?.Invoke("checking", 0f, 0f);
            int timeout = Mathf.CeilToInt(config.catalogTimeoutSeconds);

            // 1) Preferred: GitHub API (also finds the APK asset).
            ReleaseInfo release = null;
            byte[] releaseBytes = null;
            yield return Fetch(new[] { config.LatestReleaseApiUrl }, timeout,
                b => releaseBytes = b);
            if (releaseBytes != null)
            {
                try
                {
                    release = JsonUtility.FromJson<ReleaseInfo>(
                        System.Text.Encoding.UTF8.GetString(releaseBytes));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[HotUpdate] bad release json: " + e.Message);
                }
            }

            string manifestUrl = null;
            if (release != null && release.assets != null)
            {
                foreach (var a in release.assets)
                {
                    if (a.name == "hotupdate.json") manifestUrl = a.browser_download_url;
                    else if (a.name == "hotupdate.zip") _zipUrl = a.browser_download_url;
                    else if (a.name != null && a.name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                        _apkUrl = a.browser_download_url;
                }
                // Newer app version => code changed => full APK update.
                string tag = (release.tag_name ?? "").TrimStart('v', 'V');
                if (_apkUrl != null && IsNewerVersion(tag, Application.version))
                {
                    _prompt = Prompt.Apk;
                    _status = tag;
                    OnState?.Invoke("needs-new-binary", 1f, 0f);
                    OnReady?.Invoke(true);
                    yield break;
                }
            }
            else
            {
                // 2) Fallback (domestic networks where api.github.com
                // is unreachable): the well-known latest-download
                // URLs, retried through the mirror prefixes.
                manifestUrl = LatestAssetUrl("hotupdate.json");
                _zipUrl = LatestAssetUrl("hotupdate.zip");
            }

            if (manifestUrl == null || _zipUrl == null)
            {
                OnState?.Invoke("local-only", 1f, 0f);
                OnReady?.Invoke(true);
                yield break;
            }

            byte[] manifestBytes = null;
            yield return Fetch(Candidates(manifestUrl), timeout,
                b => manifestBytes = b);
            if (manifestBytes == null)
            {
                OnState?.Invoke("offline-local", 1f, 0f);
                OnReady?.Invoke(true);
                yield break;
            }
            try
            {
                _manifest = JsonUtility.FromJson<Manifest>(
                    System.Text.Encoding.UTF8.GetString(manifestBytes));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HotUpdate] bad manifest: " + e.Message);
            }

            int installed = Mathf.Max(config.builtInContentVersion,
                HotUpdateContent.InstalledContentVersion);
            if (_manifest != null && _manifest.contentVersion > installed
                && !IsNewerVersion(_manifest.minAppVersion, Application.version))
            {
                _prompt = Prompt.Content;
                OnState?.Invoke("ask-download", 0f, _manifest.zipSize / (1024f * 1024f));
            }
            else
            {
                OnState?.Invoke("ready", 1f, 0f);
            }
            OnReady?.Invoke(true);
        }

        IEnumerator DownloadAndApply()
        {
            _busy = true;
            _prompt = Prompt.None;
            OnState?.Invoke("downloading", 0f, _manifest.zipSize / (1024f * 1024f));
            byte[] zip = null;
            yield return Fetch(Candidates(_zipUrl), 120,
                b => zip = b,
                p =>
                {
                    _progress = p;
                    OnState?.Invoke("downloading", _progress,
                        _manifest.zipSize / (1024f * 1024f));
                });
            if (zip == null)
            {
                Fail("download failed on direct and mirror routes");
                yield break;
            }

            if (!string.IsNullOrEmpty(_manifest.zipSha256)
                && !string.Equals(Sha256Hex(zip), _manifest.zipSha256,
                    StringComparison.OrdinalIgnoreCase))
            {
                Fail("zip hash mismatch, pack discarded");
                yield break;
            }

            // Unzip to staging, then swap in, so a half-written pack
            // can never replace a working one.
            string staging = Path.Combine(HotUpdateContent.RootDir, "staging");
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
            catch (Exception e) { Fail(e.Message); yield break; }

            if (!ZipExtract.Extract(zip, staging, out string error))
            {
                Fail("unzip failed: " + error);
                yield break;
            }
            try
            {
                if (Directory.Exists(HotUpdateContent.ContentDir))
                    Directory.Delete(HotUpdateContent.ContentDir, true);
                Directory.Move(staging, HotUpdateContent.ContentDir);
            }
            catch (Exception e) { Fail(e.Message); yield break; }

            PlayerPrefs.SetInt(HotUpdateContent.VersionPlayerPrefsKey,
                _manifest.contentVersion);
            PlayerPrefs.Save();
            _busy = false;
            _prompt = Prompt.Done;
            OnState?.Invoke("ready", 1f, 0f);
            Debug.Log("[HotUpdate] content v" + _manifest.contentVersion + " applied");
        }

        void Fail(string message)
        {
            _busy = false;
            _prompt = Prompt.Failed;
            _status = message;
            Debug.LogWarning("[HotUpdate] " + message);
            OnState?.Invoke("failed", 1f, 0f);
        }

        static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(data);
                var sb = new System.Text.StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// True when a > b as dotted versions ("1.2.0" > "1.1.9").
        static bool IsNewerVersion(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return false;
            if (string.IsNullOrEmpty(b)) return true;
            return Version.TryParse(a, out var va)
                && Version.TryParse(b, out var vb) && va > vb;
        }

        // Minimal prompt: only on screen when an update exists.
        // English first (default language), Chinese second.
        void OnGUI()
        {
            if (_prompt == Prompt.None && !_busy) return;
            float w = Mathf.Min(560f, Screen.width - 32f);
            float h = 190f;
            var rect = new Rect((Screen.width - w) / 2f, Screen.height - h - 24f, w, h);
            GUI.Box(rect, GUIContent.none);
            GUILayout.BeginArea(new Rect(rect.x + 16, rect.y + 12, w - 32, h - 24));

            if (_busy)
            {
                GUILayout.Label("Downloading update… / 正在下载更新… "
                    + Mathf.RoundToInt(_progress * 100f) + "%");
            }
            else if (_prompt == Prompt.Content)
            {
                float mb = _manifest.zipSize / (1024f * 1024f);
                GUILayout.Label($"Update available ({mb:0.0} MB). "
                    + "It applies on next launch.\n"
                    + $"有新内容（{mb:0.0} MB），下载后下次启动生效。");
                if (!string.IsNullOrEmpty(_manifest.notesEn))
                    GUILayout.Label(_manifest.notesEn);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Download / 下载", GUILayout.Height(44)))
                    StartCoroutine(DownloadAndApply());
                if (GUILayout.Button("Later / 以后再说", GUILayout.Height(44)))
                    _prompt = Prompt.None;
                GUILayout.EndHorizontal();
            }
            else if (_prompt == Prompt.Apk)
            {
                GUILayout.Label($"New version {_status} is available.\n"
                    + $"有新版本 {_status}，需要下载安装包更新。");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Download APK / 下载安装包", GUILayout.Height(44)))
                {
                    // Prefer a mirror route: direct github.com is
                    // the slow/blocked path for domestic players.
                    var apkCandidates = Candidates(_apkUrl);
                    Application.OpenURL(apkCandidates.Length > 1
                        ? apkCandidates[1]
                        : _apkUrl ?? config.LatestReleasePageUrl);
                    _prompt = Prompt.None;
                }
                if (GUILayout.Button("Later / 以后再说", GUILayout.Height(44)))
                    _prompt = Prompt.None;
                GUILayout.EndHorizontal();
            }
            else if (_prompt == Prompt.Done)
            {
                GUILayout.Label("Update downloaded. Restart the game to apply it.\n"
                    + "更新已下载，重启游戏后生效。");
                if (GUILayout.Button("OK", GUILayout.Height(44)))
                    _prompt = Prompt.None;
            }
            else if (_prompt == Prompt.Failed)
            {
                GUILayout.Label("Update failed, playing built-in content.\n"
                    + "更新失败，继续使用内置内容。");
                if (GUILayout.Button("OK", GUILayout.Height(44)))
                    _prompt = Prompt.None;
            }
            GUILayout.EndArea();
        }
    }
}
