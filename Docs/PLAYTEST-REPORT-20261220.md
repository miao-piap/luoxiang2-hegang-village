# 《罗想与夏威松2：勇闯何岗村》完整试玩报告 2026-12-20

> 工人1兼测试员（规划书阶段D强制关卡）。边测边写，先落盘再深挖。
> 对象：第一版 APK `~/workspace/your_files/luoxiang2-unity3d/luoxiang2-hegang-20261220.apk`（约60MB，13:22出包）
> 工程：`~/workspace/projects/luoxiang2-unity3d/`，Unity 6000.3.31f1
> 方向：2D骨骼角色+2.5D建模街道，好玩第一，武器拾取解锁不开局拥有，无乱飘字，武器栏一格，场上一个主角绝区零式切换。不上传、不比赛。

## 结论先行（持续更新）

- **阻断级B1已修复并复测**：触屏/UI点击全灭→换新输入系统UI模块，报错560次→0次。APK重打中。
- 仍有严重问题：终章地面大块空白（M2）、11条自动测试FAIL待定位、旧APK代码落后（M1，重打解决）。**阻断/严重未清零前按规划书不扩内容、不上传。**
- 其余逐项核对进行中，测到哪写到哪，没测到的明确标注。

---

## 阻断（Blocker）

### B1. 触屏与所有UI按钮点不动：新输入系统下用了旧的界面点击模块

证据：
- `ProjectSettings/ProjectSettings.asset:682` → `activeInputHandler: 1`（1=只用新 Input System 包，旧 Input 已禁用；日志亦有 `Disable old input system`）
- 玩法代码用的是新系统：`TouchControls2D.cs:243 Touchscreen.current`、`TouchControls2D.cs:250 Keyboard.current`、`HeroMotor2D.cs:279 Keyboard.current`，包 `com.unity.inputsystem 1.14.2`（Packages/manifest.json）
- 但界面事件系统挂的是旧模块，两处：
- `Assets/_Project/Scripts/Gameplay2D/GameFlow2D.cs:298` `es.AddComponent<StandaloneInputModule>();`
- `Assets/_Project/Scripts/Gameplay2D/TouchControls2D.cs:410` `es.AddComponent<StandaloneInputModule>();`
- 运行日志 `/tmp/luo2-autotest28.log`（13:25–13:27）：`InvalidOperationException: You are trying to read Input using the UnityEngine.Input class, but you have switched active Input handling to Input System package`，堆栈 `StandaloneInputModule.ShouldActivateModule() → EventSystem.Update()`，全程共 **560 次**（每帧抛）。
- 同日志自动测试：`[Slice] FAIL touch layer visible, icon-only, weapon btn hidden, swap shows buddy, hit padding`

影响：菜单开始按钮、暂停/结算/失败按钮、触屏摇杆与攻击/跳跃/闪避/换人/武器按钮全部收不到点击。手机上进游戏第一步就卡死。自动测试靠代码直接调 `onClick.Invoke()` 绕过点击，所以之前没暴露。

修法（单一、统一入口，不堆补丁）：两处 `StandaloneInputModule` 换成新系统的 `InputSystemUIInputModule`（`UnityEngine.InputSystem.UI`），与全工程已用的新输入系统统一。不改 `activeInputHandler`（改成 Both 是绕开问题、留两套输入，不取）。

状态：修复中（见文末修复记录）。

---

## 严重（Major）

（测中补充）

## 一般（Minor）

（测中补充）

## 建议（Suggestion）

（测中补充）

---

## 逐项核对清单（规划书/用户要求）

