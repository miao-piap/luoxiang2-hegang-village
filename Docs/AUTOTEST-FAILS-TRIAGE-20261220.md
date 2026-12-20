# 自动测试 9 条 FAIL 逐项核对报告 2026-12-20

> 范围：只读核对，不改游戏脚本/场景/Assets，不跑构建。对象是上一轮 118 PASS / 9 FAIL（`/tmp/luo2-tester-autotest.log`，06:54 UTC，即 14:54 北京时间）。
> 对照证据：再上一轮完整跑 `/tmp/luo2-fix3-autotest-player.log`（116 PASS / 11 FAIL，06:32 UTC）和之后一轮未跑完的横屏跑 `/tmp/luo2-autotest-landscape.log`（07:33 UTC，只跑到 15 PASS 就停了，没有 AUTOTEST DONE）。
> 代码位置默认在 `Assets/_Project/Scripts/Gameplay2D/SliceBootstrap2D.AutoTest.cs`，下文简称 AutoTest.cs。

## 结论先行

**9 条里：真失败 3 条，测试自己摆错顺序的假失败 2 条，时序波动 1 条，证据不足 3 条。**

最重要的一句：这 9 条里有 **8 条在连续两轮完整跑里都挂**（两轮名单只差：上一轮多挂 bell/telegraph yellow/door，本轮换成 nail）。所以“多为时序波动”这个说法不成立——只有 nail 那条是轮换的。其余要么是真问题，要么是测试摆法固定出错，每轮必挂。

| # | FAIL | 判断 | 一句话依据 |
|---|---|---|---|
| 1 | touch layer | **真失败** | 三轮（含横屏轮）细节日志一模一样：按钮中心射线都打不到，padHit/zoneHit 恒 False |
| 2 | tutorial unlock pop | **假失败（测试顺序）** | 锤子在触屏段就被捡了，测试的事件监听订阅太晚；其余子项全 True |
| 3 | telegraph red | **证据不足** | 两轮都挂，但断言没有子项日志，定位不到是哪一小项 |
| 4 | cleaner sweep | **证据不足** | 两轮都挂，7 秒内推送计数没涨，但没有过程日志 |
| 5 | q03 xia | **真失败** | 两轮 cleared=0，夏威松入场打中了人（80→49）却没清掉餐盒 |
| 6 | luo air slam | **真失败** | 两轮 SlamCount=0、俯冲日志从未出现，普通空攻打了 30 血证明攻击链是活的 |
| 7 | boss hurt | **假失败（测试顺序）** | 进循环前 Boss 已被清心铃打进失衡，循环一次没跑，血量自然没变 |
| 8 | nail pin | **时序波动** | 上一轮同代码 PASS、本轮 FAIL；断言在截图之后查只有 1.1 秒的钉住状态 |
| 9 | hoe telegraph | **证据不足** | 两轮都挂，灯笼婆婆同路径 PASS，但锄头这条没有子项日志 |

---

## 逐项证据

### 1. touch layer —— 真失败

- 断言 AutoTest.cs:312-317，复合条件；子项日志在三轮里完全一致：
  - tester 轮（1280×1024）日志第 107 行、fix3 轮（1920×1080）第 103 行、横屏轮（2400×1080）第 474 行，都是 `visible=True art=True textLabels=0 weaponBtnVisible=False swapShowsXia=True padHit=False hits=(none) centreHits=(none) zoneHit=False hudTouch=True hintsTouch=True`。
- 也就是说：触屏层显示、美术、换人头像都对，唯独射线打不到——连攻击按钮正中心都打不到，摇杆区也打不到。日志还确认 HitArea 的 `alpha=0.010 cull=False raycastTarget=True active=True`，矩形范围也包住了测试点。
- 代码侧：HitArea 和摇杆区都在 `TouchControls2D.UiBuild.cs:41-51、169-187`，alpha 已改 0.01 且关了透明剔除；AutoTest.cs:202 已加 `Canvas.ForceUpdateCanvases()`。两招都用上了还是打不到，全工程也没有 CanvasGroup/blocksRaycasts 之类会挡射线的东西（grep 无结果）。
- 判断：不是时序问题，三种分辨率、三轮必挂。真实手指点按走的也是这条射线，所以在定位清楚之前，不能说触屏按钮在真机上能点。根因静态看不出来，需要下一轮加日志（见修复建议），不猜。

### 2. tutorial move+pickup learned, unlock icon pop —— 假失败（测试顺序）

