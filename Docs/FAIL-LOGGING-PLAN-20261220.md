# 自动测试 FAIL 补日志方案 + 手机 UI 长屏复验 2026-12-20

> 工人B只读验收：不改游戏脚本/场景/Assets、不跑构建、不提交 git。依据 `Docs/PLANNING-BOOK.md`、`Docs/AUTOTEST-FAILS-TRIAGE-20261220.md`、`Docs/MOBILE-UI-ACCEPTANCE-20261220.md`，并对现行代码逐行核对了行号（2026-12-20 16:17 前后版本）。下文代码片段是给工人A照着加的**建议写法**，本轮没有改任何代码。
> 代码文件默认 `Assets/_Project/Scripts/Gameplay2D/SliceBootstrap2D.AutoTest.cs`，下称 AutoTest.cs。

## 结论先行

1. 3 条证据不足（telegraph red / cleaner sweep / hoe telegraph）每条只需在断言前加 **1 行子项日志**（cleaner/hoe 另加轮询锁存变量），跑一轮就能定性，不用改游戏逻辑、不用改断言本身。
2. 2 条假失败（tutorial unlock pop / boss hurt）都是测试顺序问题，改法明确：tutorial 把监听订阅提前到触屏段之前；boss hurt 改成"比进段时多一次失衡"的增量判断。两处都只动测试、不动游戏。
3. 手机 UI 长屏复验：`slice_37/38/56` 已是 2400×1080 当前版本长屏图（验收报告写的时候还是 16:9），亲眼看过——**圆钮拉伸已修**（全部正圆），按钮尺寸也变大了；但安全区贴边、武器格太小、右上铃铛看不清这三点还在。详见文末。

---

## 一、telegraph red（AutoTest.cs:943-955）补日志

### 现状

断言 = `redSameFrame && hyper && telAtk.IsWindingUp && telCleaner.TelegraphVisible`，其中 `redSameFrame`（943-949）又是 5 个子项挤在一个 bool 里：种类=Red、徽章帧、地面预警帧、音效帧、预警宽度。任何一项挂，日志都看不出来。

### 准确位置

在 **AutoTest.cs:950 `bool hyper = telCleaner.HyperArmour;` 之后、951 `telCleaner.TakeHit(...)` 之前**插入一行；再在 **952 `yield return new WaitForSeconds(0.06f);` 之后、953 `Check(...)` 之前**插入一行。两行都只读现有字段（已核对字段都存在：`WindupDuration`/`GroundWarnWidth`/`StrikeReach` 在 VillagerAttack2D.cs:51-58，`vfx.LastGroundWarnWidth` 在 VfxPlayer2D.cs:69，`sfx.TelegraphDropped`/`ActiveTelegraphVoices` 在 SfxPlayer2D.Telegraph.cs:25-31）。

```csharp
// 插在 950 行之后（挨打前）
Debug.Log($"[Slice] red tel kind={telCleaner.TelegraphKindCurrent}"
    + $" telFrame={telFrame} badgeFrame={telCleaner.TelegraphShownFrame}"
    + $" groundFrame={vfx.LastGroundWarnFrame}"
    + $" sfxFrame={sfx.LastPlayFrame[SfxKind.TelegraphRed]}"
    + $" width={telAtk.GroundWarnWidth:F2} expect={telAtk.StrikeReach + 0.6f:F2}"
    + $" lastGroundWidth={vfx.LastGroundWarnWidth:F2}"
    + $" hyper={hyper} winding={telAtk.IsWindingUp}"
    + $" windupDur={telAtk.WindupDuration:F2}"
    + $" dropped={sfx.TelegraphDropped} voices={sfx.ActiveTelegraphVoices}"
    + $" frameNow={Time.frameCount}");
// 插在 952 行之后（挨打后 0.06s）
Debug.Log($"[Slice] red tel afterHit winding={telAtk.IsWindingUp}"
    + $" badgeVisible={telCleaner.TelegraphVisible}"
    + $" hyper={telCleaner.HyperArmour} frameNow={Time.frameCount}");
```

### 判读标准（跑一轮后对照）