| 项 | 结果 | 证据 |
|---|---|---|
| 武器不开局拥有、拾取解锁 | ✅ PASS start unarmed/共用池全锁 | autotest2日志+slice_01 |
| 武器栏只有一格 | ✅ 截图左下一格 | slice_01/37 |
| 场上一个主角、切换/连携 | ✅ hero swap/chain PASS，截图单人 | autotest2+slice_01/46 |
| 每章怪/武器不同、终章全怪 | ✅ strict+final32 PASS（3章+终章） | autotest2 |
| 32怪接入 | ✅ 目录+预制体+终章实景 | EnemyCatalog2D+slice_59 |
| 脚贴地不飘 | ⚠️ 开局贴地，终章倒地堆叠倾斜 | slice_01/59 |
| 存档统一入口、武器解锁持久化 | ✅ PlayerPrefs只在SaveService；检查点存档PASS。武器解锁跨重启未单独实测 | 代码+autotest2 |
| 菜单→各章→终章→结算 | ✅ 自动试玩全程AUTOTEST DONE（脚本驱动，非真人手打） | autotest2 |
| 暂停/结算/失败 | ✅ PASS+截图 | slice_18/19/20 |
| 无乱飘字 | ✅ 所看截图均无 | slice_01/17/18/19/20/37 |
| 触屏摇杆/按钮可用 | ⚠️ B1已修（报错560→0，触屏各项PASS），真机点按未测；touch layer复合断言仍FAIL待拆 | autotest2 |

## 没测到 / 测不了的（明确标注，不编）

- 真机（Redmi Note 12 Pro）实机手感、帧率、发热：本轮无真机连接，测不了，等用户装APK反馈。
- 美术是否过关：只贴截图证据，不下"过关"结论，等用户看图。

## 修复记录

（修一项记一项）

### B1 修复已落代码（13:37）
- `GameFlow2D.cs:5` 加 `using UnityEngine.InputSystem.UI;`，`:302` 改 `InputSystemUIInputModule`
- `TouchControls2D.cs:5` 加同上 using，`:414` 改 `InputSystemUIInputModule`
- 全工程已无 `StandaloneInputModule`（仅注释提及）。

## 严重（Major）追加

### M1. 交付APK的代码比工程旧一截：存档统一入口等新代码没进APK【已确认，待重打解决】
- APK由构建副本 `~/luo2build` 打出（Docs/GAMEPLAY2D-INTEGRATION.md Android节），与工程 `~/workspace/projects/luoxiang2-unity3d` 对比（diff -rq Scripts）：
  - 工程独有、副本没有：`SaveService.cs`（存档统一入口）、`EnemyCatalog2D.cs`、`EnemyMechanic2D.cs`、`FinalWaveDirector2D.cs`、`SliceBootstrap2D.AutoTest.cs`（已拆分）、`GroundedLocomotion2D.cs`（脚贴地）
  - 多个文件内容不同：GameFlow2D（副本还是直写PlayerPrefs语言/音量）、Checkpoint2D、HeroMotor2D、SliceBootstrap2D、VillagerAttack2D等
- 即13:22的APK里：武器解锁持久化/存档统一入口、32怪目录、脚贴地新逻辑都可能不在。不能拿这包验收这些项。
- 处理：同步工程最新代码到构建副本→Linux自动试玩→通过后重打APK覆盖交付路径。若新代码试玩大面积失败，则退回"只同步触屏修复到旧代码重打"并在此注明。
- 另：工程目录直接跑Unity构建失败（Library/PackageManager/projectResolution.json chown EPERM，日志/tmp/luo2-playtest-linuxbuild*.log），所以沿用~/luo2build副本构建的既有做法。

## 截图亲眼看（上一轮13:27自动试玩图，本轮逐张看过）