- 断言 AutoTest.cs:589-592，四个子项。日志第 148 行：`hammer check moveLearned=True pickupLearned=True lastUnlock=hammer iconShowing=False`；第 149、150 行“hammer unlocked by pickup”和“unlock equips clean hammer”都 PASS。
- 所以唯一没过的子项是 `sawUnlockPop`（AutoTest.cs:567 订阅的解锁事件监听）。而 AutoTest.cs:405 附近的注释自己写明：锤子在触屏摇杆走动段就已经被捡了（日志第 134 行 `pre-checkpoint hammerUnlocked=True` 也证明检查点段之前就已解锁）。监听在第 567 行才订阅，事件早就发过了，图标 1.8 秒的弹出也早过期（`iconShowing=False`，时长见 Hud2D.cs:152-157）。
- 判断：游戏功能是好的（学会移动/拾取、解锁、装备、音效全 PASS），是测试订阅太晚。每轮必挂，不是波动。

### 3. telegraph red hyper-armour, hit does not cancel —— 证据不足

- 断言 AutoTest.cs:953-955，子项包括：红色同帧（种类/徽章帧/地面预警帧/音效帧/预警宽度，AutoTest.cs:943-949）、霸体、挨打后 0.06 秒仍在前摇、徽章仍可见。**没有任何子项日志。**
- 两轮都挂；同段的 yellow 三条（同帧、打断、隐藏）在本轮全 PASS，red 的“telegraph hides on strike frame”也 PASS（日志第 200 行），说明清洁工确实出招、预警确实显示又隐藏。
- 代码侧静态核对无明显错误：清洁工种类映射为红（VillagerAttack2D.Windup.cs:38），前摇 0.55 秒（VillagerAttack2D.cs:91-93），同帧设霸体/徽章/地面预警/音效（Windup.cs:94-145），预警宽度 = 攻击距离+0.6 与断言一致。
- 可能的挂法不止一种（轮询抓到前摇尾巴、挨打后 0.06 秒内自然出招结束、音效被预警上限 2 条的规则丢弃导致帧号对不上等），没有子项日志无法区分。判断：证据不足，但两轮必挂，不能当波动放过。

### 4. cleaner sweep pushes hero —— 证据不足

- 断言 AutoTest.cs:1076-1077：7 秒内 `VillagerAttack2D.PushesLanded` 计数要涨。两轮都挂，无过程日志。
- 推送计数只在扫击真正打中且主角不在无敌帧时才涨（VillagerAttack2D.Strike.cs:45-53：朝向不对直接返回；HeroHealth2D.cs:56-70：无敌帧内不算命中）。测试摆法是把主角反复放到清洁工左侧 1.7 处走过去（AutoTest.cs:1065-1075），清洁工朝向、主角无敌状态、清洁工是否在出招，日志里都没有。
- 注意：前面 telegraph red 段清洁工已经出过一次招（hides PASS），但推送基线是在这之后才取的，所以那次不算数，也不能证明推送计数涨过。
- 判断：证据不足。机制本身是否坏了、还是摆位/朝向/无敌帧的问题，要加日志才能分。

### 5. q03 xia entry clears projectile + hits ledge enemy —— 真失败

- 断言 AutoTest.cs:1379-1381。两轮日志完全一致：`Q03 xia cleared=0 dancerHp 80->49`（tester 第 266 行、fix3 第 265 行）。
- 夏威松入场攻击确实打出来了（台上敌人掉了 31 血），清弹丸和打人是同一次 Strike 里前后脚执行的（MeleeCombat2D.Strike.cs:66-67 清弹丸，之后才是打人判定），清弹丸范围 3.0（Strike.cs:261-276），餐盒摆在 (8.8, 1.6)、主角在 x=8，距离远小于 3.0，入场打击延迟只有 0.07 秒（MeleeCombat2D.Chain.cs:61），餐盒来不及掉到地上消失（从 1.6 高度掉到 0.12 约需 0.46 秒，VillagerAttack2D.Strike.cs:175-195）。
- 所以要么清弹丸时餐盒不在场/不活跃，要么测试摆的餐盒根本没摆上——测试找餐盒时若没找到（qBox 为 null）是静默跳过的（AutoTest.cs:1353-1365、1370-1377 都是 `if (qBox != null)`），日志也不记 qBox 状态。
- 判断：功能结果是真没清掉，两轮必挂。根因在“游戏清弹丸”还是“测试没摆上餐盒”之间，现有日志分不出来，修复建议里给了定位法。

### 6. luo air slam shockwave —— 真失败