| 日志样子 | 定性 | 下一步 |
|---|---|---|
| `kind` 不是 Red | 真失败：清洁工种类映射/目录机制（useCatalog）走了别的招 | 查 VillagerAttack2D.Windup.cs:34 KindForMove 与目录配置 |
| `badgeFrame`/`groundFrame` 与 `telFrame` 差 1~2 | 测试轮询抓晚了（0.02s 轮询 + 慢帧），或同帧设置真有延迟 | 差 1 且 `frameNow-telFrame` 大 = 轮询问题，改锁存；`frameNow≈telFrame` 还差 = 游戏同帧逻辑问题 |
| `sfxFrame` 是 -1 或旧帧，且 `dropped` 比段前涨 | 音效被预警上限 2 条丢弃（SfxPlayer2D.Telegraph.cs:66-74，红预警在满员且无黄可切时也会被丢） | 不是预警本身坏；测试前先等旧预警播完，或断言改查 dropped 增量 |
| `sfxFrame` 旧帧但 `dropped` 没涨 | 音效根本没播 | 查 PlayTelegraph 调用路径（Windup.cs:101-120 useCatalog 分支） |
| `width` ≠ `expect`，但 `lastGroundWidth` 等于实际画的 | useCatalog 分支宽度走 EnemyMechanic2D.GroundWarn（Windup.cs:133-145），与断言公式 `StrikeReach+0.6` 不一致 | 断言公式过期，改断言对齐目录宽度，不要改游戏 |
| 挨打前全对，`afterHit winding=False` | 0.06s 内前摇自然结束（轮询抓到前摇尾巴，windupDur 0.55s 已快走完）或霸体没挡住打断 | 看 `frameNow-telFrame`：间隔大=抓晚了（测试问题，提前触发/锁存）；间隔小还被打断=霸体真失败 |
| `hyper=False`（挨打前） | 真失败：红预警没给霸体 | 查 Windup.cs:100 SetHyperArmour(effWindup) 是否被目录分支绕过 |

---

## 二、cleaner sweep（AutoTest.cs:1065-1077）补日志

### 现状

7 秒内 `VillagerAttack2D.PushesLanded` 没涨。推送计数只在扫击打中且主角不在无敌帧时涨（VillagerAttack2D.Strike.cs:45-53：距离>reach、高度差≥1.4、朝向不对都直接返回；HeroHealth2D.cs:59 无敌帧内不算命中）。现在日志里没有清洁工出过几次招、朝向、主角无敌状态，无法区分"没出招/打空/打中但无敌"。

### 准确位置

在 **AutoTest.cs:1067 `int push0 = ...` 附近**加锁存变量，在 **1069-1075 的轮询循环里**每轮锁存，在 **1076 `Check(...)` 之前**打一行。需要先取清洁工的攻击组件（现有代码没取，补一行只读引用）。

```csharp
// 1066 行 FocusVillager(cleaner); 之后补
var cleanerAtk = cleaner.GetComponent<VillagerAttack2D>();
int sweepWindups = 0, sweepStrikes = 0, lastWindupFrame = -1;
bool sawInvuln = false; float minDx = 99f;
// 轮询循环内（1072 yield 之后）补锁存
if (cleanerAtk.IsWindingUp
    && cleanerAtk.WindupStartedFrame != lastWindupFrame)
{ lastWindupFrame = cleanerAtk.WindupStartedFrame; sweepWindups++; }
if (cleanerAtk.StrikeFrame > lastWindupFrame && lastWindupFrame > 0)
    sweepStrikes = sweepWindups; // 近似：出招后打击帧已过
sawInvuln |= ActiveHealth.IsInvulnerable;
minDx = Mathf.Min(minDx,
    Mathf.Abs(Active.transform.position.x - cleaner.transform.position.x));
// 1076 Check 之前打一行
Debug.Log($"[Slice] cleaner sweep push {push0}->{VillagerAttack2D.PushesLanded}"
    + $" windups={sweepWindups} strikes~{sweepStrikes}"
    + $" cleanerDown={cleaner.IsDown} hp={cleaner.hp:F0}"
    + $" facing={cleaner.FacingDir} minDx={minDx:F2}"
    + $" heroInvulnSeen={sawInvuln} heroHp={ActiveHealth.hp:F0}");
```

注：`ActiveHealth.IsInvulnerable` 已核对存在（HeroHealth2D.cs:20）；`cleaner.FacingDir/hp/IsDown` 与 AutoTest 其他段用法一致。strikes 锁存是近似值，够判读用；要精确可在 VillagerAttack2D 加打击计数，但那是改游戏代码，本轮不建议。

### 判读标准