- `shots/slice_17_main_menu.png` 菜单：标题/START/SETTINGS/EN齐，无乱飘字。背景是精细动漫街道图（不是2.5D建模 diorama），与"场景全建模统一风格"方向是否一致等用户判断，不下美术过关结论。
- `shots/slice_01_start_unarmed.png` 开局：场上只有罗想一人、空手，锤子在右前方地上待拾取，左下武器栏一格（锁着的锤子图标），无乱飘字。脚落在人行道面上，未见明显飘空；腿部姿态偏僵、鞋偏小（记录，不判定过关）。
- `shots/slice_37_touch_controls.png` 触屏层：左下浮动摇杆、右下闪避/跳/攻击、右侧换人头像、右上暂停，布局完整；但B1未修前这些按钮点不动（图能看≠能点）。
- `shots/slice_19_result.png` 结算：STREET CLEAR/三星/时间1:35/击倒24/连携9/NEXT/REPLAY/HOME，完整无飘字。
- `shots/slice_46_chain_attack.png` 连携：黄色大弧光效几乎盖住人物；中段背景有明显竖直拼接缝；空调外机平台悬空、鞭炮串垂落位置怪。记一般/建议，等用户看图定级。
- `shots/slice_59_final_waves_down.png` 终章：**右下大面积桃色空白，地面/路面缺失**，人物大量堆叠倾斜、多人浮在半空姿态，地上散落一排蛋形物。记严重（视觉/场景完整性），证据即此图。

## 严重追加
### M2. 终章区域地面缺失大块空白
证据 `shots/slice_59_final_waves_down.png` 右下约40%画面为纯色空白，无路面。需修场景地面覆盖后再复测截图。

## 代码核对（工程最新版，非13:22旧APK）
- 32怪：`EnemyCatalog2D.cs` 共32种（第1章8/第2章9/第3章11/第4章4），每种独立 mechanic，`FinalWaves` 7波含全部32种，`Validate()` 防漏。实际接入：SliceBootstrap2D/FinalWaveDirector2D/EnemyMechanic2D/Npc2D/VillagerAttack2D 都引用目录；Rig2D预制体35个、Layered分层目录34个角色（32怪+2主角）。注：结构是"3章+终章(第4章)"，不是"4章+终章"，与任务口径有出入，记建议确认。
- 章节武器严格放置（AutoTest.cs:129起断言）：1章 hammer/wrench/pistol，2章 pipe/smg，3章 screwdriver/hoe/pole/shotgun/nailgun/chainsaw，终章 sign，共12武器；两人共用池、72种角色×武器招式名断言。
- 存档统一入口：全工程 `PlayerPrefs` 只出现在 `SaveService.cs`（20处），含语言/音量/教程/检查点/武器解锁（MarkWeaponUnlocked/UnlockedWeaponIds）。开局恢复只恢复已解锁id，全新存档空手（SliceBootstrap2D.cs:224-238）。
- 上一轮自动试玩（旧代码，/tmp/luo2-autotest28.log）：120 PASS / 7 FAIL。7个FAIL：touch layer、tutorial unlock pop、dancer buff、q03 xia、xia wrench、boss sonic rings、door。集成记录称"轮换 flaky"，但 touch layer 这条与B1同源、不能算 flaky；其余6条本轮复测看是否复现，复现即按真问题记。

## 修复后复测（13:42-13:50，工程最新代码+触屏修复）
- 同步工程 Assets/ProjectSettings/Packages 到 ~/luo2build，Linux构建成功 size=261488514（/tmp/luo2-playtest-linuxbuild3.log）。
- 全新存档自动完整试玩（luo2-slice-test，日志 /tmp/luo2-playtest-autotest2-player.log）：**116 PASS / 11 FAIL，AUTOTEST DONE，InvalidOperationException 0次**（修复前560次）。B1输入报错已消除。
- 关键PASS：菜单、开局空手、共用武器池全锁、终章32怪、严格章节放置、HUD纯图标、触屏摇杆/跳/攻击/闪避/换人/武器按钮/暂停、检查点存档、换人、连携、Boss开村门、村+终章清完出结算、暂停、结算星级统计、失败重试、中英切换。
- 11个FAIL（与上一轮7个有重叠也有新增轮换）：touch layer复合断言、tutorial unlock pop、bell full、telegraph黄/红/隐藏3条、cleaner sweep、luo air slam、xia wrench、boss sonic rings、hoe telegraph。判断：多为时序敏感断言在软件渲染低帧下轮换失败（每轮名单不同），但 touch layer 与 xia wrench 两轮都挂、boss sonic 两轮都挂，不能全算 flaky，记严重待逐条定位（需给复合断言拆子项日志）。
  - touch layer：截图 slice_37 显示触屏层可见、武器按钮未出现、换人头像正确；挂的应是复合断言中某一子项（hit padding射线/ArtAssigned/touchMode标志），单看截图无法定位，报告不编。
