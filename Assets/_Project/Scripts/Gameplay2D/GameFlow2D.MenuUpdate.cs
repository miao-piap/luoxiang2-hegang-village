using UnityEngine;
using UnityEngine.UI;
using Luo2.HotUpdate;

namespace Luo2.Gameplay2D
{
    /// Menu UPDATE button + announcement panel (landscape menu,
    /// right column under the language chip). The button opens
    /// the panel and re-checks GitHub Releases through
    /// HotUpdateChecker (direct + domestic mirrors); the panel
    /// shows the server announcement (manifest notes / release
    /// body) or the built-in notes while offline, the check
    /// status, and a DOWNLOAD button when an update exists.
    /// All words follow the menu language (EN default / 中文).
    public partial class GameFlow2D
    {
        GameObject updatePanel;
        Text updateNewsText, updateStatusText;
        Button updateDownloadBtn;
        HotUpdateChecker updateChecker;

        const string BuiltInNewsEn =
            "v1.0.2\n"
            + "- Landscape lock: the game no longer starts "
            + "sideways in portrait.\n"
            + "- New UPDATE button and this news panel.\n"
            + "- Village gate, inner village and final area now "
            + "modeled in the same 2.5D style, with textured "
            + "materials.\n"
            + "- Character model fixes: props, hands, shoes.\n"
            + "- Only one hero on screen, as intended.\n"
            + "Tap CHECK to look for newer content.";
        const string BuiltInNewsZh =
            "v1.0.2\n"
            + "- 横屏锁定：不会再竖屏开局看灰墙。\n"
            + "- 新增更新按钮和公告面板。\n"
            + "- 村口、村内、终章改为同风格2.5D建模，材质加纹理。\n"
            + "- 人物模型修复：道具、手、鞋。\n"
            + "- 画面只出现一个主角。\n"
            + "点「检查更新」查看有没有新内容。";

        void Start() => BindUpdateChecker();

        void BindUpdateChecker()
        {
            if (updateChecker != null) return;
            updateChecker = HotUpdateChecker.Instance
                ?? FindFirstObjectByType<HotUpdateChecker>();
            if (updateChecker == null) return;
            updateChecker.OnState += OnUpdateState;
            RefreshUpdatePanel();
        }

        void OnDestroy()
        {
            if (updateChecker != null)
                updateChecker.OnState -= OnUpdateState;
        }

        void OnUpdateState(string state, float progress, float mb)
            => RefreshUpdatePanel();

        void BuildMenuUpdate(RectTransform safe)
        {
            // UPDATE button, right column under the language chip
            var btnImg = Img(safe, chipPlate, Vector2.zero,
                             new Vector2(380, 104), sliced: true);
            Anchor(btnImg.rectTransform, new Vector2(1, 1),
                   new Vector2(1, 1), new Vector2(-70, -170),
                   new Vector2(380, 104));
            ButtonOn(btnImg, ToggleUpdatePanel);
            var icon = Img(btnImg.transform, iconSettings,
                           new Vector2(-128, 0), new Vector2(64, 64));
            icon.raycastTarget = false;
            var bt = Label(btnImg.transform, "", 38, Cream,
                           new Vector2(36, 0), new Vector2(280, 80));
            bt.fontStyle = FontStyle.Bold;
            bt.raycastTarget = false;
            labels.Add((bt, "UPDATE", "检查更新"));

            // announcement panel below the button
            var panel = Img(safe, panelPause, Vector2.zero,
                            new Vector2(720, 580), sliced: true);
            Anchor(panel.rectTransform, new Vector2(1, 1),
                   new Vector2(1, 1), new Vector2(-70, -300),
                   new Vector2(720, 580));
            updatePanel = panel.gameObject;

            var head = Label(panel.transform, "", 42, Gold,
                             new Vector2(0, 232),
                             new Vector2(620, 70));
            head.fontStyle = FontStyle.Bold;
            labels.Add((head, "NEWS", "公告"));

            updateNewsText = Label(panel.transform, "", 32, Cream,
                                   new Vector2(0, 60),
                                   new Vector2(620, 270));
            updateNewsText.alignment = TextAnchor.UpperLeft;
            updateNewsText.horizontalOverflow =
                HorizontalWrapMode.Wrap;
            updateNewsText.verticalOverflow =
                VerticalWrapMode.Truncate;

            updateStatusText = Label(panel.transform, "", 32, Gold,
                                     new Vector2(0, -108),
                                     new Vector2(620, 56));

            updateDownloadBtn = PanelButton(panel.transform,
                "DOWNLOAD", "下载更新", new Vector2(-165, -205),
                () => updateChecker?.ApplyUpdate());
            PanelButton(panel.transform, "CLOSE", "关闭",
                        new Vector2(165, -205),
                        () => updatePanel.SetActive(false));

            updatePanel.SetActive(false);
            RefreshUpdatePanel();
        }