| 日志样子 | 定性 | 下一步 |
|---|---|---|
| `windups=0` | 清洁工 7 秒没出招：要么被打倒/没目标，要么攻击令牌被别人占满 | 看 `cleanerDown/hp`；没倒则查令牌（同屏出招 ≤2，Windup.cs:82 TryAcquireToken）与 FocusVillager 目标设置 |
| `windups>0` 但 `minDx` 始终 >2.7（reach=range2.35+0.35） | 测试摆位/WalkTo 没把主角送进扫击范围 | 测试问题：摆位距离或 WalkTo 超时改法 |
| `windups>0`、`minDx` 够近、`facing` 与主角所在侧相反且主角距 ≥0.6 | 朝向判定挡掉（Strike.cs:47-48，bothSides 只对舞者开） | 测试问题：摆到清洁工朝向侧，或等他转身再计 |
| `windups>0`、位置朝向都对、`heroInvulnSeen=True` 且 heroHp 没掉 | 打中了但主角在无敌帧，计数不涨 | 测试问题：段前清无敌/等无敌结束再开始计基线 |
| 上面都正常、heroHp 掉了但 push 没涨 | 真失败：命中了但 PushesLanded 没加 | 查 Strike.cs:53 的 kind 判断（cleaner 是否被目录机制换了 kind） |

---

## 三、hoe telegraph（AutoTest.cs:2019-2039）补日志

### 现状

6 秒轮询要**同一时刻**四项全真：`hoe.TelegraphVisible && hoe.HeadIsWarn && TelegraphKindCurrent==Red && hoe.HyperArmour`（2029-2032），外加 `sfx.PlayCounts[SfxKind.HoeTelegraph] > 0`（累计值，不是增量）。对照组灯笼婆婆同路径 PASS。锄头音效走 VillageEnemyAudio2D.cs:154 的 PlayTelegraphKind，同样受预警上限 2 条约束。另注意 `FindVillageNpc`（2180-2192）找不到活的会返回倒地的且不复活。

### 准确位置

在 **2025 `bool hoeWarn = false;` 附近**加锁存变量和音效基线，在 **2026-2035 轮询循环内**逐项锁存，在 **2037 `Check(...)` 之前**（Shot 之后也可以，建议 Shot 前打，免得截图卡顿影响判读）打一行。

```csharp
// 2025 行附近补
int hoeSfx0 = sfx.PlayCounts[SfxKind.HoeTelegraph];
int hoeDropped0 = sfx.TelegraphDropped;
bool sawBadge = false, sawWarnFace = false, sawRed = false, sawHyper = false;
var hoeAtk = hoe.GetComponent<VillagerAttack2D>();
// 轮询循环内（2028 yield 之后、hoeWarn 赋值处）补锁存
sawBadge |= hoe.TelegraphVisible;
sawWarnFace |= hoe.HeadIsWarn;
sawRed |= hoe.TelegraphKindCurrent == TelegraphKind.Red;
sawHyper |= hoe.HyperArmour;
// 2037 Check 之前打一行
Debug.Log($"[Slice] hoe tel warn={hoeWarn} badge={sawBadge}"
    + $" warnFace={sawWarnFace} red={sawRed} hyper={sawHyper}"
    + $" hoeDown={hoe.IsDown} hp={hoe.hp:F0} facing={hoe.FacingDir}"
    + $" winding={hoeAtk.IsWindingUp}"
    + $" sfx {hoeSfx0}->{sfx.PlayCounts[SfxKind.HoeTelegraph]}"
    + $" dropped {hoeDropped0}->{sfx.TelegraphDropped}");
```

### 判读标准