- 断言 AutoTest.cs:1427-1428。两轮日志一致：`slam count=0 hp 80->50 grounded=True slamming=False heroY=0.00`（tester 第 274 行、fix3 第 273 行）。
- 目标掉了 30 血，说明罗想在空中确实挥了好几下普通攻击（测试每帧重排攻击，AutoTest.cs:1410-1420）；但俯冲从未触发——StartSwing 里俯冲分支的日志 `[Slice] Luo slam dive`（MeleeCombat2D.cs:195-201）在两轮日志里一次都没出现，SlamCount 恒为 0。
- 俯冲条件是“在空中 + 罗想 + 下方向按住”（MeleeCombat2D.cs:195）。测试用 `Active.SetDownHeld(true)` 设了下方向（AutoTest.cs:1408），但之后没有再确认它还保持着。触屏层每帧会把下方向清掉（TouchControls2D.cs:246-270，摇杆没按住时 `SetDownHeld(false)`），只要触屏层在那段时间是开着的，脚本设的下方向就会被冲掉；另一种可能是攻击冷却拖到落地才挥出第一下。现有日志分不出来是哪种。
- 判断：空中下砸这个功能在自动测试里两轮都没触发出来，是真失败（至少测试路径下）。玩家真机上摇杆下推+攻击是否正常，本报告无法证明，需要复测时一并确认。

### 7. boss hurt face + poise stagger —— 假失败（测试顺序）

- 断言 AutoTest.cs:1734-1736，前面有个最多打 8 下的循环（AutoTest.cs:1720-1732），每下都打一行 `boss hit i hp=... poise=...` 日志。**两轮日志里这行一次都没出现**，说明循环一次都没跑。
- 循环条件是 `boss.StaggerCount == 0 && !boss.IsDown`。Boss 没倒（后面 phase2、defeated 都 PASS），所以只能是进循环前 StaggerCount 已经大于 0。日志第 324 行有 `bell full: stunned=1`——清心铃在 Boss 战中途触发，把 Boss 打进了失衡（BreakablesDirector2D.Drops.cs:165 调 ApplyBellStun，BossHeShangSheng2D.cs:186 让 StaggerCount 加一）。
- 于是循环跳过，`boss.Hp < bossHp0` 里血量在这一段根本没被打过，自然不成立，FAIL。受伤脸和失衡本身其实都发生过（boss sfx set PASS 里含 BossHurt）。
- 判断：测试顺序问题，每轮必挂。游戏功能没坏。

### 8. nail projectile pins villager, stuck visual, sfx —— 时序波动

- 断言 AutoTest.cs:1959-1965。上一轮（fix3）PASS、本轮 FAIL，是 9 条里唯一轮换的。
- 断言查的是钉住状态和 NailStuck 视觉，而这两样都只活 1.1 秒（NailProjectile2D.cs:19、60、112-130），断言之前还先截图（AutoTest.cs:1958 的 Shot 在 Check 之前）。软件渲染下截图卡顿超过 1.1 秒，钉住就过期了。目标村民还会走动，钉子也可能打空或打在平台上。
- 判断：时序/摆位波动。功能上一轮证明能过；但断言写法本身脆（先截图后查短时状态），建议顺手改稳，见下。

### 9. hoe telegraph red icon+warn face+sfx —— 证据不足

- 断言 AutoTest.cs:2037-2039：6 秒轮询里要同时看到预警徽章+警告脸+红色+霸体（AutoTest.cs:2025-2032），且 HoeTelegraph 音效计数大于 0。两轮都挂，无子项日志。
- 对照组灯笼婆婆同路径 PASS（日志第 387 行），锄头音效文件在工程里、场景里也绑了（场景文件里 hoe/lantern telegraph 的 guid 各出现 1 次），警告脸图在预制体里也赋了值（HoeFarmer2D.prefab:1366）。
- 后面的“hoe chop dodged”PASS 用的是累计计数大于 0（AutoTest.cs:2047-2050），不能证明这一段锄头真的出过招。测试找锄头村民时若全倒了会返回一个倒地的且不复活（AutoTest.cs:2180-2192，与 FindNpc 会复活不同），锄头朝向、是否倒地、四个子项各自是否出现过，日志都没有。
- 判断：证据不足，两轮必挂，不能当波动。

---

## 真失败/证据不足的最小修复建议（本轮不改，只写清改哪）