        Button PanelButton(Transform parent, string en, string zh,
                           Vector2 pos, System.Action onClick)
        {
            var img = Img(parent, chipPlate, pos,
                          new Vector2(300, 96), sliced: true);
            var btn = ButtonOn(img, onClick);
            var t = Label(img.transform, "", 36, Cream,
                          Vector2.zero, new Vector2(280, 80));
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            labels.Add((t, en, zh));
            return btn;
        }

        // scripted-test hooks (menu update panel screenshot)
        public bool UpdatePanelOpen =>
            updatePanel != null && updatePanel.activeSelf;
        public void DebugToggleUpdatePanel() => ToggleUpdatePanel();

        void ToggleUpdatePanel()
        {
            BindUpdateChecker();
            bool open = !updatePanel.activeSelf;
            updatePanel.SetActive(open);
            if (open)
            {
                updateChecker?.CheckNow();
                RefreshUpdatePanel();
            }
        }

        void RefreshUpdatePanel()
        {
            if (updateNewsText == null) return;
            string serverNews = updateChecker == null ? ""
                : Chinese ? updateChecker.AnnouncementZh
                          : updateChecker.AnnouncementEn;
            updateNewsText.text = string.IsNullOrEmpty(serverNews)
                ? Chinese ? BuiltInNewsZh : BuiltInNewsEn
                : serverNews;
            updateStatusText.text = UpdateStatusLine();
            if (updateDownloadBtn != null)
                updateDownloadBtn.interactable =
                    updateChecker != null && updateChecker.HasUpdate
                    && !updateChecker.Busy;
        }

        string UpdateStatusLine()
        {
            string ver = "v" + Application.version;
            if (updateChecker == null)
                return Chinese ? ver + " · 更新服务未启动"
                               : ver + " · update service offline";
            switch (updateChecker.State)
            {
                case "checking":
                    return Chinese ? ver + " · 正在检查更新…"
                                   : ver + " · checking for updates…";
                case "downloading":
                    int pct = Mathf.RoundToInt(
                        updateChecker.Progress * 100f);
                    return Chinese ? $"正在下载更新… {pct}%"
                                   : $"Downloading update… {pct}%";
                case "ask-download":
                    return Chinese ? "有新内容可以下载"
                                   : "New content available";
                case "needs-new-binary":
                    return Chinese
                        ? $"有新版本 v{updateChecker.LatestVersion}"
                        : $"New version v{updateChecker.LatestVersion}";
                case "offline-local":
                case "local-only":
                    return Chinese ? ver + " · 连不上服务器，玩内置版"
                                   : ver + " · offline, built-in content";
                case "failed":
                    return Chinese ? "更新失败，玩内置版"
                                   : "Update failed, built-in content";
                case "ready":
                    return Chinese ? ver + " · 已是最新"
                                   : ver + " · up to date";
                default:
                    return ver;
            }
        }
    }
}