| 日志样子 | 定性 | 下一步 |
|---|---|---|
| `hoeDown=True` | 测试拿了个倒地的锄头（FindVillageNpc 不复活） | 测试问题：段前 Revive，或改 FindVillageNpc 找不到活的就复活（与 FindNpc 一致） |
| 四项锁存全 True 但 `warn=False` | 四项出现过但从没同一时刻齐：时序错位（如警告脸比徽章晚/早消失） | 看哪项最难齐；若警告脸与徽章帧差固定，查 SetWarnFace 与 ShowTelegraph 调用顺序（Windup.cs:94-120） |
| `badge=False` 且 `winding` 一直 False | 锄头没出招 | 查目标/令牌/距离（摆位 x-1.8 是否在触发范围）、是否被 FocusVillage 影响 |
| `badge=True, red=False` | 种类不是红 | 查 KindForMove 目录映射，锄头应为红（霸体） |
| `hyper=False` 其余 True | 真失败：红预警没给霸体 | 同 telegraph red，查 Windup.cs:100 |
| 四项齐但 sfx 增量为 0、`dropped` 涨了 | 音效被预警上限丢弃 | 测试前等旧预警结束；断言改增量后此情况应单独报"被丢"而非功能坏 |
| 四项齐、sfx 增量 0、dropped 没涨 | 音效没播 | 查 VillageEnemyAudio2D OnWindup 订阅是否挂上（组件是否在预制体上） |
| sfx 基线 `hoeSfx0` 本来就 >0 | 现断言用累计值，前段播过就能蒙混过关 | 断言改增量 `> hoeSfx0`（改测试，不改游戏） |

---

## 四、假失败 1：tutorial unlock pop（AutoTest.cs:564-593）修正方案

### 根因（分诊已定性）

锤子在触屏段（195 行起）走动时就被捡了，解锁事件监听 567 行才订阅，事件早发完；图标 1.8 秒弹出也早过期。其余子项全 True，游戏功能没坏。

### 改法（二选一，推荐 A）

**A. 订阅提前（保留断言强度）**：把 564-567 行的 `sawUnlockPop` 声明+订阅整段移到 **195 行触屏段开始之前**（变量作用域要覆盖到 589 行断言处，AutoTest 全程是同一个协程方法，直接上移即可）；588 行退订、589-593 断言不动。同时在 573 行 hammer check 日志里补 `sawUnlockPop` 一项，方便以后一眼看清。

**B. 删子项（最省事）**：589-593 断言去掉 `&& sawUnlockPop`，564-567、588 行一并删。理由：`lastUnlock=hammer` + "hammer unlocked by pickup" + "unlock equips clean hammer, grab+unlock sfx" 已覆盖解锁链，图标弹出只是表现层。但这样以后图标真不弹了测试也发现不了，所以推荐 A。

### 验收

改完跑一轮：`tutorial move+pickup learned, unlock icon pop` 应稳定 PASS；若 A 方案仍 FAIL 且日志 `sawUnlockPop=False` 而 `lastUnlock=hammer`，说明事件在触屏段之前就发了（开局存档带解锁），那要查全新存档是否真清干净。

---

## 五、假失败 2：boss hurt（AutoTest.cs:1722-1736）修正方案

### 根因（分诊已定性）

进段前清心铃已把 Boss 打进失衡（StaggerCount≥1），1723 行循环条件 `boss.StaggerCount == 0` 直接不成立，循环一次没跑，血量没变，断言挂。受伤脸/失衡本身都发生过。

### 改法（增量判断，只动测试）

```csharp
// 1722 行 float bossHp0 = boss.Hp; 之后补基线
int stagger0 = boss.StaggerCount;
int hurt0 = boss.HurtFaceCount;
Debug.Log($"[Slice] boss hurt entry hp={bossHp0:F0}"
    + $" stagger={stagger0} hurtFace={hurt0} down={boss.IsDown}");
// 1723 行循环条件改增量
for (int i = 0; i < 8 && boss.StaggerCount <= stagger0
         && !boss.IsDown; i++)
// 1734-1736 断言改增量
Check("boss hurt face + poise stagger",
      boss.Hp < bossHp0 && boss.HurtFaceCount > hurt0
      && boss.StaggerCount > stagger0);
```

注意：若进段时 Boss 已在失衡中，循环里打他可能不涨失衡计数，要等他起身（State 离开 Stagger/Down）再打；现有循环每下间隔 0.55s、最多 8 下约 5.6s，一般够等。若改完仍 FAIL，看 entry 日志：`stagger` 基线高且循环日志 `boss hit i` 出现但 poise 不动，说明失衡期打不出第二次失衡，循环上限放宽到 12 或等起身后再开始计数。

### 验收

改完跑一轮应稳定 PASS，且日志里能看到 `boss hit i` 至少一行（证明循环真跑了），不能再出现"循环零次"的假 PASS/假 FAIL。

---

## 六、手机 UI 长屏复验（任务 2，亲眼看图）

