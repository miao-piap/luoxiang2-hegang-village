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
    public partial class HotUpdateChecker : MonoBehaviour
    {
        public HotUpdateConfig config;

        public static HotUpdateChecker Instance { get; private set; }
        /// Last emitted state ("checking", "ready", "ask-download",
        /// "needs-new-binary", "downloading", "offline-local",
        /// "local-only", "failed"); menu UI renders it bilingually.
        public string State { get; private set; } = "";
        public float Progress => _progress;
        public bool Busy => _busy;
        public bool HasUpdate =>
            _prompt == Prompt.Content || _prompt == Prompt.Apk;
        public string LatestVersion => _status;
        public string AnnouncementEn =>
            _manifest != null && !string.IsNullOrEmpty(_manifest.notesEn)
                ? _manifest.notesEn : _releaseBody;
        public string AnnouncementZh =>
            _manifest != null && !string.IsNullOrEmpty(_manifest.notesZh)
                ? _manifest.notesZh : _releaseBody;

        void Emit(string state, float progress, float mb)
        {
            State = state;
            OnState?.Invoke(state, progress, mb);
        }

        /// Menu UPDATE button: re-check on demand (also fetches
        /// the announcement notes). Safe to call repeatedly.
        public void CheckNow()
        {
            if (_busy || State == "checking") return;
            if (config == null) config = HotUpdateConfig.CreateDefault();
            if (_prompt != Prompt.Done) _prompt = Prompt.None;
            StartCoroutine(Check());
        }

        /// Menu DOWNLOAD button: content pack in-game, APK via
        /// browser (mirror route preferred for domestic players).
        public void ApplyUpdate()
        {
            if (_busy) return;
            if (_prompt == Prompt.Content && _manifest != null)
                StartCoroutine(DownloadAndApply());
            else if (_prompt == Prompt.Apk)
            {
                var c = Candidates(_apkUrl);
                Application.OpenURL(c.Length > 1 ? c[1]
                    : _apkUrl ?? config.LatestReleasePageUrl);
                _prompt = Prompt.None;
            }
        }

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
            public string body;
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
        string _releaseBody = "";
        float _progress;
        bool _busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<HotUpdateChecker>() != null) return;
            var go = new GameObject("HotUpdateChecker");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<HotUpdateChecker>();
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
            Emit("checking", 0f, 0f);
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

            if (release != null && !string.IsNullOrEmpty(release.body))
                _releaseBody = release.body.Trim();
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
                    Emit("needs-new-binary", 1f, 0f);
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
                Emit("local-only", 1f, 0f);
                OnReady?.Invoke(true);
                yield break;
            }

            byte[] manifestBytes = null;
            yield return Fetch(Candidates(manifestUrl), timeout,
                b => manifestBytes = b);
            if (manifestBytes == null)
            {
                Emit("offline-local", 1f, 0f);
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
                Emit("ask-download", 0f, _manifest.zipSize / (1024f * 1024f));
            }
            else
            {
                Emit("ready", 1f, 0f);
            }
            OnReady?.Invoke(true);
        }

        IEnumerator DownloadAndApply()
        {
            _busy = true;
            _prompt = Prompt.None;
            Emit("downloading", 0f, _manifest.zipSize / (1024f * 1024f));
            byte[] zip = null;
            yield return Fetch(Candidates(_zipUrl), 120,
                b => zip = b,
                p =>
                {
                    _progress = p;
                    Emit("downloading", _progress,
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

            SaveService.HotContentVersion = _manifest.contentVersion;
            _busy = false;
            _prompt = Prompt.Done;
            Emit("ready", 1f, 0f);
            Debug.Log("[HotUpdate] content v" + _manifest.contentVersion + " applied");
        }

        void Fail(string message)
        {
            _busy = false;
            _prompt = Prompt.Failed;
            _status = message;
            Debug.LogWarning("[HotUpdate] " + message);
            Emit("failed", 1f, 0f);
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
    }
}
