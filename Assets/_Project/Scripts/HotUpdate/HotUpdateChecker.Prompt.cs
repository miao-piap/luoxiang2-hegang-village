using UnityEngine;

namespace Luo2.HotUpdate
{
    public partial class HotUpdateChecker
    {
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