验收报告（MOBILE-UI-ACCEPTANCE-20261220.md）写的时候实机图还是 1920×1080，并把"没有当前版本长屏图"列为不放行主因。现在 `~/workspace/your_files/luoxiang2-unity3d/shots/` 里 `slice_37_touch_controls.png`、`slice_38_touch_weapon_swap.png`、`slice_56_tutorial_touch_guide.png` 已是 **2400×1080**（与用户手机 Redmi Note 12 Pro 同分辨率），本轮逐张亲眼看过。尺寸为图上目测（±15px）。

| # | 项 | 结果 | 证据 |
|---|---|---|---|
| 1 | 长屏不变形（原 M-UI1） | ✅ 已修 | 三张长屏图里暂停/闪避/跳/攻击/换人/摇杆底座**全部正圆**，人物背景比例正常，不再是旧图 `touch_ui_phone_old.png` 的整屏横向拉伸。 |
| 2 | 浮动摇杆 | ⚠️ 部分通过 | 左下大圆底座约 285px，38/56 摇杆头已偏移能动；但三张图底座位置完全相同，仍看不出"手指落哪摇杆出现在哪"的浮动特性，死区也看不出。37 里底座内仍叠横向胶囊轨道+白点（原 P2 未改），与 38/56 样子不一致。 |
| 3 | 按钮簇齐全 | ✅ 通过 | 右下闪避/跳/攻击、右侧换人头像、右上暂停齐全；38 里武器键（斜箭头圆钮，约 130px）出现在换人头像左下，37/56 未解锁时不出现，与"条件出现"记录一致。 |
| 4 | 武器栏只有一个格 | ⚠️ 通过有瑕疵 | 左上只有一个武器格，但仍只有约 50px、紧挨圆形铃铛图标，远看像第二格（原 P3 未改）。 |
| 5 | 按键尺寸 ≥140px（原 M-UI3） | ⚠️ 大幅改善，暂停/武器键临界 | 长屏目测：攻击约 210px、跳约 175px、闪避约 155px、换人约 155px，均达标；暂停约 130px、武器键约 130px，仍略低于 140px 下限。热区是否比可见图大，截图仍证明不了（touch layer 射线 FAIL 未定位前不能默认达标）。 |
| 6 | 安全区/刘海（原 M-UI2） | ❌ 仍没法确认 | 左上头像距边缘约 20px、右上暂停/铃铛贴边，仍看不到安全区内缩；没有挖孔模拟图/真机图。横屏挖孔压左上头像血条的风险还在。 |
| 7 | 按钮间距 | ⚠️ 部分通过 | 闪避与跳间隙仍小（约 10px 量级），56 里教程高亮圈套在跳键上、箭头指向明确，这点比旧图好。 |
| 8 | 无乱飘字 | ✅ 通过 | 三张图无伤害数字、无漂浮双语字；37/56 底部中央教程面板仍在（眼睛图标+下箭头，无文字），教程后是否消失仍无图证明（原 P5）。 |
| 9 | 遮挡战场 | ⚠️ 记录 | 38 里右侧敌人正被换人头像+武器键区域盖住一部分，按钮簇遮挡来敌是实景证据；摇杆底座半透明，能透看地面，这点好。 |

**复验结论**：原验收三个不放行点里，M-UI1 长屏拉伸**已修并有图证明**；M-UI3 尺寸**大半达标**，只剩暂停/武器键约 130px 临界；M-UI2 安全区**仍无证据**。手机 UI 仍不能整体放行，卡点收窄为：安全区内缩证据 + touch layer 射线真失败定位 + 暂停/武器键尺寸或热区数据。缺图清单沿用验收报告（挖孔模拟长屏图、摇杆两落点图、中文界面、设置界面、教程结束图），其中"长屏战斗触屏图"一项已补齐可划掉。

注：三张图底部都有 Development Console 的 FMOD 报错条和 "Development Build" 水印，是开发包截图的正常现象，不算 UI 问题；但正式交付截图前应关掉，免得用户误会。

---

## 七、给工人A的执行顺序（照此改，一轮跑完定性）

1. 先加三条子项日志（一、二、三节），**不改断言、不改游戏逻辑**。
2. 同一轮顺手改两条假失败（四、五节，只动测试）。
3. 跑一轮完整自动测试（全新存档），按各节判读表定性：真失败进修复队列，测试问题改测试，音效被丢/断言公式过期单独标注不许再写"时序波动"。
4. 日志行保留在测试里（`[Slice]` 前缀与现有日志一致），以后回归挂了能直接看子项，不用再派一轮分诊。