1. **touch layer（真失败，先定位再修）**：在 AutoTest.cs:296-311 的 touch detail 日志里补：攻击按钮 Image 和 HitArea 的 `canvasRenderer.depth`、所在 Canvas 的 enabled/sortingOrder、GraphicRaycaster 的 enabled/blockingObjects、以及用 `EventSystem.current.RaycastAll` 在同一点的结果。先分清是“这个 raycaster 打不到”还是“所有射线都打不到”，再决定改 TouchControls2D.UiBuild.cs 的构建还是改测试的射线方式。定位前不要再叠 alpha/剔除类补丁（已试过两招无效）。
2. **q03 xia（真失败）**：AutoTest.cs:1378 换人前打一行日志：qBox 是否为 null、是否 activeInHierarchy、位置；若 qBox 为 null 应直接让断言失败并写明“没摆上餐盒”，不要静默跳过。若餐盒在场却没清掉，再查 MeleeCombat2D.Strike.cs:261-276 的 ClearEntryProjectiles 是否被 pendingKind/heavyHero 条件挡住。
3. **luo air slam（真失败）**：AutoTest.cs:1410-1420 循环里每帧重设 `Active.SetDownHeld(true)` 并在日志里带上 DownHeld/IsGrounded；同时确认触屏层当时是否开着。若重设后能触发，说明是 TouchControls2D.cs:269 每帧清下方向冲掉了脚本输入——那要修的是输入归属（脚本/键盘输入不应被未按住的摇杆清掉），不只是改测试。
4. **telegraph red / cleaner sweep / hoe telegraph（证据不足）**：先给三条断言加子项日志再谈修复，位置分别是 AutoTest.cs:943-955（打印 redSameFrame 各帧号、hyper、挨打后 IsWindingUp）、AutoTest.cs:1065-1077（打印推送基线、清洁工朝向、主角无敌状态、出招次数）、AutoTest.cs:2025-2039（四个子项各自是否出现过、锄头是否倒地、朝向、音效计数增量而非累计）。日志加完跑一轮，基本就能定性。
5. **tutorial / boss hurt（假失败，改测试不改游戏）**：tutorial 把解锁监听订阅提前到触屏段之前（AutoTest.cs:195 之前），或直接去掉 sawUnlockPop 子项（其余子项已覆盖）；boss hurt 把循环条件改成“打到 StaggerCount 比进段时多一次”，基线在 AutoTest.cs:1719 取，铃铛先打失衡也不影响。
6. **nail pin（波动，改稳断言）**：AutoTest.cs:1952-1965 把 IsPinned/NailStuck 的结果在轮询里锁存，截图移到 Check 之后，或先查后截。

## v1.0.1 横屏锁三处静态核对（只读）

三处都在，与提交 aae0fc7 一致（工作区里打包入口只有版本号被改到 1.0.2，横屏行未动；本报告未做任何修改，未上传）。

| 位置 | 内容 | 核对结果 |
|---|---|---|
| ProjectSettings/ProjectSettings.asset:11、62-65 | `defaultScreenOrientation: 4`（自动旋转），`allowedAutorotateToPortrait: 0`、`allowedAutorotateToPortraitUpsideDown: 0`、左右横屏均为 1 | ✅ 只许横屏 |
| 打包入口 Assets/_Project/Editor/SliceSceneBuilder.HeroesBuild.cs:152-160（BuildAndroidPlayer） | 打包前强制写 PlayerSettings：自动旋转、禁竖屏、许左右横屏 | ✅ 重打不会退回全方向 |
| 运行时 Assets/_Project/Scripts/Gameplay2D/CameraRig2D.cs:29-37（Awake） | `Screen.autorotateToPortrait=false` 等四项，启动时若是竖屏直接切 LandscapeLeft；另有竖屏时放宽视野的兜底（FitFraming，39-48 行） | ✅ 运行时再锁一层 |

注：横屏轮日志里屏幕是 2400×1080，说明横屏分辨率下能跑；但那轮只跑到 15 PASS 就停了（还多挂了一条不在本次 9 条内的 `platform art on all 20 platforms`，AutoTest.cs:194 附近的平台美术计数断言，当时另一名工人在换街道背景，计数可能受影响，本报告不定性）。真机竖屏启动是否被拉回横屏，静态核对证明不了，要装机验。

## 下一轮复测清单

1. 先按上面建议给 touch/q03/slam/三条证据不足加子项日志，改好 tutorial/boss hurt/nail 三条测试写法，再跑一轮完整自动测试（全新存档，菜单到结算）。
2. 验收标准：9 条里真失败 3 条要么修好要么有明确根因日志；证据不足 3 条必须能定性，不许再以“时序波动”带过；假失败 2 条改完应稳定 PASS。
3. touch layer 定位后，真机（Redmi Note 12 Pro）装包点 START、摇杆、攻击/跳/闪避/换人按钮各点一遍，确认真实点按通。
4. 横屏：真机竖屏拿着启动游戏，确认自动转横屏；横屏左右翻转确认都能玩；菜单更新按钮/公告面板在横屏下完整可见。
5. 空中下砸：真机或桌面手动验摇杆下推+攻击能触发俯冲冲击波（不只靠自动测试）。
6. 复测时顺带确认 platform art 那条（20 个平台美术计数）在新街道背景接入后是否恢复。
7. 全部通过前按规划书阶段 D/E：不扩内容、不上传；v1.0.1 未经用户明确开口不上传。
