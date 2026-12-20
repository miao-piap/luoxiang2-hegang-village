# 终章地面空白 + 3条反复FAIL 修复记录 2026-12-20

> 工人1（脚本/场景/构建）。边修边写，先落盘。
> 前置：触屏阻断已修（InputSystemUIInputModule，报错560→0），APK约70MB。
> 不上传、不比赛、不用付费素材。代码不补丁叠补丁，先找根因统一修。

## 1. 终章地面右下大块桃色空白

亲眼看 `shots/slice_59_final_waves_down.png`：左下是深色沥青路面（带黄虚线），
右下约40%是桃色渐变空白，边界是竖直直线；倒地人物斜着堆叠。

根因（查代码确认，不是材质丢、不是相机裁切）：
- 世界长度：`SliceSceneBuilder` 里 `level.streetLength = 104`，右墙在 x=106，
  进村后相机 `cameraRig.maxX = 100`，正交半宽约5.5，相机最右能看到 x≈105.5。
- 终章竞技场 x≥86，怪刷在 x=88~101，自动试玩把主角传到 x=92 截图。
- 但村内景色带在 `VillageLevel2D.Build()` 里只铺到旧终点：
  内村地面 `bg_inner_ground_tile` 只到 x=92（正好是截图主角站位，所以边界
  在画面中间），内村房屋/屋顶只到 x=94。92以右没有地面，露出的桃色是
  天空图（进村后街道背景撤掉、只留 Sky）的下半渐变。
- 即：终章竞技场（x86~104）是后来加的，景色带没跟着延长。地面碰撞体
  （CityLevel Ground，宽 streetLength+20）一直都在，所以人能站、只是没画。

修法（统一延长景色带到世界末端，不贴补丁图）：
- `VillageLevel2D` 加 `WorldEndX = 107`（右墙106 + 相机越界余量），
  内村远屋顶/房屋墙/地面两行全部铺到 WorldEndX，仍用同一套 tile 图平铺，
  风格与前面一致。
- 终章段补同风格道具（红灯笼对、石狮、竹子边框，复用已有图），
  避免延长后是一段空走廊。

状态：已改代码，待构建截图亲眼确认。

倒地倾斜堆叠：截图时32只怪被自动试玩在0.15秒间隔内逐波秒杀，
击飞速度还没落地就截图，且无 Down 动画的控制器走 -82° 整体倾倒
（`Npc2D.GoDown`），所以斜着堆。真实游玩是逐波打、不会32只同屏倒。
本轮先不改倒地姿势（需 Down 动画资源，属美术管线），记录待办。

## 2. 三条两轮都挂的 FAIL

上一轮（旧代码）120 PASS/7 FAIL，本轮116 PASS/11 FAIL。
两轮都挂：touch layer 复合断言、xia wrench、boss sonic rings。

### 2a. boss sonic rings damage grounded hero —— 真失败（低帧穿环）
`BossHeShangSheng2D.TickRings`：音浪环以5.2/秒扩张，命中判定是
`| |dx| - radius | < 0.38` 的瞬时窄带。帧间隔超过约0.146秒
（低于约7fps，软件渲染/截图卡顿/低端机都会）时，环一帧跳过整个
命中带，站地上的主角永远不掉血。这不是测试时序问题，是真机也会
发生的穿环。修法：扫掠判定——本帧半径区间 [prev, now] 与命中带
相交即命中，断言不改。

### 2b. xia wrench early pickup —— 待日志定位（先改等待条件）
原 staging：固定等1.6秒→TrySwap一次→传送12.7→WalkTo(14.3, 2.5秒)
→立刻断言。换人冷却/走路被怪挡/拾取触发帧都可能让它挂，且无日志
分不清。改法：轮询 TrySwap 直到真的切到夏威松；在扳手拾取点
（x13.9）两侧来回走、轮询解锁状态带超时；失败时打印子项
（当前主角、夏威松x、拾取物是否还在、两边解锁状态）。断言本身不变。

### 2c. touch layer 复合断言 —— 待日志定位
8个子项挤一条：visible/art/textLabels/weaponBtnHidden/swapShowsXia/
raycastPadHit/hud.touchMode/hints.touchMode。截图 slice_37 显示触屏层
可见、武器按钮未出现、换人头像正确，嫌疑最大是 raycastPadHit
（攻击按钮下5px的射线命中，含+6dp hit padding）。
改法：加一行子项明细日志（含射线实际命中的物体名、屏幕尺寸、
按钮屏幕坐标），跑一轮定位后再修根因，不先猜。

## 3. 复测与 APK

（构建后填写：PASS/FAIL 数变化、截图路径、APK 大小）

## 第一轮复测（Linux自动试玩，全新存档）
- 118 PASS / 9 FAIL（修复前116/11），AUTOTEST DONE。
- boss sonic rings：PASS（hp 85->73），扫掠判定生效。
- touch detail：其余7子项全对，唯 padHit=False，射线 hits=(none)，
  点位(1747,67)，按钮屏幕区 x1646-1848 y72-274，屏幕1920x1080。
  即 Image.raycastPadding 的负padding没有扩大命中区（实测）。
  修法：MakeButton 加透明 HitArea 子物体（图+12dp，即每边+6dp），
  点击事件冒泡到 TouchButton；测试接受命中按钮或其子物体
  （与真人点按行为一致）。这也是真机手指容错的真修复。
- wrench detail：xiaWrench=True、luoWrench=True、唯 xiaHammer=False，
  拾取物已不在。根因找到：触屏测试段给夏威松临时解锁扳手/螺丝刀后，
  清理代码把夏威松**全部**武器重新锁上，把共享池已同步给她的锤子
  （触屏摇杆走动时罗想捡的）也锁了；锤子拾取物已被消耗、无法再同步，
  后面扳手段断言 xiaHammer 必挂。锤子若在触屏段之后才捡则偶然PASS，
  所以两轮都挂、又像flaky。修法：清理时只恢复扳手/螺丝刀的原状态
  和原 currentIndex，不动其他武器。
- slice_59 本轮拍到的是村内景（主角疑似终章被打倒、检查点复活，
  相机跟回村里），没拍到竞技场地面。终章 staging 改为满血+15秒无敌、
  等相机 x>=88 再截图并打印 heroX/camX。

## 第二轮复测
- 116 PASS / 11 FAIL（名单轮换：guard/q03等时序项这轮挂、别的轮过）。
- xia wrench：PASS（xiaHammer=True），清理恢复修法生效。
- boss sonic：PASS（hp 85->73）。
- 终章截图 slice_59（heroX=96.03 camX=96.01）亲眼确认：路面全宽完整、
  无桃色空白，红灯笼/房屋与村内同风格。已覆盖
  ~/workspace/your_files/luoxiang2-unity3d/shots/slice_59_final_waves_down.png。
  倒地倾斜堆叠仍在（见上，Down动画资源问题，未改）。
- touch padHit 仍 False、hits=(none)：HitArea 是 alpha=0 的 Image，
  被 CanvasRenderer 透明网格剔除，GraphicRaycaster 跳过被剔除的图形。
  同病还有浮动摇杆的 JoystickZone（alpha=0）——真机上摇杆区可能
  一直收不到点按。修法：两处都设
  canvasRenderer.cullTransparentMesh=false；测试复合断言新增
  zoneHit 子项（射线打摇杆区）一并验证。
