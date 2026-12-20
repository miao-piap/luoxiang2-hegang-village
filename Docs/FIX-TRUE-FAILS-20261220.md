# 修 3 条真失败（touch / q03 xia / luo air slam）2026-12-20

> 工人 A。依据 `Docs/AUTOTEST-FAILS-TRIAGE-20261220.md`，最新一轮完整跑
> `/tmp/luo2-arch-round3-autotest.log`（16:12，116 PASS / 12 FAIL）三条仍复现。
> 本文件先落盘，边修边更新；复测结果在文末。

## 1. q03 xia 清餐盒 —— 根因已实证（日志堆栈）

不是餐盒没摆上，也不是清弹丸范围不够：

- round3 日志里 q03 段换人堆栈是 `HeroSwap2D.ChainSwap()`
  （AutoTest.cs:1374），不是普通入场 `NormalSwap()`。罗想入场把守卫/清洁工
  打进失衡后连携被武装（`ArmChain`），`TrySwap()` 优先走连携、且连携无视
  1.5s 冷却，所以夏威松这一下是**连携技**（pendingKind=3），不是入场技
  （pendingKind=1）。
- 清餐盒 `ClearEntryProjectiles` 只挂在 pendingKind==1 分支
  （MeleeCombat2D.Strike.cs），连携分支根本不调用，所以 cleared=0；
  舞者照样被连携打掉 31 血（80→49），和日志完全对上。
- 同理 slam 段换回罗想也是 ChainSwap（AutoTest.cs:1388）。

**修法（游戏侧，非改测试绕过）**：夏威松"换人入场清弹幕"是她的战术定位，
连携入场同样是换人入场，应同样清。把 Strike 里夏威松入场专属逻辑
（清弹丸 + 高处判定圈）统一成"夏威松 tag-in（入场或连携）"一个条件，
函数改名 `ClearTagInProjectiles`，不叠补丁分支。

## 2. touch layer 射线打不到 —— 待诊断日志定位

静态已排除：alpha 0.01 + 关透明剔除已做、ForceUpdateCanvases 已做、
无 CanvasGroup/blocksRaycasts、按钮/HitArea 矩形包住测试点、三分辨率必挂。
按分诊建议先加诊断再修，不再叠 alpha 类补丁。诊断项（AutoTest touch 段）：
攻击按钮 Image 与 HitArea 的 canvasRenderer.depth / cull、所在 Canvas 的
enabled/sortingOrder/scaleFactor/renderMode、GraphicRaycaster 的
enabled/blockingObjects/blockingMask、EventSystem.RaycastAll 同一点结果、
Image.Raycast 直调结果、RectangleContainsScreenPoint 结果。
分清是"这个 raycaster 打不到"还是"图形本身 Raycast 返回 false"。

## 3. luo air slam 俯冲未触发 —— 待诊断日志定位

静态核对：触屏层在该段已隐藏（"touch layer hidden on desktop" PASS），
DownHeld 已拆键盘/脚本两路（HeroMotor2D.cs:53），脚本路不会被键盘清；
combatA.motor/heavyHero 接线在场景里正确（heavyHero=1）。
但换回罗想走的是 ChainSwap（连携冷却 0.45s），且测试在空中每帧排攻击、
普通空攻打了 30 血，俯冲分支日志从未出现。需要在测试循环里采样
IsGrounded / DownHeld / heroY / vy，确认第一下挥出时到底哪个条件不成立
（例如落在雨棚平台上被判 grounded、或挥出时机已落地）。

## 改动文件（随修更新）

- （待填）

## 复测（待填）

- 构建方式：同步改动脚本到 `~/luo2build` 副本，Unity batchmode
  `SliceSceneBuilder.BuildLinuxPlayerDev`，2400x1080 跑 `-luo2-slice-test`。
- PASS/FAIL 数：（待填）
- 还剩什么：（待填）
