# 热更新（GitHub Release 当服务器，已内置）

状态：**已实现并内置进游戏**（2026-12-20）。不用 Addressables、
不用改场景：`HotUpdateChecker` 启动时自动挂载、自动检查。
断网/GitHub 连不上时静默跳过，游戏照常进内置内容。

## 原理

游戏启动 → 查 GitHub 仓库最新 Release
（`api.github.com/repos/miao-piap/luoxiang2-hegang-village/releases/latest`）
→ Release 里放三个附件：

| 附件 | 用途 |
|---|---|
| `hotupdate.json` | 清单：内容版本号、最低 App 版本、zip 的 SHA-256 和大小、更新说明（中英） |
| `hotupdate.zip` | 内容包：文字/图片/音频等数据文件 |
| `*.apk` | 完整安装包（改代码时用） |

- 清单 `contentVersion` 比手机上已装的新 → 弹窗问玩家下不下
  （显示大小）→ 下载 → 校验 SHA-256 → 解压到
  `persistentDataPath/hotupdate/content/`（先解到临时目录再整体
  替换，半成品不会盖掉能用的）→ 重启游戏生效。
- Release 标签（如 `v1.1`）比游戏版本新 → 弹窗提示下载新 APK。
  代码改动只能这样更新，热更新包里不能放代码。
- 游戏代码通过 `HotUpdateContent.TryReadText / TryLoadSprite`
  读内容包里的文件，读不到就用内置的。例如 zip 里
  `ui/menu_logo.png` 对应 `TryLoadSprite("ui/menu_logo.png")`。

## 重要限制

- **仓库必须公开**：私有仓库的 Release 附件下载要令牌，令牌
  不能塞进游戏（谁都能扒出来）。当前仓库
  `miao-piap/luoxiang2-hegang-village` 是私有的，**转公开之前
  热更新下载不了**（游戏会静默跳过，不影响玩）。
- 内容包只能更新**数据**（配置表、文字、图片、音频）。新玩法、
  新敌人行为、新场景预制体属于代码/资产结构改动，要发新 APK。
  现有场景里烘焙好的图不会被 zip 自动替换；新内容要在代码里
  通过 `HotUpdateContent` 读取才会生效。
- 国内访问 GitHub 可能慢或要 VPN：检查 8 秒超时，失败就玩
  内置版，绝不卡启动；下载前先显示大小，玩家点了才下。
  下载自动走镜像兜底：直连失败后依次重试
  `ghfast.top`、`github.moeyy.xyz` 前缀镜像（清单、内容包、
  APK 都走）；连 GitHub API 都连不上时，改用
  `releases/latest/download/hotupdate.json` 固定地址经镜像拿清单。
  注意：清华 TUNA 镜像（mirrors.tuna.tsinghua.edu.cn）只镜像
  Linux/PyPI/npm 等软件包，不代理任意 GitHub 仓库的 Release，
  所以没法拿它给本仓库加速；镜像前缀在 `HotUpdateConfig`
  的 `downloadMirrorPrefixes` 里可增删。
- 仓库地址写死在 `HotUpdateConfig` 里并随包发布，发布后改
  仓库名会让已装的游戏找不到更新，改名前先想清楚。

## 发一次热更新（不改代码时）

1. 把要更新的文件放进 `Tools/hotupdate/content/`（子目录即游戏里
   读取的相对路径）。
2. 打包（版本号必须比上一包和内置版都大；内置版是 1）：
   `python3 Tools/hotupdate/make_hotupdate_zip.py --content-version 2 --notes-en "..." --notes-zh "..."`
   产物在 `~/workspace/your_files/luoxiang2-unity3d/release/`。
3. 在 GitHub 建一个新 Release（标签用当前 App 版本，如 `v1.0`），
   上传 `hotupdate.json` + `hotupdate.zip`（和 APK 一起传也行）。
4. 玩家下次启动就会收到更新提示。

## 发新版本（改代码时）

1. Unity 打新 APK，`bundleVersion` 升一版（如 1.1）。
2. GitHub 建 Release，标签 `v1.1`，上传 APK + 当时的
   `hotupdate.json` + `hotupdate.zip`。
3. 老版本玩家启动时会看到「有新版本」提示，点下载装新 APK。

## 相关文件

- `Assets/_Project/Scripts/HotUpdate/HotUpdateConfig.cs` — 仓库/行为配置
- `Assets/_Project/Scripts/HotUpdate/HotUpdateChecker.cs` — 检查/下载/弹窗
- `Assets/_Project/Scripts/HotUpdate/HotUpdateContent.cs` — 内容包读取
- `Assets/_Project/Scripts/HotUpdate/ZipExtract.cs` — 解压（防路径穿越、限大小）
- `Tools/hotupdate/make_hotupdate_zip.py` — 打包工具
- `Tools/hotupdate/content/` — 内容包源文件