- 新截图亲眼看：slice_37触屏布局完整；slice_59终章右下桃色空白地面缺失依旧（M2未修），倒地人物倾斜堆叠。
- 暂停/失败旧图（slice_18/20）亲眼看：完整、无飘字。

## 一般/建议追加
- 一般：连携大弧光效盖人、背景拼接缝、空调平台悬空（slice_46）。
- 建议：AutoTest复合断言拆分并打印子项，结束 flaky 猜谜；章节口径确认（现为3章+终章）。
- 建议：APK仍为armeabi-v7a 32位（集成记录），arm64新机兼容性等真机验证。

## APK重打（13:55）
- Unity Android构建直接成功（/tmp/luo2-playtest-androidbuild.log，[Slice] android build Succeeded），新APK 72,757,784字节（约69MB，旧包约60MB，因含32怪/新代码），已覆盖交付路径 `~/workspace/your_files/luoxiang2-unity3d/luoxiang2-hegang-20261220.apk`。
- 此包包含：触屏修复、SaveService存档统一入口、32怪目录/终章波次、脚贴地新代码。M1已解决。
- 未做：真机安装点按验证（无真机连接）、武器解锁杀进程重进验证。装机后第一件事点START和摇杆确认。

## 测试员复测 14:32-15:00（全新存档，Linux player 自动完整试玩）
- Linux 构建成功（256,885,544 字节）；自动试玩 **118 PASS / 9 FAIL，AUTOTEST DONE**（菜单→街道→Boss→村内→终章7波→结算→暂停/失败/语言全走完）。FAIL 名单与前轮轮换重叠：touch layer、tutorial、telegraph red、cleaner sweep、q03 xia、luo air slam、boss hurt、nail pin、hoe telegraph。
- 触屏命中区根因再定位：alpha=0 的 HitArea/摇杆区射线全空（按钮中心也空），cullTransparentMesh=false 不够。已改 alpha=0.01（近乎不可见但可命中），并给 AutoTest 射线前加 Canvas.ForceUpdateCanvases()（防画布未重建 depth=-1 被跳过）。待下一轮构建短跑验证 touch 子项。
- 亲眼看截图发现新严重问题：本轮 slice_01/slice_37 街道被大块灰色建筑面挡住、主角不可见；slice_59 终章背景整片桃色、只有底部地面条、倒地怪倾斜堆叠。注：本轮构建在 2.5D 街道接入完成（06:57 编辑器截图）之前，灰块可能是接入中间态；必须用最新代码重打后复截 slice_01/37/59 才能定级，复截前不交付。
- APK 重打阻断：Unity Android 构建三次在 Gradle 阶段失败（Could not dispatch a message to the daemon），交付 APK 仍是 13:55 版（72,757,784 字节），不含触屏命中区/终章地面/2.5D 街道最新修复。Gradle 直接 assembleRelease 已挂 10 分钟以上未产出。修好 daemon（停旧 daemon/清缓存/单工人独占构建）后重打并覆盖交付路径，再装真机验 START+摇杆。
- 构建环境坑：SpriteFlash2D.mat 只剩 .meta 时构建报 Asset has disappeared；删孤儿 .meta 后构建器能重建材质。工程里该 .mat 未入库，建议入库防再发。
