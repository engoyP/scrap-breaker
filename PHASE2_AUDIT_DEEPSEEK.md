# Phase 2 系统白模边界漏洞与质量审核报告（DeepSeek · QA & Edge-Case Auditor）

> **审核对象**：`D:\Program Filme\GAME\UnityProject\Assets\_Project\Scripts\Phase2\` 下全部 Phase 2 C# 文件（7 个纯逻辑核心文件 + 1 个运行时文件）及 `Assets\_Project\Scripts\Editor\Phase2SceneBuilder.cs`（共 9 个 C# 文件），并核对 `UnityProject\tools\tests\Phase2Rules.cs`
> **对照基准**：`D:\Program Filme\GAME\GDD.md` §6（道具/压缩/元素/自动化）、§8（事务/存档/性能）、§9 Stage 2（系统白模）；`TEAM_WORKFLOW.md` Phase 2 审核要点；`ArtAudio\ART_AND_AUDIO_SPEC.md`（视觉/音频总线与场景规范）
> **审核方式**：全量逐行静态审计 + 守恒/边界不变量推演 + 场景生成脚本几何核验。**未修改任何 C# 文件**，仅写入本报告。
> **验证限制**：当前工作区仍没有 `Assets/_Project/Generated/`、`Assets/_Project/Scenes/` 与 `.meta` 文件；本次未在 Unity Editor / 独立 Player / Profiler 中实机执行 Phase 2 场景构建、存档读写或 60 秒性能压测。`Phase2Rules.cs` 的 40 条断言为 Antigravity 已执行结果，本报告对其覆盖面另行审计（见 P2-13）；运行时与 Windows 文件行为以代码路径推导为准。

---

## 0. 审核结论摘要

| 等级 | 数量 | 说明 |
| :--- | :---: | :--- |
| **P0（Blocker）** | **1** | 全新开局把 `wallet` 与 `soldBaseValue` 同时设为 2500，违反 `Phase2SaveSnapshot.Validate` 的物值守恒（`accountedVal == paidVal`），任何自动/手动保存都会抛出 `InvalidDataException` 并持续失败 —— Phase 2 存档/读档在正常新局中完全不可用 |
| **P1（Severe）** | **8** | 1) Phase2RuntimeBootstrap/核心服务每帧多处堆分配（违反 0 B GC）；2) 锁定/死亡部件的酸/霜计时器冻结，锁定泰坦核心可“存”满额状态到解锁后生效；3) 从 `.bak` 恢复后首次保存会把损坏主档覆盖进 `.bak`，丢失唯一有效备份；4) `Phase2SceneBuilder` 对所有部件只加默认 1m BoxCollider，高模型命中/瞄准失效；5) 无人机往返未强制 30 秒下限，实际约 15 秒即可交付；6) 泰坦核心解锁播报/音效永远不触发（`wasUnlocked` 取值时机错误）；7) 同父物件共享预算 + 按 ID 排序导致 C4/重击主目标被溅射目标抢走预算（泰坦外甲左右不对称伤害）；8) 场景无围栏且无坠图重生，玩家可走出地板无限下坠且存档不校验位置 |
| **P2（Suggestion）** | **14** | 见第 4 节（含酸施放等级未使用、父预算按乘前原始伤害计算、多枚 C4 同帧解锁泄漏、存档校验盲区与篡改面、失败/退出保存处理、报价取整、射线与所有权边界、压缩/ID 加固、300 代理近区优先、Editor/美术音频规格、Stage 2 范围差距与测试缺口等） |

**门禁建议**：**P0-01 为硬阻断，必须立刻修复后才可声称 Phase 2 存档/读档可用**。核心纯逻辑（压缩不重入、槽位向上取整、不可拆分包跳过、酸/霜/弱点 2.0× 封顶、酸+穿甲不叠两级、C4 目标已毁的 fallback、单体批次内泰坦核心后置解锁、同帧玩家→载具→无人机优先级与原始件守恒）经推演**逻辑成立**；但 P1 中每帧 GC、状态计时器冻结、备份覆盖、场景碰撞/坠落地板和无人机速率均会在实机试玩或压测中直接暴露。建议 P0/P1 修复后由 DeepSeek 复审，再交 Antigravity 做视听验收。

---

## 1. 发现总表

| ID | 等级 | 类别 | 标题 | 关键位置 |
| :--- | :---: | :--- | :--- | :--- |
| P0-01 | **P0** | 存档/守恒 | 新局初始资金 `wallet=2500` + `soldBaseValue=2500` 导致物值守恒恒不成立，所有 Phase 2 保存被 Validate 拒绝 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:149-151,265-269`；`Phase2\Core\Phase2EconomyAndSave.cs:159-160,184-201`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:38-41` |
| P1-01 | **P1** | GC/性能 | 每帧多处 `new List`/`new HashSet`（含空列表也分配），违反 0 B GC 与性能预算 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:232-233,262,313,418,439`；`Phase2\Core\DamageAndGadgets.cs:187`；`Phase2\Core\HaulerDroneSystem.cs:88,133` |
| P1-02 | **P1** | 元素/泰坦 | `TickAcidStatuses` 在 `isLocked` 时提前跳过，酸/霜计时完全不流逝；Cryo/Acid 又可施加到锁定核心，状态被“存”到解锁后触发 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:285-300,311-334`；`Phase2\Core\ElementalStatus.cs:65-88` |
| P1-03 | **P1** | 存档/备份 | 从 `.bak` 恢复后（无 recovering 标记）首次 Commit 用 `File.Replace(temp, save, backup)` 把损坏主档覆盖进 `.bak`，丢失有效备份 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:8-85,52-55,61-70` |
| P1-04 | **P1** | 物理/命中 | `Phase2SceneBuilder` 对所有部件只加默认 1m×1m×1m 根 BoxCollider，未按渲染包围盒设置，高模型身体无碰撞体，射线命中/C4 贴附不可靠 | `Editor\Phase2SceneBuilder.cs:129-143`（`:134`） |
| P1-05 | **P1** | 无人机/经济 | `ComputeReturnDuration` 最短仅 15 秒（半程），近处往返约 15–17 秒，违反 GDD「每台每趟 8 格、最短 30 秒」速率上限 | `Phase2\Core\HaulerDroneSystem.cs:37,42-47,102-112,139-152,226-232` |
| P1-06 | **P1** | 泰坦/反馈 | `ResolveBatch` 已先 `RefreshUnlockAfterBatch()` 解锁核心，`HandleDamageResults` 再取 `wasUnlocked` 恒为 true，核心解锁音效与Status横幅永不触发 | `Phase2\Core\DamageAndGadgets.cs:133-134`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:336-371`（`:340,365-370`）；`Phase2\Core\BreakerAndTitan.cs:147-153` |
| P1-07 | **P1** | 伤害预算/Titan | `ResolveBatch` 按 `part.id` 升序处理候选，父物件共享预算下溅射/震荡候选可先耗尽预算，主目标高伤被截断（C4 贴泰坦 19 号板仅 598 而非 900） | `Phase2\Core\DamageAndGadgets.cs:96-131,203-256`；`Phase2\Core\BreakerAndTitan.cs:16-55`；`Editor\Phase2SceneBuilder.cs:155-167` |
| P1-08 | **P1** | 物理/状态 | 场景地板 110×120 无围栏，运行时无坠图重生；玩家可走出边界无限下坠，存档 Validate 不校验位置，可能永久软锁 | `Editor\Phase2SceneBuilder.cs:53-58`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:169-263`；`Phase2\Core\Phase2EconomyAndSave.cs:144-224` |
| P2-01 | P2 | 元素 | 酸 `acidCasterLevel` 只写/校验不使用，未实现「酸 tick 使用固定施放等级」；刷新取 Max；`Valid` 允许生效中 delay=0 及无上界等级 | `Phase2\Core\ElementalStatus.cs:27,38-45,90-104`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:311-333` |
| P2-02 | P2 | 伤害预算/GC | 父物件预算按乘前原始伤害扣减，Cryo/弱点 2.0× 可使实际最终伤害突破父预算；`ResolveBatch` 每批 new List/HashSet/Dictionary 且原地排序调用方列表；空候选提前 return 跳过解锁刷新 | `Phase2\Core\DamageAndGadgets.cs:85-137`；`Phase2\Core\ElementalStatus.cs:55-62` |
| P2-03 | P2 | C4/Titan | 多个 C4 同帧在 `TickCharges` 内逐个 `Detonate`，首枚若击破最后外甲并解锁核心，后续 C4 可同帧把解锁核心作为溅射目标 | `Phase2\Core\DamageAndGadgets.cs:181-201,203-256` |
| P2-04 | P2 | 存档校验 | `Validate` 未校验布局版本/种子/next* 计数器/多种 ID 唯一性/模板不可变字段/所有权/容量/位置/泰坦完整结构/胜利一致性；`protoTitan` 为 null 时跳过校验并在运行时 NRE；部分字段可触发 NRE | `Phase2\Core\Phase2EconomyAndSave.cs:122-224`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:128-134` |
| P2-05 | P2 | 存档运行时 | 无 `OnApplicationQuit/Pause` 保存；`Commit` 异常在 `LateUpdate` 未捕获且 `dirtyAt` 不重置会逐帧刷异常；主/备均坏时 `Start` 未捕获异常无失败提示；F5 先提示“已保存”后提交；`.tmp` 失败不清理 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:38-85,128,255-269` |
| P2-06 | P2 | 报价取整 | `SellInventory` 普通/精件分项各自 floor 再相加，可能比 GDD「整批向下取整」少 1；精件/混合报价无测试 | `Phase2\Core\Phase2EconomyAndSave.cs:92-117` |
| P2-07 | P2 | 射线/交互 | `RaycastPart` 无 LayerMask/Trigger 忽略（可能自碰玩家胶囊）、可返回 hp≤0 部件、无命中时对 12m 道具仍回退 4m 点、无弱点检测；运行时 `ownsBreaker` 不门控工具 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:187-206,271-309,374-392` |
| P2-08 | P2 | 运行时功能 | `BuyBreaker/BuyGadget` 无 UI 入口、注释 R 补给未实现、第二架无人机仅靠 B 且无提示、黑洞/Cryo/Acid 空放仍消耗道具、初始赠礼与 `ownsBreaker` 记账不清；C4/其它道具模型未实例化 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:208-229,271-309`；`Phase2\Core\Phase2EconomyAndSave.cs:27-90` |
| P2-09 | P2 | 压缩/ID 加固 | `ScrapBatch.CreateLoose` 可创建非法批次；`BatchInventory.Valid` 不查重复 batchId；`nextBatchId/nextPileId/nextChargeId/nextDroneId` 不校验大于既有最大 ID；黑洞 >30 原始件生成多颗球与 GDD「吸成一颗」语义差异 | `Phase2\Core\ScrapBatch.cs:114-119,180-193`；`Phase2\Core\CompressionService.cs:39-82`；`Phase2\Core\Phase2EconomyAndSave.cs:127-130` |
| P2-10 | P2 | 视觉代理/CPU | 地面堆代理仅取列表前 300 个而非「近区优先换入」；`droneViews` 不清理；`SyncVisualsFromState` 每帧全量遍历并分配 | `Phase2\Runtime\Phase2RuntimeBootstrap.cs:394-443`（`:417-424,439-442`） |
| P2-11 | P2 | Editor/美术音频 | Phase2 构建不更新 `EditorBuildSettings.scenes`、NewScene 前不提示保存；Cryo/Acid/BlackHole 模型与 4 个新 SFX 未使用；裸 AudioSource 无 Mixer 组；无 MasterCeiling/天空盒/后处理 Volume/SSAO/Bloom/Hub 碰撞体；无 Phase 2 Validate 菜单 | `Editor\Phase2SceneBuilder.cs:19-33,35-50,53-58,61-87,103-123,174-176`；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:481-484` |
| P2-12 | P2 | 范围/Stage2 | GDD §9 Stage 2 要求的双相邻区/切区、载具下车与召回、60 秒压测场景未实现；无人机上限 2 而非 4 | `Editor\Phase2SceneBuilder.cs:52-58,145-167`；`Phase2\Core\Phase2EconomyAndSave.cs:17-20` |
| P2-13 | P2 | 测试覆盖 | `Phase2Rules` 未覆盖新局初始经济合法快照（会直接暴露 P0）、SaveFileManager 备份回退后再提交、锁定态计时器、C4 父预算主目标优先/多 C4、无人机 30s 下限、精件/混合报价、载具优先级、maxRawItems、非法/空压缩、运行时 GC | `tools\tests\Phase2Rules.cs:15-269` |
| P2-14 | P2 | 物理/状态加固 | 出口/射线/代理/存档浮点阈值边界：`ThresholdMask` 精确浮点回读、`acidRemaining == 0f` 精确比较、`ApplyCryo/Acid` 自定义时长超出 Valid 上限、`ApplyRawHit` NaN 保护等 | `Phase2\Core\DamageAndGadgets.cs:32-38,46-64`；`Phase2\Core\ElementalStatus.cs:33-45,90-104`；`Phase2\Core\Phase2EconomyAndSave.cs:193` |

---

## 2. P0（Blocker）详细发现

### P0-01 新局初始经济不满足物值守恒，Phase 2 任何保存都会被 `Validate` 拒绝

- **文件/行号**：
  - `UnityProject\Assets\_Project\Scripts\Phase2\Runtime\Phase2RuntimeBootstrap.cs:136-157`（新局初始化），关键行：
    - `:149` `state.economy.ownsBreaker = true;`
    - `:150` `state.economy.wallet = 2500;`
    - `:151` `state.economy.soldBaseValue = 2500;`
    - `:152-155` 初始各道具 ×2
  - `UnityProject\Assets\_Project\Scripts\Phase2\Core\Phase2EconomyAndSave.cs:144-224`（`Phase2SaveSnapshot.Validate`）：
    - `:149` 校验 wallet/soldRaw/soldBase/soldBonus 非负
    - `:150` `soldBonusValue <= soldBaseValue * 40%`
    - `:151` `wallet + spentTotal == soldBaseValue + soldBonusValue`（现金不变量，新局恰好成立：2500 = 2500）
    - `:159-160` `accountedRaw = soldRawCount + bag + cargo`；`accountedVal = soldBaseValue + bag + cargo`
    - `:184-201` `paidRaw/paidVal` 只统计被拆部件已兑现的件数与价值（新局全满血 `paidMask=0` → `paidRaw=0, paidVal=0`），`:201` 要求 `accountedRaw == paidRaw && accountedVal == paidVal`
  - `Phase2RuntimeBootstrap.cs:38-41`（`Phase2SaveFileManager.Commit`）：`if (!snapshot.Validate(template)) throw new InvalidDataException("Refused to write invalid Phase 2 snapshot.");`
  - `Phase2RuntimeBootstrap.cs:265-269`（`LateUpdate` 到期即 `Commit`，无 try/catch）
- **根因与影响**：
  - 新局把 `soldBaseValue` 设为 2500 以配平 `wallet + spentTotal == soldBaseValue + soldBonusValue`，但 `Validate` 同时要求 `soldBaseValue` 是**已拆部件兑现价值**的一部分（货物守恒：`soldBase + bag + cargo + piles + droneCargo == sum(paid * unitPrice)`）。
  - 新局没有拆任何部件，`paidVal = 0`，而 `accountedVal = 2500`，`:201` 必然返回 `false`。**此后无论玩家拆多少部件、卖多少货、买多少无人机，`accountedVal` 始终比 `paidVal` 多 2500（初始 `soldBaseValue` 不会被扣除），因此整个新局的每一次 `Commit` 都必然失败。**
  - `Commit` 在写文件之前就抛异常（`:40-41`），`.tmp/.json/.bak` 均不会产生；`dirtyAt` 在 `Commit` 末尾（`:57`）才复位，于是 `IsDue` 持续为 true，`LateUpdate` **每帧重复抛 InvalidDataException**（Unity 日志刷屏、性能拖累），F5/自动保存全部无效，Phase 2 读档/继续游戏不可用。
  - `Phase2Rules.cs:231-268` 的存档测试直接 `new Phase2SaveSnapshot()`（wallet=0、soldBaseValue=0）构造快照，没有覆盖 `Start()` 的新局状态，所以 40 条断言全部通过也发现不了此 P0。
- **复现步骤**：
  1. 在 Unity 中新建/打开 `Phase2_Proto` 场景进入 Play（无 `phase2_proto.json`，走新局分支 `:136-157`）。
  2. 按 `F5` 请求保存；或拆任意部件/售卖任意背包/买无人机后等待 3 秒自动保存。
  3. 观察 Console：`Phase2SaveFileManager.Commit` 抛出 `InvalidDataException: Refused to write invalid Phase 2 snapshot.`；`persistentDataPath` 下没有生成 `phase2_proto.json`。
  4. 之后每帧 `LateUpdate` 继续抛同类异常（`dirtyAt` 未被清除）。
  5. 纯逻辑验证：`state` 为新局状态时 `state.Validate(authoredTemplate)` 返回 `false`；打印 `accountedVal=2500, paidVal=0`。
- **修复建议**：
  1. **为初始资金增加显式字段**（如 `Phase2Economy.initialCapital` 或 `startingGrant`），新局设 `initialCapital = 2500`、`wallet = 2500`、`soldBaseValue = 0`、`spentTotal = 0`；现金不变量改为 `wallet + spentTotal == initialCapital + soldBaseValue + soldBonusValue`。
  2. 货物守恒保持 `accountedRaw == paidRaw && accountedVal == paidVal`（初始资金不是废品价值，不进入 `accountedVal`）。
  3. 若不想改 schema，至少把 `soldBaseValue` 拆成 `startingCash` 与 `soldBaseValue`，并在新局/存档/校验/HUD 统一使用；**不要**简单把 `soldBaseValue` 置 0 而不改现金不变量（否则 `:151` 失败）。
  4. 如果初始的 `ownsBreaker=true`、各道具 ×2 是“起始礼包”，建议同样用显式 `starterKit`/`initialGadgetCounts` 记账，避免未来校验 `spentTotal` 与所有权时再次矛盾。
  5. `LateUpdate` 中对 `Commit` 加 try/catch，失败时保留 `dirtyAt` 并限频重试/显示错误，避免逐帧异常刷屏（见 P2-05）。
  6. 回归：新增 `Phase2Rules` 用例构造与 `Start()` 完全一致的新局状态（含 `initialCapital=2500`、全部部件满血、核心锁定），断言 `snapshot.Validate(template) == true`，并断言经一次拆解/售卖/无人机交付后仍为 true。Unity 侧新增 `Validate Phase 2` 在 Play 前检查新局快照可保存。

---

## 3. P1（Severe）详细发现

### P1-01 Phase2 运行时与核心服务每帧多处堆分配，违反 0 B GC 目标

- **文件/行号**：
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:232`（`TickAcidStatuses(dt)`）→ `:313` `var acidCandidates = new List<DamageCandidate>();` **每帧无条件分配**（即使无任何酸状态）。
  - `:233`（`C4Service.TickCharges(...)`）→ `Phase2\Core\DamageAndGadgets.cs:187` `var allResults = new List<DamageResultItem>();` **每帧无条件分配**（即使 `activeC4s.Count == 0`，在 `:188` 判断之前就已 new）。
  - `:246`（`HaulerDroneService.TickDrones(...)`）→ `Phase2\Core\HaulerDroneSystem.cs:133` `var ordered = new List<HaulerDroneState>(drones);` **每帧无条件分配**（即使 `drones.Count == 0`，`dt` 判断在 `:130`，列表 new 在 `:133`）。
  - `:238`（`RunSameFrameCollection`）→ `Phase2\Core\HaulerDroneSystem.cs:88` `var ordered = new List<HaulerDroneState>(drones);` 每帧在 `drones.Count > 0` 时分配。
  - `:262`（`SyncVisualsFromState()`）→ `Phase2RuntimeBootstrap.cs:418` `var activeIds = new HashSet<int>();`、`:439` `var toRemove = new List<int>();` **每帧无条件分配**。
  - `HaulerDroneSystem.cs:181` `piles.Sort(delegate(...))` 每帧对 `groundPiles` 排序（CPU；无捕获 lambda 通常缓存委托，但排序在空/无近堆时仍做 O(n log n)）。
  - 事件路径额外分配：`PneumaticBreakerLogic.Strike/GroundSlam` 每次点击 new `List<DamageCandidate>` + `ResolveBatch` 内 new `List<DamageResultItem>`/`HashSet<int>`/`Dictionary<int,float>`（`DamageAndGadgets.cs:93,104,105`）；`C4Service.Detonate` new candidates/neighbors/results；`HandleDamageResults` 每掉落 new `GroundPile2`/`ScrapBatch`/`ScrapSubBatch`；`SyncVisualsFromState` 新代理 `Instantiate`/`Destroy`；`LateUpdate` 每 3 秒/紧急保存 new JSON 字符串（`Phase2RuntimeBootstrap.cs:43-50`）。
- **问题与影响**：
  - 注释 `Phase2RuntimeBootstrap.cs:117` 声称「Cached HUD strings to minimize per-frame GC allocations」，HUD `OnGUI` 确实做了字符串缓存（正向确认），但 `Update`/核心服务每帧至少 5 次集合分配（空酸/空 C4/空无人机时仍然发生：2 个 List + 1 个 HashSet + 2 个 List），每帧数百字节，常态站立/行走即有 GC Alloc，直接违反 GDD §8「常态拆解与拾取 0 B GC/帧」与 Phase 2 性能门禁。
  - `SyncVisualsFromState` 每帧全量遍历部件/无人机/地面堆并维护集合，地面堆多时 CPU 也偏高；且它每帧与 `OnGUI` 的 `RemainingOuterPlates`/`UsedSlots` 叠加。
- **复现步骤**：
  1. 进入 `Phase2_Proto` Play，不买无人机、不使用任何道具，仅站立/行走。
  2. Profiler → CPU Usage / Hierarchy 勾选 `GC.Alloc`，查看 `Phase2RuntimeBootstrap.Update`、`TickAcidStatuses`、`C4Service.TickCharges`、`HaulerDroneService.TickDrones`、`SyncVisualsFromState`。
  3. 可观察到每帧持续分配：`List<DamageCandidate>`、`List<DamageResultItem>`、`List<HaulerDroneState>`、`HashSet<int>`、`List<int>`。
  4. 再购买 1～2 架无人机并站在堆附近采集，`RunSameFrameCollection` 每帧额外 new `List<HaulerDroneState>`，`CollectNear` 每帧排序 `piles`。
- **修复建议**：
  1. **核心服务减少空载分配**：`C4Service.TickCharges` 在 `activeCharges == null || activeCharges.Count == 0` 时直接 return 共享空结果（或改为向调用方传入可复用结果列表）；`HaulerDroneService.TickDrones` 在 `drones == null || drones.Count == 0` 时直接 return 0，并把有序列表缓存/复用；`HaulerDroneService.RunSameFrameCollection` 复用成员 `List<HaulerDroneState> orderedDrones`（`Clear` 后 Add，仅在需要排序时排序，`Count <= 1` 跳过排序）；`CollectNear` 不再每帧 `piles.Sort`，改为维护按 `pileId` 排序的 `groundPiles` 或在增删/加载时排序一次。
  2. **运行时复用缓冲**：`Phase2RuntimeBootstrap` 增加成员 `readonly List<DamageCandidate> acidCandidates = new ...`、`readonly HashSet<int> activePileIds`、`readonly List<int> pileRemoveBuffer`、`readonly List<DamageResultItem> c4Results` 等，每帧 `Clear()` 复用；`TickAcidStatuses` 仅在有 `ticks>0` 时才填充候选；`SyncVisualsFromState` 改为事件驱动（部件破坏/掉落增删/无人机购买/交付时同步）或至少复用集合、在无变化帧跳过。
  3. **事件路径也减分配（P2 目标）**：`DamageBatchResolver` 复用成员 `seenParts`/`parentRemaining`/结果列表；`PneumaticBreakerLogic` 复用候选列表并避免原地 Sort 调用方列表；`HandleDamageResults` 池化 `GroundPile2/ScrapBatch` 或预分配；`Save` 的 JSON 在低峰/后台执行。
  4. 回归：独立 Player 在常态行走/拆解/拾取/无人机在途场景下 Profiler Recorder `GC.Alloc == 0 B/帧`；至少保证空载/常态无每帧集合分配。

---

### P1-02 锁定/死亡部件上的酸/霜计时器冻结；锁定泰坦核心可把满额状态“存”到解锁后生效

- **文件/行号**：
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:311-334`（`TickAcidStatuses`）：
    - `:317` `if (p.hp <= 0f || p.isLocked) continue;`
    - `:318` `int ticks = p.status.Tick(dt);` —— **在 locked/dead 时根本不会执行，Cryo/Acid 计时冻结**
    - `:321-327` 仅对非 locked、非死亡部件的 ticks 生成 `DamageCandidate`
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:285-300`（`UseActiveGadget` 施加 Cryo/Acid）：
    - `:288` Cryo 条件 `if (state.parts[i].hp > 0f && Distance(...) <= 4.5f)` —— **未排除 `isLocked`/泰坦核心**
    - `:296` Acid 条件 `if (state.parts[i].hp > 0f && Distance(...) <= 5.0f)` —— 同样未排除 `isLocked`
  - `Phase2\Core\ElementalStatus.cs:65-88`（`Tick` 本身可正常推进锁定目标，但运行时未调用）
  - `Phase2\Core\DamageAndGadgets.cs:25,48-56`（`EffectiveHardness`/`ApplyRawHit` 对 Titan/locked 的免疫逻辑正确，问题不在伤害减免而在计时）
- **根因与影响**：
  - 泰坦核心在 3 块外甲存活期间 `isLocked = true`（`ProtoTitanSystem.SyncLocksFromPartHp`），但 `UseActiveGadget` 的 Cryo/Acid 范围循环只检查 `hp > 0`，不检查 `isLocked`。玩家可对锁定核心喷液氮/丢强酸。
  - `TickAcidStatuses` 对所有 `isLocked` 部件在调用 `status.Tick(dt)` 之前 `continue`，因此施加到核心的 `cryoRemaining=8s`、`acidRemaining=6s`、`acidNextTickDelay=1s` **在锁定期间完全不减少**。
  - 当 3 块外甲全部拆毁、核心解锁后，核心立刻带着完整的 8 秒脆化和 6 秒酸出场：接下来钝击/爆炸获得完整 +40%（且可与弱点 +60% 叠到 2.0×），酸会从解锁时刻重新开始 6 次 tick（45×6 伤害），即使它是在 10 秒甚至更久之前被喷上的。这违反了 GDD §6「酸区与酸/霜状态按剩余时间恢复」「状态到期恢复原硬度」与时间一致性；玩家可以预先把状态“存”在核心上，在解锁瞬间爆发。
  - 同一逻辑也让**任何进入 locked 的部件**（以及 hp≤0 的死亡部件）上的 Cryo/Acid 永久冻结；死亡部件虽然不再受伤，但其状态会随存档永久保留且不衰减，`Valid` 也允许（P2）。
- **复现步骤**：
  1. Play 进入 Phase 2 场景，保持 3 块泰坦外甲存活（核心 `isLocked=true`）。
  2. `Q` 切到液氮/强酸，对准锁定核心中心（`RaycastPart` 不排除 locked，返回核心；或站在核心 4.5/5.0m 内直接按 `G`）喷 Cryo、丢 Acid；可看到状态施加成功（若调试输出 `status` 可见 `cryoRemaining=8, acidRemaining=6`）。
  3. 等待 >10 秒（期间不拆外甲）；检查核心 `status.cryoRemaining` 仍为 8、`acidRemaining` 仍为 6、`acidNextTickDelay` 仍为 1（未 decays）。
  4. 拆毁全部 3 块外甲解锁核心；随后用气动锤/爆炸攻击核心：第一击即带 +40% Cryo 加成；接下来 6 秒每秒触发酸 tick 45 伤害（`TickAcidStatuses` 此时开始处理核心）。
- **修复建议**：
  1. **计时与是否可受伤解耦**：在 `TickAcidStatuses` 中先对所有 `hp > 0` 部件调用 `p.status.Tick(dt)`（包括 locked 部件）；仅在 `!p.isLocked && ticks > 0` 时加入 `acidCandidates`。死亡部件可按设计清零状态或仍让计时器流逝（若清零，`HandleDamageResults` 在 broke 时调用 `status = new ElementalStatusState()` 并确保 `Validate` 允许）。
  2. **施加状态时决定是否允许锁定目标**：若设计不允许对锁定核心施加酸/霜，在 `UseActiveGadget` 的 Cryo/Acid 循环增加 `!state.parts[i].isLocked` 判断；若允许施加，则必须保证上述计时照常流逝。两者都应写进测试。
  3. 在 `ElementalStatusState` 增加明确的 `AdvanceTimers(dt)` 或让 `Tick` 不依赖是否可受伤；避免调用方跳过整个 `Tick`。
  4. 回归：新增测试：对 locked 部件 ApplyCryo/Acid → Tick(9s) → 状态应已过期；解锁后不应获得冻结的 +40%/酸 tick。存档/读档后计时也保持一致。

---

### P1-03 从 `.bak` 恢复后的首次 Commit 会覆盖有效备份（Phase 2 备份保护缺失）

- **文件/行号**：
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:8-85`（`Phase2SaveFileManager`）：
    - `:61-70` `Load`：`var primary = TryRead(savePath,...); if (primary != null) return primary; var backup = TryRead(backupPath,...); if (backup != null) return backup;` —— **没有任何 `recoveredFromBackup` 状态**
    - `:38-59` `Commit`：`:52-53` `if (File.Exists(savePath)) File.Replace(tempPath, savePath, backupPath, true);` —— 无论主档是否刚从损坏状态恢复，都把当前主档移入 `backupPath`
  - 对照 Phase 1 `Save\SaveManager.cs:12,27,43`：有 `recovering` 字段，恢复后 Commit 传 `null` 备份名以保留原 `.bak`。
- **根因与影响**：
  - 场景一：主档损坏、`.bak` 有效。`Load` 返回 `.bak`（成功恢复），但丢弃了「来源是备份」的信息。
  - 玩家继续游戏触发第一次 `Commit`：`File.Replace(temp, savePath, backupPath, true)` 会用**当前损坏的主档**覆盖掉 `backupPath`（ReplaceFile 会把旧目标文件移动为备份文件）。新主档虽然有效，但 `.bak` 已变成损坏文件。
  - 若之后新主档因断电/崩溃/被杀毒软件截断而损坏，下次启动主档无效、备份也是损坏的旧主档，`Load` 抛出 `InvalidDataException`（`:67-68`，且 `Start` 未捕获，见 P2-05），玩家数据彻底丢失。
  - 这直接违反 GDD §8「同目录临时文件关闭后替换正式档，保留上一份有效备份」——备份在恢复后的第一次保存就不再有效。
- **复现步骤**：
  1. 正常游戏产生至少两次有效保存：主档 `phase2_proto.json` = 版本 A，`.bak` = 版本 B（先确认 `.bak` 是有效 JSON 且 `Validate` 通过）。
  2. 把主档写坏（例如内容改为 `{` 或截断）；保留 `.bak`。
  3. 重新 Play：`Start → saveManager.Load` 主档失败、`.bak` 成功，游戏以版本 B 运行。
  4. 按 `F5`（或任意触发保存）：`Commit` 执行 `File.Replace(temp, savePath, backupPath, true)`。
  5. 退出后检查文件：`phase2_proto.json` 为新的有效档；`phase2_proto.json.bak` 内容等于步骤 2 的损坏主档，不再是版本 A/B。
  6. 再把新主档写坏并重启：主档无效、`.bak` 无效 → `InvalidDataException`，无法加载。
- **修复建议**：
  - `Phase2SaveFileManager` 增加 `bool recoveredFromBackup;`：在 `Load` 选中 `backupPath` 时置 true。`Commit` 时：
    - 若 `recoveredFromBackup == true` 且 `savePath` 存在：调用 `File.Replace(tempPath, savePath, null, true)`（或重载接受 null 的备份名）替换掉损坏主档且**不覆盖** `backupPath`；成功后清除标记。下一次正常保存再生成新的有效 `.bak`。
    - 若 `savePath` 不存在：`File.Move(tempPath, savePath)`，保留 `.bak`，同样清除标记。
  - 同时在 `Load` 时可选择把恢复事件/原因反馈给 UI（`Start` 捕获），并确保破坏主档不会被当作「上一份有效备份」；可在 Commit 前校验 `backupPath` 是否仍有效（低优先）。
  - 回归：新增文件级测试（可在临时目录用 JsonUtility/文件 API 或至少伪代码模拟）：主档损坏 + `.bak` 有效 → Load 返回备份 → Commit 后 `.bak` 仍为有效旧档；再次损坏主档仍能回退；`.tmp` 清理正常。

---

### P1-04 Phase2 场景所有部件仅附加默认 1m BoxCollider，目标命中与 C4 贴附不可靠

- **文件/行号**：
  - `Editor\Phase2SceneBuilder.cs:129-143`（`SpawnPart`）：
    - `:132-134` `var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f)); if (!go.GetComponent<Collider>()) go.AddComponent<BoxCollider>();`
    - **没有设置 `BoxCollider.center` / `BoxCollider.size`**
  - `Editor\Phase2SceneBuilder.cs:61-73`（`LoadModel`）：仅实例化模型并重设 `MeshRenderer.sharedMaterial`，不生成碰撞体
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:374-392`（`RaycastPart`）：依赖 `Physics.Raycast` 命中这些碰撞体后再比较 `partViewById`
  - 对照 Phase 1 `Editor\Phase1SceneBuilder.cs:366-383`：用 `GetComponentInChildren<MeshRenderer>().bounds` 设置 `box.center` 与 `box.size`，Phase 2 遗漏了这一步
- **根因与影响**：
  - 新加载的 GLB prefab（`Scrap_CarWreck`、`Scrap_SteelGirder`、`Titan_OuterPlate`、`Titan_Core`、`Tool_PneumaticBreaker` 等）根对象没有 Collider，`AddComponent<BoxCollider>()` 使用 Unity 默认值：`center=(0,0,0)`、`size=(1,1,1)`。Blender 资产导出时底部中心为原点（y=0），因此碰撞体只覆盖地面上下各 0.5m 的 1m 立方体。
  - 视觉模型远大于 1m（汽车长约 4m、高约 1.7m；钢梁/泰坦板/核心更高大），玩家用气动锤/道具瞄准模型胸部/头部时，射线会穿过无碰撞体的网格（或落到地面），`RaycastPart` 返回 `null`，左键 `PneumaticBreakerLogic.Strike` 根本不执行；C4 瞄准车身会落成地面 C4 而非贴附到部件；只有刻意瞄准底部 0.5m 小方块才可能命中。
  - `C4Service.Plant` 依赖 `target` 判定贴附目标；`UseActiveGadget` 的 `aimPos` 依赖 `hitPart.position`；命中盒过小会显著影响全部 Phase 2 交互与验收手感。
- **复现步骤**：
  1. 执行 `Scrap Breaker/Build Phase 2 Prototype`，打开 `Phase2_Proto` 场景，检查任一 `Scrap_CarWreck`/`Scrap_SteelGirder`/`Titan_OuterPlate` 的 Inspector：`Box Collider` 的 Center=(0,0,0), Size=(1,1,1)，且位于模型根部。
  2. Play，站在汽车正前方约 3m，准星对准车身中部（y≈1m）：按左键无 `sfxBreakerHit`、部件不掉血（`RaycastPart` null）。
  3. 将准星下压到车底/地面附近才命中；C4 瞄准车身中部会在地面位置生成世界 C4（`targetPartId=-1`），而非 `targetPartId=部件ID`。
- **修复建议**：
  - 在 `SpawnPart` 中替换默认 BoxCollider：
    ```csharp
    var renderer = go.GetComponentInChildren<MeshRenderer>(true);
    var box = go.GetComponent<BoxCollider>();
    if (!box) box = go.AddComponent<BoxCollider>();
    if (renderer != null) {
        var b = renderer.bounds;
        box.center = go.transform.InverseTransformPoint(b.center);
        box.size = go.transform.InverseTransformVector(b.size); // 无根缩放时等价于 b.size
    }
    ```
    或按每个 prefab 配置碰撞盒/使用 `MeshCollider`（注意性能/凸包）。
  - 场景构建后增加校验：对每个部件验证 `BoxCollider.bounds.size` 与 Mesh bounds 比例在合理范围；Play 前 `Phase2Validation` 检查命中测试。
  - 同时检查 `RaycastPart` 的 LayerMask（见 P2-07），避免玩家自身胶囊/地面/触发器干扰。

---

### P1-05 无人机往返未强制 30 秒最短周期，实际约 15 秒即可交付，突破 GDD 速率上限

- **文件/行号**：
  - `Phase2\Core\HaulerDroneSystem.cs:37-47`（常量与时长计算）：
    - `:37` `BaseRoundTripSeconds = 30f`
    - `:42-47` `ComputeReturnDuration(pickupPos, hubPos)`：`flightHalf = Math.Max(BaseRoundTripSeconds * 0.5f, dist / DroneCruiseSpeed); return flightHalf;`
    - `:39` `PickupSearchRadius=22`, `:38` `DroneCruiseSpeed=9`, `:40` `ArrivalRadius=1.6`
  - `:102-112`（`RunSameFrameCollection` 到达即取货并设 `returnRemainingSeconds = ComputeReturnDuration(d.position, hubPos)`）
  - `:139-152`（`TickDrones` 返程计时到 0 即交付）
  - `:226-232`（`MoveToward` 以 9m/s 移动）
  - GDD §6 明确：「无人机每台基础每趟 8 格、**最短 30 秒**，四台合计最多 64 格/分钟；返程时间还需覆盖地图距离。」
- **根因与影响**：
  - 代码把 `BaseRoundTripSeconds * 0.5f = 15` 当作返程单程最低时长；去程只是以 `DroneCruiseSpeed` 真实移动，近距离时去程只需 0.2～2 秒。于是**一次完整取货→交付周期 ≈ 去程时间 + 15 秒 ≈ 15.5～17 秒**，不是 30 秒。
  - 例：玩家站在距离回收站 3m 的堆旁，无人机位于玩家身侧（距堆 ≤1.6m），当帧即取货，`returnRemaining = max(15, 3/9)=15s`；`TickDrones(dt=15.1)` 即交付。每趟 8 格可在约 15 秒完成，单台吞吐 ≈32 格/分钟（GDD 单台上限 8 格/30 秒 = 16 格/分钟）；2 台即可达到约 64 格/分钟（相当于 GDD 4 台上限），若未来 MaxDrones 提升到 4 台则翻倍到约 128 格/分钟。
  - 同时 `ComputeReturnDuration` 对远距离只保证返程单程覆盖 `dist/9`，去程若从玩家附近出发也不足 15 秒，因此「最短 30 秒」在几乎整个 Phase 2 地图（Hub 到最远部件约 65m < 135m =9×15）都不成立。
- **复现步骤（纯逻辑，可加入 `Phase2Rules`）**：
  1. `var hub = new Vec3(0,0,0); var pickup = new Vec3(3,0,0);`
  2. `Assert(HaulerDroneService.ComputeReturnDuration(pickup, hub) == 15f)` —— 期望按「最短 30 秒每趟」应使完整周期 ≥30s。
  3. 构造 drone 位于 pickup、pile 位于 pickup、playerPos=pickup；调用 `RunSameFrameCollection` 取货后，`TickDrones(dt: 15.1f, ...)` 即在约 15 秒交付，`delivered > 0`；违反最短 30 秒。
- **修复建议**：
  - 将「往返 30 秒」作为**完整取货到交付的下限**，同时保留返程覆盖地图距离：
    - 为每架无人机记录一次出航/取货时刻（如 `tripStartTime` 或累计 `tripElapsed`，可由局内时间/`dt` 累积并随存档保存），取货时设置 `returnRemainingSeconds = Math.Max(dist / DroneCruiseSpeed, BaseRoundTripSeconds - outboundElapsed)`，并保证 `outboundElapsed` 至少计入从上次交付/出航起的真实时间；简单稳妥方案是取货时将返程计时设为 `Math.Max(dist / DroneCruiseSpeed, BaseRoundTripSeconds)` 或让去程强制至少15秒再加返程≥15秒，使完整周期≥30秒。
    - 若设计意图是「每次取货到交付最短30秒」，直接把 `ComputeReturnDuration` 下限改为 `BaseRoundTripSeconds`（30f），并把注释/测试同步。
  - 若期望去程+返程各占一半，则去程也应计时/保底15秒（`seekingMinRemaining`），总计≥30；无论哪种方案都需在存档中保存相应计时字段并加入 `Validate` 范围。
  - 回归：新增测试断言近点取货后 `TickDrones(15s)` 不交付、`TickDrones(30s)` 交付；记录单台每分钟最大吞吐 ≤ 8/30s 的 64 格/分钟总上限。

---

### P1-06 泰坦核心解锁的音效与 Status 横幅永不触发（解锁检测在批次提交后才取初始状态）

- **文件/行号**：
  - `Phase2\Core\DamageAndGadgets.cs:133-134`：`if (protoTitan != null) protoTitan.RefreshUnlockAfterBatch();` —— 在 `ResolveBatch` 返回前核心已解锁（`coreUnlocked=true`、`core.isLocked=false`）
  - `Phase2\Core\BreakerAndTitan.cs:147-153`：`RefreshUnlockAfterBatch` 内部 `SyncLocksFromPartHp` 更新 `coreUnlocked`，返回本次是否从 false→true，但运行时没有接收该返回值
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:336-371`（`HandleDamageResults`）：
    - `:340` `bool wasUnlocked = state.protoTitan.coreUnlocked;` —— **此时 `ResolveBatch` 已把核心解锁，`wasUnlocked` 恒为 true**
    - `:365` `if (!wasUnlocked && state.protoTitan.coreUnlocked) coreJustUnlocked = true;` —— 永远不成立
    - `:366-370` 对应的 `PlayClip(sfxTitanCoreUnlock)` 与 `ShowStatus("全部 3 块外甲已破除 · 泰坦核心已解锁！")` 成为死代码
  - 运行时调用链：`Update` LMB/RMB（`:190-205`）→ `PneumaticBreakerLogic.Strike/GroundSlam` → `ResolveBatch` 解锁；`Update` C4（`:233-234`）→ `C4Service` → `Detonate` → `ResolveBatch` 解锁；`TickAcidStatuses`（`:331-332`）同样。
- **根因与影响**：
  - `HandleDamageResults` 试图通过「调用前/调用后 `coreUnlocked` 变化」检测解锁，但 `ResolveBatch` 已提前完成解锁；结果 `coreJustUnlocked` 永远为 false。
  - 虽然核心锁本身（`ProtoTitanSystem`）功能正确（测试 `Phase2Rules.cs:172-197` 只断言 hp/`coreUnlocked`，未测运行时反馈），但试玩验收中的 `sfx_titan_core_unlock.wav`、解锁横幅永远不会出现，玩家得不到任何「外甲全破、核心可打」的反馈，直接影响 Phase 2 泰坦验收。
- **复现步骤**：
  1. Play，拆除 2 块泰坦外甲，保留最后 1 块。
  2. 用气动锤右键/左键/C4/酸摧毁最后 1 块外甲。
  3. 观察：`state.protoTitan.coreUnlocked` 变为 true、核心碰撞体可被击中，但没有 `sfxTitanCoreUnlock` 音效，也没有「泰坦核心已解锁！」横幅。
  4. 在 `HandleDamageResults` 处打断点/日志可确认 `wasUnlocked` 进入时已为 true，`coreJustUnlocked` 始终 false。
- **修复建议**：
  - 在调用伤害逻辑**之前**捕获 `bool wasUnlocked = state.protoTitan.coreUnlocked;` 并传入 `HandleDamageResults(results, wasUnlocked)`；或让 `DamageBatchResolver.ResolveBatch` 通过 `out bool coreJustUnlocked` / `ProtoTitanSystem.lastUnlockTriggered` 返回解锁事件（推荐，语义更内聚）。
  - `HandleDamageResults` 使用 `wasUnlocked` 由调用方传入，判断 `!wasUnlocked && state.protoTitan.coreUnlocked`；注意一轮 `TickCharges`/酸批次只播一次解锁事件。
  - 回归：新增运行时/逻辑测试断言首次解锁事件返回 true（或 `lastUnlockTriggered` 在本批次为 true、下一批次 false），并验证音效/横幅只触发一次。

---

### P1-07 父物件共享预算 + 按部件 ID 升序结算，溅射候选抢占主目标预算（C4/重击伤害不对称）

- **文件/行号**：
  - `Phase2\Core\DamageAndGadgets.cs:96-102`：`candidates.Sort(...)` 按 `part.id` 升序排序，**不区分主目标与溅射/震荡候选**
  - `:104-131`：`seenParts` 去重；`parentRemaining` 按 `parentObjectId` 共享预算；`:118-123` `appliedRaw = Math.Min(c.rawDamage, budgetLeft)`；伤害后 `parentRemaining[parent] = budgetLeft - appliedRaw`（**先处理的候选先花预算**）
  - `Phase2\Core\DamageAndGadgets.cs:203-256`（`C4Service.Detonate`）：主目标 candidate 与最多 2 个溅射 candidates 一起传入 `ResolveBatch(..., PrimaryDamage, Explosive, ...)` —— 主目标 900 与溅射共享父预算 900
  - `Phase2\Core\BreakerAndTitan.cs:16-55`（`PneumaticBreakerLogic.Strike`）：直接目标 190 与 3.5m 震荡候选共享 `maxDamagePerParent = PrimaryDamage * powerMultiplier`
  - `Editor\Phase2SceneBuilder.cs:155-167`：3 块 Titan 外甲与核心全部 `parentObjId = 900`
- **根因与影响**：
  - GDD §8 要求「按父物件共享预算」，但实现把父预算按候选排序先后消耗。候选排序键只有 `part.id`，主目标没有优先级。
  - 在 Phase 2 场景中，泰坦三块外甲（id 17、18、19）与核心（id 20）共享 `parentObjectId=900`。三块外甲彼此距离约 4.59m：
    - 在外甲 17（id 最小）贴 C4：候选按 id 排序为 17、18、19。17 是主目标，**先消耗 900**，18/19 预算为 0 → 17 受到完整 900。
    - 在外甲 19（id 最大）贴 C4：排序 17、18、19。17、18 先作为溅射目标各消耗约 `300 × falloff = 151`（距离 4.59m，`falloff = 1 - 4.59/6×0.65 ≈ 0.503`），共约 302；轮到主目标 19 时只剩约 598，**主目标伤害从 900 降到约 598**，同时 17、18 各掉约 151。同一枚 C4 贴在不同位置的板子上，对主目标伤害从 900 变 598，行为不一致。
  - 同理，`PneumaticBreakerLogic.Strike` 若直接命中共享父物件中 id 较大的部件，而半径内存在同父、id 更小的部件，震荡候选会先消耗 `PrimaryDamage*power` 预算，导致直接目标拿不到完整 190×power 的首击伤害（Phase 2 场景因外甲间距 >3.5m 只有特定布局/未来多部件物件会触发；Titan 的 GroundSlam 四部件共享预算同样受 ID 顺序影响）。
  - 这既破坏「高额单体 + 邻近溅射」的 C4 定位，也让伤害结果依赖部件 ID 分配顺序，属于确定性边界 bug。
- **复现步骤（纯逻辑，可加入 `Phase2Rules`）**：
  1. 构造 `o1={id:17,parent:900,hp:1800,...position:(0,0,62.65)}`、`o2={id:18,parent:900,...(2.295,0,58.675)}`、`o3={id:19,parent:900,...(-2.295,0,58.675)}`、核心 `{id:20,parent:900,isTitanCore,isLocked:true,hp:2800,position:(0,0,60)}`；绑定 `ProtoTitanSystem{outer={17,18,19},core=20}`。
  2. 调用 `C4Service.Plant(1, o3, o3.position)`，再 `C4Service.Detonate(charge, all, titan)`。
  3. 断言 `o3` 伤害为 900（当前实际约 598，因为 17、18 先消耗预算）；对比贴在 `o1` 上时 `o1` 伤害 900。修复后应保证主目标优先获得完整主伤，溅射按剩余预算（或主目标独立预算）结算；同步补充 Strike 直接目标优先测试。
- **修复建议**：
  - 给 `DamageCandidate` 增加 `bool isPrimary`（或 `priority`），`ResolveBatch` 排序时先 `isPrimary` 降序，再按 `part.id` 升序；或把主目标单独先于 AOE 候选结算，再对剩余预算处理 AOE（更贴合 GDD「按父物件共享预算」且主目标优先）。
  - 若设计希望多部件父对象（如泰坦）的总单次伤害固定 900，则至少保证主目标优先级稳定；更合理的是让 C4 主伤使用独立预算，AOE 使用另一份预算，按策划确认。
  - `PneumaticBreakerLogic.Strike` 标记直接命中候选为 `isPrimary=true`；`GroundSlam` 无主目标保持按 ID 稳定。
  - 回归：新增 C4 在 id17/id19 的对称测试；新增 Strike 主目标 id 最大且同父 sibling 在震荡半径内的测试，断言主目标获得完整基础伤害。

---

### P1-08 场景地板无围栏、运行时无坠图重生，玩家可走出边界无限下坠并保存非法位置

- **文件/行号**：
  - `Editor\Phase2SceneBuilder.cs:52-58`：地板 `Phase2_Paving` 位置 `(0,-0.25,38)`、缩放 `(110,0.5,120)` → 覆盖 x∈[-55,55]、z∈[-22,98]；**整个生成脚本没有创建任何 Barrier/边墙**
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:169-263`（`Update`）：只调用 `player.Walk(1f)` 并记录 `state.playerPos`，**没有类似 Phase 1 `GameBootstrap.cs:215` 的 `if (player.Position.y < -3) player.Place(spawn,0)` 坠图重置**
  - `Phase2\Core\Phase2EconomyAndSave.cs:144-224`（`Validate`）：**完全没有校验 `playerPos`/`trikePos` 的有限性、范围或安全点**
  - `Phase2\Runtime\Phase2RuntimeBootstrap.cs:179,299` 等：后续逻辑继续使用下坠中的 `playerPos`
- **根因与影响**：
  - Phase 2 场景没有 Phase 1 的四面围栏；玩家从最近边缘（例如从 z≈60 的泰坦区向东走约 40m 或向南走约 38m）就能走出地板。CharacterController 受重力持续下落（`FirstPersonController.Walk:42-44` 中 `vertical -= 19*dt`），没有任何重置或安全传送。
  - 玩家一旦跌出地板，将无限下坠、无法移动到任何部件/回收站、无法恢复游戏；`state.playerPos.y` 持续减小但仍通过 `Validate`（不检查位置），`F5` 可以把下坠位置写入存档，读档后继续下坠。属于可复现的软锁（Phase 2 场景内 10 秒内即可触发）。
  - GDD §5/§8 要求「坠出地图时玩家与车辆回安全站点」「加载校验位置」；Phase 2 场景与运行时应至少提供安全边界或重生点。
- **复现步骤**：
  1. Play，进入 `Phase2_Proto`；向最近的地板边缘外走（例如从据点向东沿 x 方向约 55m，或向北走到 z>98；泰坦区在 z≈60，向南走约 38m 即到 z=-22 边缘）。
  2. 走出地板后角色开始自由落体，y 持续为负，无法再接触任何地面/部件，无法回到据点。
  3. 按 F5：由于 P0-01 未修时保存先被拒；修复 P0 后快照会接受 `playerPos.y` 为大负数并写入；重启读档仍从空中下落。
- **修复建议**：
  - `Phase2SceneBuilder` 中围绕可行走区域添加静态碰撞围栏/边墙（类似 Phase 1 的 Barrier，layer 0 或专用层），并将可行走区域明确限定在部件/Hub 安全范围内。
  - `Phase2RuntimeBootstrap.Update` 增加坠图检测：`if (player.Position.y < -3f) { player.Place(safeHubSpawn, 0f); state.playerPos = ToVec3(player.Position); }`，并避免保存/拾取在坠落期间的非法位置；可重置 `player` 相机/速度。
  - `Phase2SaveSnapshot.Validate` 校验 `playerPos`（以及 `trikePos`）有限性、高度/地图边界；新增字段 `Phase2SaveSnapshot.playerPos` 应检查非 NaN/Inf 与合理范围，加载无效位置回退到 Hub 安全点。
  - 回归：走出边界自动回到安全点；保存/读档不保存非法位置；新增边界位置 Validate 拒绝测试。

---

## 4. P2（Suggestion）详细发现

### P2-01 酸的“固定施放等级”未实现：`acidCasterLevel` 只写/校验，不参与 tick 伤害或硬度；刷新与 Valid 边界不严谨

- **文件/行号**：`Phase2\Core\ElementalStatus.cs:27`（`acidCasterLevel`）、`:38-45`（`ApplyAcid` 取 `Math.Max`）、`:65-88`（`Tick` 不使用等级）；`Phase2\Runtime\Phase2RuntimeBootstrap.cs:311-333`（`TickAcidStatuses` 固定 `rawDamage = 45f * ticks`、`toolLevel=3`、`DamageType.AcidTick`）；`ElementalStatus.cs:90-104`（`Valid`）。
- **问题**：
  - GDD §6：「酸 tick 使用固定施放等级」。`ApplyAcid(casterLevel)` 保存了等级，但所有伤害/硬度/计时逻辑都未读取 `acidCasterLevel`：`TickAcidStatuses` 固定用 `rawDamage=45*ticks`、`ResolveBatch(..., 3, AcidTick, 180f, ...)`，即使以 `ApplyAcid(1)` 施加也按 Lv.3 结算；`EffectiveHardness` 也只按 `HasAcid` 降 1 级，与施放等级无关。当前 Phase 2 运行时只调用 `ApplyAcid(3)`，所以实机暂时看不出差异，但该字段与 GDD 规则处于“死数据”状态，后续酸道具分级/测试会出错。
  - 同类刷新取 `acidCasterLevel = Max(现有, 新)`，若先后用 Lv.3 再用 Lv.1 刷新，仍保留 Lv.3（是否应保留首次固定等级/取新等级需与 GDD 确认；至少应明确并测试）。
  - `Valid` 允许 `acidRemaining > 0` 且 `acidNextTickDelay == 0`（会多触发一次立即 tick）、`acidCasterLevel` 无上界、`acidRemaining` 仅与 6+0.01 比较；`ApplyAcid(casterLevel, duration>6)` 可产生随后无法通过 Valid 的状态；应统一 clamp/拒绝。
- **复现/验证**：
  1. 单元测试：对 part 调用 `ApplyAcid(1)`，`TickAcidStatuses`（或等价逻辑）仍按 Lv.3/45 伤害执行，`acidCasterLevel=1` 无任何效果。
  2. 构造 `acidRemaining=3, acidNextTickDelay=0, acidCasterLevel=3` 状态：`Valid==true`，下一次 `Tick(dt>0)` 立即产生一次额外 tick。
- **修复建议**：按施放等级表计算酸 tick 伤害与工具等效等级（例如 `acidTickDamage = base * acidCasterLevel` 或读取对应数据档），在 `TickAcidStatuses` 中使用 `p.status.acidCasterLevel` 而不是固定 3/45；刷新策略按 GDD 固定首次施放等级或显式更新并写测试；`Valid` 在 `acidRemaining >0` 时要求 `acidNextTickDelay >0`（或 `> epsilon`），限制 `acidCasterLevel` 合理范围；`ApplyCryo/ApplyAcid` 对传入时长做 `Math.Min(max)` clamp。

### P2-02 父物件预算按乘前原始伤害扣减；Cryo+弱点 2.0× 可突破父预算；`ResolveBatch` 每批分配并原地排序

- **文件/行号**：`Phase2\Core\DamageAndGadgets.cs:85-137`（`:91` `piercingBonus` 为批次级 bool，`:93,104,105` 每批 new 集合，`:97-102` 原地 Sort，`:113-123` 用 `appliedRaw` 扣预算，`:94` 空候选早退）；`Phase2\Core\ElementalStatus.cs:55-62`。
- **问题**：
  - **预算口径**：`ResolveBatch` 用 `appliedRaw = min(rawDamage, budgetLeft)` 扣父预算，但 `ApplyRawHit` 内部再乘 `ComputeMultiplier`（弱点1.6、Cryo+钝/爆1.4、合计封顶2.0）。因此同一父物件实际最终伤害可达预算的 2.0×。例如 `maxDamagePerParent=300`、两个候选 raw=200、均带 Cryo+弱点（×2）：首个候选最终400、预算只扣200，父预算被突破；如果 GDD「按父物件共享预算」指最终伤害上限，应修正（或明确预算为乘前 raw）。`TestDamageDeduplicationAndParentBudget` 未设置元素/弱点，未覆盖此边界。
  - **批次级 piercing**：`ResolveBatch` 的 `piercingBonus` 是整批参数，一旦为 true 会传给批次内**所有** `DamageCandidate`（`:120`），而 GDD §3 规定「穿甲雷仅对自身命中获得 +1 等效等级」。当前没有 AOE 穿甲调用，但接口设计会把穿甲扩散到溅射/震荡目标；应为每个候选单独携带 `piercingBonus`（或仅主候选）。
  - **分配/副作用**：`ResolveBatch` 每次调用 new `List<DamageResultItem>`、`HashSet<int>`、`Dictionary<int,float>`；`candidates.Sort` 原地改变调用方传入列表顺序。LMB 点击、C4 爆炸、酸 tick 都会产生 GC；`ResolveBatch` 在 `candidates == null || Count == 0` 时于 `:94` 提前返回，**不调用 `protoTitan.RefreshUnlockAfterBatch()`**，如果外部已直接修改部件 HP（测试/未来代码），核心锁可能不刷新。
  - **`piercingBonus` 与 `hitWeakpoint`**：运行时从未检测/传入 `hitWeakpoint=true`，弱点增伤在 Phase 2 实机尚未接线（Stage 2 可暂不实现，但测试与 GDD 验证需记录范围）。
- **修复建议**：明确父预算为 raw 还是 final damage；若为 final，应先算乘后伤害再扣预算/或按 `appliedRaw*mult` 扣预算；为 `DamageCandidate` 增加 `piercingBonus` 字段并在 `ResolveBatch` 内调用 `ApplyRawHit(..., c.piercingBonus)`；复用集合缓冲（或 `ArrayPool`/静态线程本地）避免每批 GC；不原地修改调用方列表（拷贝或由调用方提供已排序缓冲）；空候选早退前仍调用 `protoTitan.RefreshUnlockAfterBatch()`。补测：Cryo+弱点×父预算、穿甲 AOE 不应扩散、候选列表顺序不变、空批次仍解锁刷新。

### P2-03 多枚 C4 同帧逐个 `Detonate`，首枚解锁核心后后续 C4 可在同一 `TickCharges` 命中核心

- **文件/行号**：`Phase2\Core\DamageAndGadgets.cs:181-201`（`TickCharges` 从后往前循环，每枚 `RemoveAt` 后立即 `Detonate`）、`:203-256`（`Detonate` 内部 `ResolveBatch` 调用 `RefreshUnlockAfterBatch`）。
- **问题**：若两枚以上 C4 同帧到期（例如同时贴在多个外甲/连续安放后同帧引信归零、或 `dt` 较大），第一枚炸毁最后一块外甲并在 `ResolveBatch` 结束时解锁核心；`TickCharges` 继续循环处理下一枚 C4 时，`Detonate` 的 `neighbors` 检查 `p.isLocked`，核心此时已 `isLocked=false`，且外甲与核心距离 2.65m ≤ `SplashRadius=6`，因此**核心会作为第二枚 C4 的溅射目标在同一次 `TickCharges` 内受伤**。若把所有同帧引爆视为一个“动作批次”，这违反「组间开启/切换在当前伤害批次提交后生效」；若视为多个独立批次，则需确认策划是否允许。当前单枚 C4 测试 `Phase2Rules.cs:154-170` 未覆盖多枚同帧。
- **修复建议**：明确同帧多枚 C4 是单一批次还是顺序批次：若单一批次，先收集所有到期 C4 的候选合并后一次 `ResolveBatch`（或延迟 `RefreshUnlockAfterBatch` 到 `TickCharges` 全部结束）；若顺序批次，在文档/测试中明确，并至少避免「同帧连爆直接漏核心」。补测：两枚 C4 同帧、首枚击破最后外甲，断言第二枚是否可伤核心符合设计。

### P2-04 `Phase2SaveSnapshot.Validate` 校验覆盖不足与异常/篡改面

- **文件/行号**：`Phase2\Core\Phase2EconomyAndSave.cs:122-224`。
- **具体缺口**：
  1. **版本/种子/计数器**：`:146` 只检查 `schemaVersion != 2`，未校验/使用 `layoutVersion`、`runSeed`、`nextBatchId/nextPileId/nextChargeId/nextDroneId`（`:127-130`）；加载后如果 `next*` 小于现有最大 ID，新增批次/堆/充能/无人机将产生重复 ID（`GroundPile2.pileId` 作字典键、`HaulerDroneState.droneId` 等），可能覆盖视觉代理/排序错乱；
  2. **ID 唯一性**：只校验 `drones` 的 `droneId` 唯一（`:171-175`）；未校验 `groundPiles` 的 `pileId` 唯一、`activeC4s` 的 `chargeId` 唯一、跨所有库存的 `ScrapBatch.batchId`/子批次 ID 唯一、`parts` 的 `id` 与 `authoredTemplate` 对应（`:190` 只比当前 `parts[i]` 与 template[同 index]，不查 parts 间重复）；
  3. **模板不可变字段**：`:190` 只比较 `id/maxHp/pieces/unitPrice`；未比较 `tier`、`parentObjectId`、`pickupKind`、`isTitanPart`、`isTitanCore`、`isLocked`、`isWood`、`position`。篡改存档可改变硬度（tier）、父预算分组（parentObjectId）、泰坦归属/锁定，而仍通过 `Validate`；
  4. **经济字段**：`spentTotal` 未检查非负且未与 `ownsBreaker`/`ownedDrones`/已购消耗对应（`:149-152` 只查 wallet/sold*/ownedDrones）；`ownsBreaker` 完全不校验；`bag.capacitySlots`/`cargo.capacitySlots` 未校验必须为 48/80（可篡改为超大容量扩容）；`drones[i].cargo.capacitySlots` 未校验必须为 8（可扩容）；`victory`（`:140`）未校验与核心 destroyed/全部部件状态一致；
  5. **位置/状态值域**：`playerPos/trikePos` 未检查 NaN/Inf/边界（与 P1-08 相关）；`parts[i].position`、`groundPiles[i].position`、`C4.fallbackPosition` 未检查有限性；`HaulerDroneState.position` 未检查；`C4.targetPartId` 未校验存在/格式；`protoTitan` 为 `null` 时 `:204` 直接跳过全部泰坦校验，但运行时 `Start:132` 直接 `state.protoTitan.Bind(...)` 会 NRE；`protoTitan.outerPartIds` 为 null 时 `:207` NRE（`TryRead` 会捕获，但 `Commit` 调用 `Validate` 未捕获）；未校验 `outerPartIds.Length == 3`/核心 ID 与模板匹配/`coreDestroyed` 一致性；
  6. **浮点边界**：`:193` `ThresholdMask(p.hp,p.maxHp) != p.paidMask` 与 Phase 1 相同——JsonUtility 浮点回读可能跨阈值翻转（详见 P2-14）；`ElementalStatusState.Valid` 有 `acidRemaining == 0f` 精确比较。
- **复现/验证**：
  - 将有效存档中 `groundPiles[0].pileId` 改为与另一堆相同 → `Validate` 仍返回 true；运行时 `SyncVisualsFromState` 用 `pileId` 作 `HashSet`/`Dictionary` 键，只生成一个代理。
  - 将 `parts[0].tier` 从 1 改为 3，或把 `parentObjectId` 改为与泰坦同组 → `Validate` 仍可能通过（只检查 4 个字段），但硬度/父预算被篡改。
  - 将 `economy.bag.capacitySlots` 改为 512 → `BatchInventory.Valid` 仍通过（只要 UsedSlots≤512），可携带远超设计容量。
  - 删除 JSON 中 `protoTitan` 字段/写为 null：`Validate`（若反序列化为 null）跳过泰坦检查；`Start` 的 `state.protoTitan.Bind` 抛 NRE。
- **修复建议**：
  - `Validate` 增加完整校验：`layoutVersion`/种子/四个 next 计数器（`> 所有同类最大 ID` 且 >0）；各类 ID 唯一；`parts` 与 `authoredTemplate` 的 `tier/parentObjectId/pickupKind/isTitan*/position` 一致；`isLocked` 只按泰坦状态推导后校验；`spentTotal>=0`、`ownsBreaker` 类型合法并与起始kit/购买记录一致（如增加起始赠礼字段）；bag/cargo/drone cargo 容量固定；位置有限/在场景安全范围内；`protoTitan != null` 且 `outerPartIds.Length==3`、ID 均存在、核心 ID 合法、`coreDestroyed`/`victory` 一致性；C4 目标/位置校验。
  - `Start` 对 `Load` 与 `protoTitan.Bind` 加保护/异常捕获并显示失败原因、保留文件；`Commit` 的校验异常转为明确 `InvalidDataException`。
  - 增加篡改测试：重复 pileId/batchId、改 tier/parentObjectId/capacity、删 protoTitan、负 spentTotal、victory 不一致均应拒绝。

### P2-05 存档运行时失败处理、退出保存与损坏存档提示不完整

- **文件/行号**：`Phase2\Runtime\Phase2RuntimeBootstrap.cs:26-36`（RequestSave/IsDue）、`:38-59`（Commit）、`:61-70`（Load throws）、`:128`（Start 未 try）、`:255-269`（F5/LateUpdate）、无 `OnApplicationQuit/OnApplicationPause`。
- **问题**：
  - `LateUpdate:268` 直接 `saveManager.Commit(state, authoredTemplate)`，没有 try/catch；任何校验/IO/权限/磁盘满错误都会抛出异常且 `dirtyAt`（`:57`）未复位，`IsDue` 持续 true，导致**每帧异常刷屏**。P0-01 会直接以此为放大器。
  - `Start:128` 的 `saveManager.Load(authoredTemplate)` 在「主档和备份都存在但都无效」时会从 `Load:67-68` 抛出 `InvalidDataException`，`Start` 未捕获，场景启动中断；GDD §8 要求「失败保留文件并显示原因」，目前只有 Console 异常，没有 HUD/错误界面。
  - 没有 `OnApplicationQuit`/`OnApplicationPause` 的强制保存；非紧急变更（拾取 `:243`、使用道具 `:308`、伤害掉落 `:371`）仅写入 3 秒合并窗口，若玩家在 3 秒内退出/崩溃，进度回滚（无复制，但丢失）。
  - `F5`（`:256-260`）先 `ShowStatus("已保存 Phase 2 进度")` 再在 `LateUpdate` 异步提交；提交失败时横幅仍说成功。
  - `Commit` 写临时文件/替换失败时未清理 `.tmp`、未记录上次错误/重试退避；`Load` 从主档成功但主档旧/备份新等策略固定；`TryRead` 静默吞异常不记录日志（`:80-83`）。
- **复现**：将 `phase2_proto.json` 设为只读后按 F5：先显示「已保存 Phase 2 进度」，随后 `LateUpdate` 抛异常，每帧继续；或把主备都写成 `{` 后启动：`InvalidDataException` 直接终止 Start，玩家看不到原因。正常退出前 1 秒拾取一堆：退出后重进该堆仍在（回滚）。
- **修复建议**：
  - `LateUpdate`/`Start`/退出钩子全部加 try/catch；失败时保留 `dirtyAt`（或下一次重试退避）、显示「Phase 2 保存失败：原因」并不再每帧抛异常；成功才显示「已保存」。
  - 增加 `OnApplicationQuit`/`OnApplicationPause(true)` 调用 `saveManager.Commit`（带 catch）；或把拾取/使用道具/伤害事件设为紧急保存。
  - `Load` 返回恢复来源/错误；两档均坏时保留文件并显示明确 HUD 原因（可提供「备份并新开」入口）；`.tmp` 失败清理；`TryRead` 记录警告。

### P2-06 报价取整分项 floor 与 GDD「整批向下取整」存在 1 单位偏差；精件/混合报价缺测试

- **文件/行号**：`Phase2\Core\Phase2EconomyAndSave.cs:92-117`（`:105` `bonusNormal = normalBase*sorting/100L`，`:106` `bonusRefined = refinedBase*refinedPct/100L`，`:107-109` 相加并 cap）。
- **问题**：GDD §4/§6 要求「回收报价 = 批次基础价 ×（1 + 分拣加成 + 精件加成），最高 1.40×，**整批向下取整**」。实现分别对普通子批和精件子批做整数除法（各自 floor）再相加，等于把整批 floor 拆成两次 floor，可能少 1 基础币。例：`normalBase=16`（sorting 5% → 0.8）、`refinedBase=2`（sorting5 + refined25 =30% → 0.6）；正确整批 bonus = floor((16×5 + 2×30)/100) = floor(1.4)=1；代码 `floor(80/100)+floor(60/100)=0+0=0`，少 1。另 `sorting` clamp15、`refinedPct=min(40,sorting+25)`、总 cap `baseVal*40/100` 方向正确；精件加成只作用于精件子批的理解应在 GDD/测试中明确。`SellInventory` 未限制 `stock` 必须为 bag/cargo 或无人机货舱（当前调用方均合法）。
- **修复建议**：用 long 一次计算 `rawBonus = (normalBase * sorting + refinedBase * refinedPct) / 100L`（如需上限再 `Math.Min(rawBonus, (baseVal*40L)/100L)`），或 Java/C# 定点累加避免分项 floor；补测普通/精件/混合、sorting 0/5/10/15、refined 25/40、1.40 cap、分批售卖与整批一致性。若 GDD 的精件加成应作用于整批 base 而非仅精件子批，请按策划确认并同步。

### P2-07 `RaycastPart`/交互边界：无 LayerMask、可选中死亡部件、回退点与 Gadget 范围/所有权问题

- **文件/行号**：`Phase2\Runtime\Phase2RuntimeBootstrap.cs:374-392`（`RaycastPart`，`:378-380` `new Ray(...); Physics.Raycast(ray, out hit, maxDist)` 无 mask/无 `QueryTriggerInteraction`；`:383-389` 只按 transform 匹配，不检查 `hp>0`/`isLocked`）、`:271-309`（`UseActiveGadget`）、`:187-206`（工具输入）。
- **问题**：
  - 射线从玩家相机位置发出，无 LayerMask，场景中玩家自身在 layer 10 且有 CharacterController；若 PhysX 对胶囊起点/内部不自忽略，可能命中自身导致 `hitPoint` 在玩家身上、`RaycastPart` 返回 null；至少与 Phase 1 `InteractionRaycaster.cs:16-17` 明确 `~(1<<10)` 的写法不一致。场景/未来触发器也会干扰（无 `QueryTriggerInteraction.Ignore`）。
  - `RaycastPart` 返回匹配的 `state.parts[i]` 时未检查 `hp > 0f`；若同一帧先击毁部件再使用 `G`（Update 顺序：LMB 在 `G` 之前，`SyncVisualsFromState` 在帧末才失活 GameObject），可选中 hp=0 的死亡部件作为 C4 目标/aimPos；后续 C4 fallback 才能兜底。
  - 无命中时 `hitPoint` 固定回退到 `player.Position + forward * 4f`（`:376`），即使 C4/Cryo/Acid 的 `RaycastPart` 使用了 12m 距离，玩家朝天空/远处时道具落点/效果中心硬编码 4m；Cryo/Acid 射线命中 12m 外部件时又以其 `position` 为中心套 4.5/5.0m 半径，远超“喷罐/投掷”直觉范围；建议按道具定义独立射程/落点/抛射。
  - 运行时 `Update:187-206` 始终响应 LMB/RMB 使用气动锤，不检查 `state.economy.ownsBreaker`；即使存档被改为未拥有（或未来先买后拆），仍能拆解。`Start:159-164` 也始终实例化锤子模型。
- **复现**：进入 Play 后用 Debug.DrawRay/断点观察 `Physics.Raycast` 命中列表（若自碰则 `hit.transform` 为 Operator）；或对已死亡但同帧尚未 `SyncVisuals` 的部件按 `G` 观察 C4 贴到 hp=0 目标；将 `ownsBreaker` 置 false 读档仍可使用锤子。
- **修复建议**：给可拆部件设置专用 layer（或 mask = 剔除玩家/地面/触发器的层）并传 `QueryTriggerInteraction.Ignore`；`RaycastPart` 跳过 `hp<=0`（及按需跳过 locked 用于工具）；共享/缓存部件查找表；按道具类型定义射程/落点（C4 12m、Cryo/Acid 近程、BlackHole 12m），无命中时用相机射线与地面求交或固定近点；`Update`/模型生成均以 `ownsBreaker` 门控。

### P2-08 运行时玩法/经济功能缺口与消耗品滥用边界

- **文件/行号**：`Phase2\Runtime\Phase2RuntimeBootstrap.cs:208-229`（仅 `G`/`B` 输入）、`:271-309`（道具）、`Phase2\Core\Phase2EconomyAndSave.cs:41-90`（`BuyBreaker/BuyDrone/BuyGadget/ConsumeGadget`）。
- **问题**：
  - 注释 `:211` 写「Buy Drone (B) or Restock current gadget (R) at Hub」，但实现只有 `KeyCode.B` 买无人机，`KeyCode.R` 未处理；`BuyBreaker`、`BuyGadget` 没有任何运行时入口；`ownsBreaker=true` 是初始赠礼而非购买；GDD 阶段 2 至少需要气动锤/道具购买/补给闭环，当前只能消耗初始各 2 个道具。
  - `BuyDrone` 只通过 `B` 键且无钱包不足/已达上限提示（HUD 无反馈）；第二架价格 3000 时新局 2500+废品收益可能需积累；无商店界面/按键说明。
  - `UseActiveGadget` 先 `ConsumeGadget(g)`（`:274`）再执行效果：C4 对着天空会落在 4m 处/锁定核心也可贴；Cryo/Acid 范围内没有任何可影响部件时仍消耗一次并显示「生效」；BlackHole 范围没有松散堆时 `orbs=0` 仍消耗并显示「生成 0 个高度压缩球」。GDD 不一定要退款，但至少应提示未命中/无目标，避免玩家误以为效果失败是 bug。
  - 初始 `gadgetCounts` 各 2 与 `MaxCarryPerConsumable=2` 已满，无补给入口意味着消耗完只能重开；与 GDD「携带上限每种两件」重复购买机制不完整。
  - `C4`/`Cryo`/`Acid`/`BlackHole` 的 GLB 模型（`Gadget_CryoSpray` 等）未加载/未实例化，`boot.c4ModelPrefab` 赋值后也从未使用；`UseActiveGadget` 无视觉反馈，仅音效/横幅。
- **修复建议**：补齐 Hub 商店交互（B 买无人机、R 补给当前道具、N 买锤子/其它道具或统一 UI），并显示价格/余额/失败原因；道具消耗改为「成功产生效果后再扣（或明确扣除并提示未命中）」；在 `UseActiveGadget` 前做有效目标/范围检测；按道具显示模型/落点指示器；新增输入说明 HUD。

### P2-09 压缩/库存/ID 边界加固

- **文件/行号**：`Phase2\Core\ScrapBatch.cs:114-119`（`CreateLoose` 无输入校验）、`:180-193`（`BatchInventory.Valid` 不查重复 batchId）；`Phase2\Core\CompressionService.cs:39-82`（黑洞多球）、`:84-113`（PackSubBatches）；`Phase2\Core\Phase2EconomyAndSave.cs:127-130`（`next*`）。
- **问题**：
  - `CreateLoose(batchId, rawCount, unitBasePrice, isRefined)` 对 `rawCount<=0`/`unitBasePrice<=0`/`batchId<=0` 仍创建对象并加入 `items`，直到后续 `Valid` 才报错；`BatchInventory.Valid` 不检查重复 `batchId`，拆分/加载/合并后可能多个批次同 ID（当前仅作标识，但未来若按 ID 去重/存档会对账错误）。
  - `CompressionService.PackSubBatches` 把不同原始子批次打散填入 30 原始件包，保留子批次价格/精件标记，价值/件数守恒；但**黑洞一次拉入 >30 原始件会生成多颗压缩球**（每个 package 一个 `GroundPile2`，`visualKind=3`），与 GDD「吸成一颗高密度压缩金属球」字面不一致（也许设计上按 30 件包上限拆多球，需在 GDD/UI 明确；同时多个 orb pile 位置完全相同 center，视觉重叠）。
  - `BatchTransferService.TryTransfer` 对不可拆压缩包跳过逻辑、按 `maxRawItems` 跳过、对未压缩拆分 `nextBatchId++` 均正确（已验证）；但 `nextBatchId` 不检查上界/重复，`PackSubBatches` 复用原始 `sub.batchId` 时若原始 ID 已等于/高于当前 nextBatchId 会造成后续 ID 碰撞。
  - `Phase2SaveSnapshot.Validate` 不校验 `nextBatchId/nextPileId/nextChargeId/nextDroneId`（见 P2-04），读档后新增对象可能复用现有 ID。
- **修复建议**：`CreateLoose` 对非法参数抛 `ArgumentOutOfRangeException`/返回空；`BatchInventory.Valid`（或加载校验）检查批 ID/子批 ID 全局唯一；`PackSubBatches` 为新包/子批分配严格单调 ID 并把 next 值校验写入存档；若 GDD 要求单球，可把多个 package 放在同一个 `GroundPile2` 的 `stock`（容量足够），或视觉上堆叠/只生成一个球代理并展示总量；补充 >30 原始件黑洞/压缩测试与多球/单球验收标准。

### P2-10 地面堆代理上限「前 300 个」而非近区优先；`droneViews` 不清理；每帧全量同步

- **文件/行号**：`Phase2\Runtime\Phase2RuntimeBootstrap.cs:394-443`：`:417-424` 按 `state.groundPiles` 列表顺序取前 300 个 `visibleCount`，**不是按玩家距离/近区优先**；`:439-442` 只移除 `pileViews` 中不在前 300 的代理；`droneViews`（`:109,404-415`）没有在无人机移除/列表变化时清理；`SyncVisualsFromState` 每帧全量遍历（P1-01）。
- **问题**：GDD §8 要求「全图最多 300 个活跃可拾代理……超额保留逻辑记录，**近区优先换入**」。当前实现超出 300 时永远保留列表最前面的旧堆，远处/近处无优先级，玩家附近的第 301 个堆会没有视觉代理但逻辑仍可被拾取；`droneViews` 若有异常移除/存档替换会留下孤儿对象；每帧全量同步浪费 CPU。
- **修复建议**：按玩家/载具距离（或分区块激活）排序/选择 300 个代理，近区优先；对逻辑堆和代理建立脏标记/事件增量更新；无人机视图随列表增删清理；补充 >300 堆的激活/可见性测试。

### P2-11 Phase2 Editor 场景构建、美术与音频规格偏差

- **文件/行号**：`Editor\Phase2SceneBuilder.cs:19-33`（NewScene 不提示保存；`Phase1SceneBuilder.Build()` 分支）、`:35-50`（光照简化、无天空盒/后处理 Volume）、`:61-87`（未加载 `Gadget_CryoSpray/Gadget_AcidBomb/Gadget_BlackHole`；`c4Prefab` 已加载但运行时未使用）、`:103-123`（`boot.sfxSource = boot.gameObject.AddComponent<AudioSource>()` 裸 AudioSource，未设 `outputAudioMixerGroup`，无 MasterCeiling/混音器/音量滑条）、`:174-176`（保存 Phase 2 场景但未更新 `EditorBuildSettings.scenes`）。
- **问题**：
  1. **构建流程**：`BuildPhase2` 开头 `EditorSceneManager.NewScene` 未像 Phase 1 那样调用 `SaveCurrentModifiedScenesIfUserWantsTo`，可能丢弃未保存场景改动；末尾未把 `Phase2_Proto.unity` 写入 `EditorBuildSettings.scenes`（若 litMat 缺失还会被 `Phase1SceneBuilder.Build()` 设成 Phase1 场景），独立 Player/默认构建不会加载 Phase 2 场景；依赖 Phase 1 的 `ColdNightLit.mat`，但新场景未复用 URP Pipeline/Volume/Skybox 设置。
  2. **美术/音频规格**：Phase 2 场景只有月光/环境色/雾/地面；没有 `ART_AND_AUDIO_SPEC.md` 要求的天空盒、SSAO、Bloom、Tonemapping ACES/ColorAdjustments Volume、主限幅器 `MasterCeiling`、AudioMixer 输出组/音量控制；新 AudioSource 是「裸 AudioSource」，直接违反规格 §5「严禁裸 AudioSource」；14 个新 SFX 中 `sfx_c4_beep`、`sfx_cryo_shatter`、`sfx_blackhole_pull`、`sfx_drone_hum` 未加载（`LoadSfx` 亦未检查 null）；10 个新模型只使用 7 个（3 个道具模型未用）。
  3. **Hub 无碰撞体**：`hub` prefab 仅实例化，未加 BoxCollider；玩家可穿过回收站模型；地形无围栏（P1-08）。
- **修复建议**：`BuildPhase2` 开头增加未保存场景确认；末尾设置/追加 `EditorBuildSettings.scenes` 包含 Phase2 场景（或明确仅编辑器 Play）；复用 Phase 1 的 URP Asset/Global Volume/Skybox 与 MasterCeiling，给 sfxSource 指定 Mixer Group 并校验所有 SFX 非空；加载/实例化道具模型并在使用时显示；为 Hub 添加适当碰撞体；实现 `Phase2Validation` 菜单（新局快照可保存、所有引用/音频/模型/碰撞体/边界非空）。

### P2-12 Stage 2 范围与 GDD §9 对照差距

- **文件/行号**：`Editor\Phase2SceneBuilder.cs:52-58,145-167`（单一地板 + T1/T2/T3/泰坦，无两个独立区块/切线/激活）；`Phase2\Core\Phase2EconomyAndSave.cs:17-20`（`MaxDrones=2`）；`Phase2\Runtime\Phase2RuntimeBootstrap.cs` 全文（无载具/下车/车库召回；无 60 秒性能压测场景/记录）。
- **说明**：GDD §9 Stage 2 要求「一个三件原型泰坦和**两个相邻区**，验证**组切换、下车、召回、切区及压力指标**」；当前 Phase 2 场景为连续单地板，无区块激活/切区逻辑，无三轮/载具与下车/召回路径，无人机上限 2 而非 GDD §6 的 4 台，也未提供 60 秒压测脚本/报告。若本阶段为 Antigravity 的「Phase 2 System Prototype」最小可行切片，可在 README/验收单中明确缩减范围；否则需在 Phase 3 前补齐并验证 GDD §9 Stage 2 的验收条款。此条不计入 P0/P1 缺陷，但影响阶段门禁完整性。

### P2-13 自动化测试覆盖缺口（Phase2Rules 40 断言未覆盖本次 P0/P1）

- **文件/行号**：`UnityProject\tools\tests\Phase2Rules.cs:15-269`；各测试函数：
  - `TestOnePassNonReentrantCompression`（36-78）：覆盖 45→2 包、23 槽、二次压缩 0、黑洞松散压缩与不重压缩；**未覆盖 >30 原始件黑洞多球、含压缩+松散混合堆、重复/非法 batchId、`maxRawItems` 额度、空/非法库存、`CreateLoose` 非法输入、精件标记在压缩包拆分后的保存/报价**。
  - `TestAtomicPartialAndIndivisibleTransfer`（80-100）：覆盖跳过 10 槽包取 7 松散、扩容后整包转移；**未覆盖 `maxRawItems` 部分拆分、源/目标顺序反转、目标已有压缩包混合、无人机 8 槽对 >16 原始件压缩包**。
  - `TestElementalStatusCryoAcidAndCap`（102-136）：覆盖 Lv2 被 T3 阻挡、Cryo+Acid 共存、2.0×/1.6×、酸+穿甲不叠两级、2.4+3.6 tick；**未覆盖锁定/死亡状态计时冻结（P1-02 会失败）、`acidCasterLevel` 生效（P2-01）、酸/霜重新施加刷新、`Valid` 边界、弱点+状态对父预算（P2-02）**。
  - `TestDamageDeduplicationAndParentBudget`（138-152）：覆盖同 ID 去重与父预算；**未覆盖主目标 id 最大时被同父 sibling 抢占预算（P1-07 不通过）、`ResolveBatch` 空候选刷新、piercing AOE 扩散、调用方列表排序副作用**。
  - `TestC4AttachedAndFallbackDetonation`（154-170）：覆盖目标已毁 fallback 与最多 2 溅射；**未覆盖 C4 贴在泰坦不同外甲的主目标伤害一致性（P1-07）、多 C4 同帧解锁（P2-03）、Cryo 对爆炸 +40%、锁定目标 fallback、`C4ChargeState.Valid`/目标 ID 丢失**。
  - `TestProtoTitanPostBatchCoreUnlock`（172-197）：覆盖同批 AOE 时核心零伤害、批后解锁；**未覆盖运行时解锁反馈（P1-06）、读档后锁同步/`Validate`、C4/Acid 批次解锁、`SyncLocksFromPartHp` 对锁定状态的清零、多 C4 同帧**。
  - `TestHaulerDroneSameFramePriorityAndReturn`（199-229）：覆盖玩家 2 + 无人机 #1 3、稳定 droneId 顺序、返回交付与 15% 报价；**未覆盖载具优先级路径（`vehicleCollectActive=true`）、最短 30 秒（P1-05 会失败）、返回途中保存/读档只交付一次、无人机 cargo 含压缩包/8 槽跳过、`RunSameFrameCollection` 对地面堆排序/守恒、`TickDrones` 空列表**。
  - `TestPhase2SaveSnapshotConservationAndTamperRejection`（231-268）：覆盖半血+回程无人机货舱守恒、重复加批篡改拒绝；**完全未覆盖 `Phase2RuntimeBootstrap.Start` 新局初始经济（P0-01 会失败）、`Phase2SaveFileManager` 的 Load/Commit/`.bak` 回退（P1-03）、`.tmp`/目录/失败、布局版本/计数器/ID 唯一/模板字段/所有权/容量/位置/protoTitan null 等（P2-04）、浮点阈值边界**。
- **修复建议**：为上述每个缺口补纯逻辑断言；把新局快照测试列为 P0 回归第一项；为 SaveFileManager 增加可做纯文件测试的路径注入/接口（或 Editor 测试）；运行时 GC/射线/场景碰撞需在 Unity Test Framework 或独立 Player 压测中验证，并在 README 记录覆盖与未覆盖项。

### P2-14 浮点/边界防护细节

- **文件/行号**：`Phase2\Core\DamageAndGadgets.cs:32-38`（`ThresholdMask` 精确浮点比较）、`:46-64`（`ApplyRawHit` 对 NaN/无穷 damage 未防御：`damage<=0` 对 NaN 为 false，最终 `hp=Math.Max(0f, hp - NaN)=NaN`，`ThresholdMask(NaN)` 返回 0，部件变为无法死亡且存档 `Validate` 失败）；`Phase2\Core\ElementalStatus.cs:33-45`（`ApplyCryo/ApplyAcid` 未拒绝 NaN/超出上限的 duration；`ApplyAcid` 的 `duration <=0f` 对 NaN 为 false）、`:90-104`（`Valid` 中 `acidRemaining == 0f` 精确比较、`acidCasterLevel` 无上界）；`Phase2\Core\Phase2EconomyAndSave.cs:193`（`ThresholdMask` 与 `paidMask` 精确比较）。
- **问题**：与 Phase 1 相同，JsonUtility 回读浮点可能使恰好位于阈值边界的 `hp`/`heat`/`acidRemaining` 翻转 bucket；`hp` 阈值比较、`acidRemaining == 0f` 精确判等、`acidsNextTickDelay` 暂态值在跨保存边界存在低概率误拒/状态不一致；`ApplyRawHit` 对 NaN 伤害无保护（当前常数/工具输入正常，但外部/未来数据可能传入）。
- **修复建议**：`Validate` 对 `hp`/状态阈值使用 epsilon 或保存前量化（如保留 3 位小数）并按 `paidMask` 夹紧；`ElementalStatusState.Valid` 用 `Mathf.Approximately`/epsilon 判断到期；`ApplyCryo/Acid` 拒绝 NaN/Inf 并 clamp 到配置上限；`ApplyRawHit` 先 `if (float.IsNaN(damage) || float.IsInfinity(damage)) return 0;`。补测边界值 75%/50%/25% ±1e-5、acidRemaining=0/epsilon。

---

## 5. 重点排查项结论矩阵（已验证通过项与残留风险）

| 排查项 | 结论 | 依据 / 说明 |
| :--- | :---: | :--- |
| **压缩一次/不重入** | ✅ 通过（附 P2-09） | `CompressionService.CompressInventory:11-35`：只收集 `!isCompressed` 批次，压缩后再调用无 looseSubs 返回 0，已有包原样保留；`Phase2Rules.cs:36-56` 断言二次压缩返回 0 且槽位不变。`ScrapBatch.Valid:96-112` 禁止 `!isCompressed && items.Count !=1`、压缩包 raw>30；`PackSubBatches:84-113` 每个包 ≤30 原始件并保留子批次价格/精件标记，RawCount/BaseValue/RefinedBaseValue 守恒（测试第 50-51 行）。 |
| **槽位向上取整** | ✅ 通过 | `ScrapBatch.SlotCost:86-94`：`(raw + 1) / 2` 对正整数即 ceil(raw/2)；30→15、15→8（测试第 52 行）；未压缩槽位=raw；空/非法 raw≤0 返回 0（但 Valid 禁止空压缩包）。 |
| **不可拆分包跳过** | ✅ 通过 | `BatchTransferService.TryTransfer:226-240`：压缩包仅在 `SlotCost <= target.FreeSlots && RawCount <= rawQuotaLeft` 时整体移动，否则 `i++` 继续检查后续批次；`Phase2Rules.cs:80-100` 覆盖目标 8 槽、源含 10 槽包+7 松散 → 只取 7、源包不动、扩容后整包移动且值守恒。未压缩批次可部分拆分且 value 精确（`sub.rawCount -= take` + 新 `CreateLoose` 同单价/精件标记）。 |
| **酸+霜+弱点倍率/硬度绕过** | ✅ 核心逻辑通过（附 P1-02/P2-01/P2-02） | `ElementalStatus.ComputeMultiplier:55-62`：弱点 +60%、Cryo 仅对 Blunt/Explosive +40%、合计 cap 2.0×；`ApplyRawHit:46-64` 先硬度校验再乘倍率；`hasBypass = HasAcid || piercingBonus` 只降 1 级，`Math.Max(1,tier-1)`，不叠两级；`ImmuneToHardnessBypass` 覆盖 locked/Titan；`EffectiveHardness` 同逻辑。测试第 102-136 行覆盖 Lv2 被 T3 挡、Cryo+Acid 共存、2.0×/1.6×、Lv2 打酸软化 T3 200 伤害、酸+穿甲不叠、2.4+3.6 分段 tick 与到期回硬度。**残留**：锁定/死亡状态计时冻结（P1-02）、acidCasterLevel 未使用（P2-01）、父预算 raw vs 乘后（P2-02）、piercing AOE 扩散设计（P2-02）。 |
| **酸/霜计时与刷新** | ⚠️ 核心 Tick 正确，运行时调用有缺陷 | `ApplyCryo:33-36`、`ApplyAcid:38-45` 同类取 `Math.Max`（刷新不叠加），Cryo/Acid 独立共存；`Tick:65-88` 对 acid 用 `activeDt=Math.Min(dt,acidRemaining)` 推进 `acidNextTickDelay` 并可一帧结算多次 tick；`Valid:90-104` 检查范围/NaN/级联；测试 2.4s→2 tick、3.6s→4 tick=6 tick 且到期清 delay/level。但运行时 `TickAcidStatuses:317` 跳过 locked/dead（P1-02），`acidCasterLevel` 未参与伤害（P2-01）。 |
| **C4 fallback（目标已毁）** | ✅ 通过（附 P1-07/P2-03） | `C4Service.Plant:167-177` 记录 `targetPartId` 与 `fallbackPosition`；`Detonate:203-256` 目标不存在/hp≤0/isLocked 时 primary=null、以 fallbackPosition 为中心；邻接按距离升序、`MaxSplashTargets=2`、距离衰减下限 .35；测试第 154-170 行覆盖 target.hp=0 → 2 个最近邻受伤、第三邻不动、charge 被消费。**残留**：主目标与溅射共享父预算且按 ID 排序导致主目标被抢预算（P1-07）；多 C4 同帧解锁核心（P2-03）；fallbackPosition/位置有限性未校验（P2-04）；world C4 无 primary 只溅射 2 目标需确认设计。 |
| **泰坦批后锁/组切换** | ✅ 核心逻辑通过（附 P1-06/P1-07/P2-03） | `DamageBatchResolver.ResolveBatch:107-134` 处理循环时 `c.part.isLocked` 在批次开始后不会在循环中途解锁；`RefreshUnlockAfterBatch` 仅在循环结束后 `:134` 调用；`ProtoTitanSystem.SyncLocksFromPartHp:121-143` 按外甲 hp 重建 `coreUnlocked/isLocked`，`Bind` 加载/新局调用；`Phase2Rules.cs:172-197` 断言同批 GroundSlam 击杀最后外甲时核心 hp 保持 1000、批后解锁、下一击可伤核心；`Phase2SaveSnapshot.Validate:204-222` 校验核心 `isLocked` 与 `coreUnlocked` 一致、锁定时核心未掉血。**残留**：运行时解锁反馈永不触发（P1-06）；C4/重击主目标预算顺序（P1-07）；多 C4 同批/同帧语义（P2-03）；Validate 跳过 null protoTitan/未校验数组与 ID（P2-04）。 |
| **同帧 Player→Vehicle→Drone 争抢** | ✅ 核心顺序/守恒通过（附 P2-13 测试缺口） | `HaulerDroneService.RunSameFrameCollection:51-118`：先玩家（`playerBag.FreeSlots>0` → `CollectNear`），再载具（`vehicleCollectActive && vehicleCargo.FreeSlots>0`），再按 `droneId` 升序复制排序（`ordered.Sort`）处理各无人机；所有路径共用 `BatchTransferService.TryTransfer`，同一 `nextBatchId`；无人机仅对 `phase != Returning && cargo.TotalRawCount==0` 取货，取货前 `FindTargetOrNearestPile` 只选 `playerPos` 22m 内且存在可容纳批次的堆；测试第 199-229 行覆盖玩家拿 2、Drone#1 拿 3、Drone#2 拿 0、乱序 drones 输入、取货后 `Returning`。**残留**：载具路径在 Phase 2 运行时始终传 `vehicleCollectActive=false` 未实机覆盖；`RunSameFrameCollection` 每帧分配（P1-01）；`CollectNear` 每帧排序；无载具优先级测试。 |
| **无人机返程存档/交付一次** | ⚠️ 主体通过（附 P1-03/P1-05） | `HaulerDroneState` 保存 `phase/returnRemainingSeconds/position/cargo`；`Valid:18-29` 强制 Returning↔cargo>0 对应；`Phase2SaveSnapshot.Validate:171-178` 把无人机货舱计入 `accountedRaw/Val`，并校验 droneId 唯一；`TickDrones:139-152` 返程计时到 0 才 `SellInventory(d.cargo)` 清空并转 Idle，随后 `Update:252` 请求立即保存；取货/交付都不复制货物。测试第 255-263 行验证半血+回程无人机 cargo 快照守恒。**残留**：P0 新局初值导致无法保存；P1-03 从备份恢复后破坏 `.bak`；P1-05 最短 30 秒未满足；无保存/读档后仅交付一次的自动化测试。 |
| **武器硬度门槛** | ✅ 通过 | `ApplyRawHit:48-56` 先判 `toolLevel < normalEffHardness`（酸/穿甲基数）再乘倍率/扣血；`PneumaticBreakerLogic` 固定 `ToolLevel=3`；T3 需 Lv3、酸可降普通 T3→2；Titan/locked `ImmuneToHardnessBypass` 保持原始 tier；测试第 109、123、128、185-186 行覆盖 Lv2 打 T3 被挡、酸后 Lv2 可打、酸+穿甲不叠两级、泰坦/核心免疫酸降级。运行时 Phase 2 没有高 tier 部件（最高 tier3）与 Lv3 锤，未实机触发被挡，但逻辑与测试成立。 |
| **存档原子替换/刷盘** | ⚠️ 写路径基本正确，备份恢复有 P1-03 | `Phase2SaveFileManager` 构造函数 `:18-22` 创建目录；`Commit:43-50` 用 `FileStream`+`StreamWriter`+`Flush(true)` 写 `.tmp`；`:52-55` 同目录 `File.Replace(temp, save, bak, true)` 或首次 `File.Move`；`Validate` 在写前（`:40-41`）；`Commit:57-58` 成功才清 dirty/urgent；`Load:61-70` 主→备→双坏抛错保留文件。**残留**：P0 新局 Validate 失败；P1-03 恢复后覆盖有效 `.bak`；P2-05 异常/退出/损坏处理；无 `.tmp` 失败清理/重试退避；无 `WriteThrough`（有 `Flush(true)`）。 |
| **Phase2RuntimeBootstrap 每帧 GC** | ❌ 不通过（P1-01） | `OnGUI` 字符串缓存是正向的（`:117-120,445-479` 仅变化时拼接）；但 `Update` 每帧调用链仍有 5 处集合分配 + `SyncVisualsFromState` 2 处，另有 `CollectNear` 每帧排序与事件路径多集合分配；未达到 0 B GC/帧。 |
| **Phase 1 回归影响** | ✅ 无直接改动 | 本次仅新增 `Phase2/` 文件与 `Phase2SceneBuilder.cs`，未修改 Phase 1 核心脚本（Phase1 `SaveManager` 有 recovering 机制，Phase2 缺失）；但 Phase2 运行时复用 `FirstPersonController`/`GameBootstrap` 命名空间，不影响 Phase1 场景。 |

---

## 6. 复审验证清单（交 Antigravity/Codex 修复后执行）

1. **P0 回归（必须最先）**：新局进入 Play → 按 F5 → 生成有效 `phase2_proto.json`，无异常；拆一个木箱/卖一次货/买第一架无人机后各等 3 秒自动保存 → 文件有效、无 Console 异常；读档恢复 wallet/bag/parts/piles/drones 一致；连续保存两次生成有效 `.bak`。
2. **P1-01 GC**：独立 Player / Editor Profiler，在空载站立、行走、持锤拆解、无人机取/送、酸/C4 活动、300 堆场景下分别采样 60 秒：常态 `GC.Alloc == 0 B/帧`（至少空载/常态无集合分配），记录 P95/P99。
3. **P1-02 元素计时**：对锁定核心/锁定部件施加 Cryo+Acid → 等待 9 秒（不拆外甲）→ 检查状态已过期；解锁后核心不应获得冻结的 8 秒 Cryo/6 秒 Acid；对死亡部件施加状态后计时/清理符合设计；存档读档后剩余时间/相对 delay 一致。
4. **P1-03 备份恢复**：主档损坏 + `.bak` 有效 → 启动恢复 → 保存一次 → 验证 `.bak` 仍是有效旧档；再次损坏主档 → 仍可从 `.bak` 恢复；主备都坏 → 保留文件、HUD 显示原因且不每帧抛异常。
5. **P1-04 碰撞/命中**：重新 Build Phase 2 后检查各 prefab 部件 BoxCollider 与 Mesh bounds 对齐；Play 中站在车/钢梁/泰坦板前瞄准模型中部（y≈1m）左键能命中、C4 能贴附 `targetPartId`，不再只命中地面 1m 方块。
6. **P1-05 无人机速率**：近点/远点（3m/30m/100m）测试单架无人机取货→交付总时长 ≥30 秒且返程覆盖 `dist/9`；单台/两台每分钟原始件交付不超过 GDD 速率（8 格/30 秒/台）；返回途中保存/读档后只交付一次且 cargo 守恒。
7. **P1-06 解锁反馈**：拆除最后一块外甲时确认 `sfx_titan_core_unlock` 只播放一次、解锁 Status 横幅出现一次；下一击核心可受伤；重复触发不重复播放。建议用 `lastUnlockTriggered` 返回值测试。
8. **P1-07 主目标预算**：单元测试/实机：C4 分别贴在 Titan id17/id19 上，主目标伤害一致（完整 900 或设计值）；重击直接目标 id 最大且同父 sibling 在震荡半径内时主目标拿到完整首击伤害；GroundSlam 多部件父对象伤害顺序稳定。
9. **P1-08 边界/坠图**：沿四边走出地板验证自动回到安全点/围栏阻挡；存档 `playerPos` 非法被 `Validate` 拒绝或加载回退；Hub 安全区无穿模。
10. **所有 P2 项**：补齐商店/补给/道具模型与 SFX、Phase2 场景 URP/Volume/Skybox/Mixer/限流器、Phase2 `Validate` 菜单与 GDD 双区/载具/60s 压测范围确认；扩展 `Phase2Rules` 至覆盖 P2-13 清单。

---

## 7. 审核签署

- **审计角色**：DeepSeek（QA & Edge-Case Auditor）
- **代码改动**：无（仅新增本报告 `D:\Program Filme\GAME\PHASE2_AUDIT_DEEPSEEK.md`）
- **门禁结论**：**不通过（P0-01 阻断）**。核心纯逻辑测试的 40 条断言虽通过，但新局存档守恒（P0-01）会使 Phase 2 所有保存失败；此外 8 项 P1 涉及性能、元素计时、备份丢失、部件碰撞、无人机速率、泰坦反馈、父预算顺序与坠地软锁，建议全部修复后再提交复审。P2 中存档校验盲区、Editor/美术音频规格与测试缺口建议在 Phase 3 前收口。

---

## 8. 复审记录（Round 2 · Antigravity 修复后验证）

> **复审范围**：Antigravity 声明已修复 P0-01 与全部 8 项 P1，并新增 `TestDeepSeekAuditRegressions`（`Phase2Rules.cs:37-97`，使断言数由 40 增至 46）。本复审为静态逐行复核（未修改 C#）；当前仍无 `Generated/`、`Scenes/` 与 `.meta`，未在 Unity 中实机运行文件/GC/碰撞回归。

### 8.1 P0 / P1 修复验证结果

| 原 ID | 修复验证 | 复核证据 / 残留说明 |
| :--- | :---: | :--- |
| **P0-01** | ✅ 已修复（逻辑+新增断言） | `Phase2RuntimeBootstrap.cs:170-173` 改为 `startingGrant=2500, wallet=2500, soldBaseValue=0`；`Phase2EconomyAndSave.cs:31,150-153` 增加 `startingGrant` 字段（0..10000）并纳入现金不变量 `wallet+spent == startingGrant+soldBase+bonus`，货物守恒仍为 `accounted == paid`。`Phase2Rules.cs:39-64` 构造新局状态断言 `Validate()==true`。**残留**：`schemaVersion` 仍为 2；修复前产生的旧 schema2 存档（startingGrant=0、soldBaseValue=2500）会被新校验拒绝（若需兼容需升级 schemaVersion/迁移）；`spentTotal>=0`、`ownsBreaker` 与起始礼包仍未校（P2-04）。 |
| **P1-01** | ✅ 已修复（静态） | `Phase2RuntimeBootstrap.cs:125-128` 新增可复用 `scratchAcidCandidates/scratchResults/scratchActivePileIds/scratchRemovePileIds`；`TickAcidStatuses:355-391`、`SyncVisualsFromState:471-501` 使用 Clear 复用。`DamageAndGadgets.cs:86-87` 静态 `scratchSeenParts/scratchParentBudget` + `ResolveBatchInto:89-142`；`C4Service:199-212` 静态 scratch + `TickChargesInto` 空载提前 return（`:214`）；`HaulerDroneSystem.cs:42,88-92,133-138` 复用 `scratchOrderedDrones` 且 `TickDrones` 空列表提前 return；`BreakerAndTitan.cs:16,28,84` 复用 `scratchCandidates`；运行时工具/C4/酸均调用 `*Into` 路径。`Phase2Rules.cs` 无 GC 断言（需 Profiler 实测）。**残留 P2**：`CollectNear`（`HaulerDroneSystem.cs:185`）仍每帧 `piles.Sort`（CPU，委托通常被 Roslyn 缓存，不构成 managed alloc）；`LateUpdate` 每 3 秒/紧急 `JsonUtility.ToJson` 仍分配字符串；`HandleDamageResults:402-410` 每次掉落 new `GroundPile2/ScrapBatch`（事件路径）。空载/常态每帧集合分配已消除。 |
| **P1-02** | ✅ 已修复（静态，新增逻辑待单测） | `TickAcidStatuses:355-391`：`hp<=0` 时清零 Cryo/Acid/delay/caster；对所有 `hp>0` 部件（含 locked）调用 `status.Tick(dt)`，仅 `ticks>0 && !p.isLocked` 才生成酸伤害候选；`UseActiveGadget:323-343` 对 Cryo/Acid 增加 `!p.isLocked` 过滤，锁定泰坦核心不能再被存状态。**残留 P2-01**：`maxCaster`（`:358,370-388`）取本帧所有酸候选 `acidCasterLevel` 的最大值作为**整批** `toolLevel`，并非每个部件各自固定施放等级（若未来存在不同等级酸，低等级部件会按高等级硬度门槛结算）；`rawDamage` 仍固定 `45*ticks` 不随施放等级变化；`ElementalStatus.cs` 的 `ApplyAcid` 仍取 Max、`Valid` 未补 delay>0/等级上界。当前运行时只施加 Lv.3，实机无差异。 |
| **P1-03** | ✅ 已修复（静态，无文件级自动测试） | `Phase2RuntimeBootstrap.cs:15,53-59,75-84` 增加 `recoveredFromBackup`：`Load` 选中 `.bak` 时置 true；`Commit` 在恢复后先删除损坏主档再 `File.Move(temp, save)`，保留原有效 `.bak`，随后清除标记；正常路径仍 `File.Replace(temp, save, bak, true)`。**残留 P2**：删主档与 Move 之间存在非原子窗口（崩溃时会回退到旧 `.bak`，不丢数据但损失本次保存）；Commit 失败后无独立重试/`.tmp` 清理；`Phase2Rules` 未覆盖文件级回退流程。建议按第 6 节第 4 条做 Unity 文件回归。 |
| **P1-04** | ✅ 已修复（静态，需 Unity 构建验证） | `Phase2SceneBuilder.cs:145-159` 获取所有 `MeshRenderer` 并 `Bounds.Encapsulate`，将 `box.center` 设为 `InverseTransformPoint(b.center)`、`box.size` 设为 `b.size` 各轴最小 0.4m。**残留 P2**：`b.size` 是**世界 AABB 尺寸**，在部件带 yaw 旋转（如汽车 ±8°、泰坦板 120°/240°）且模型细长时直接赋给本地 `box.size` 会偏大/朝向不完全匹配；建议按渲染器 localBounds 或把世界 AABB 角点变换到本地重新求包围盒。需在 Unity 中确认各 prefab 碰撞盒与模型贴合、瞄准车/泰坦中部可命中。 |
| **P1-05** | ✅ 已修复（逻辑+新增断言，需完整周期测试） | `HaulerDroneSystem.cs:44-49`：`ComputeReturnDuration` 改为 `Math.Max(30f, (dist * 2f) / DroneCruiseSpeed)`；`Phase2Rules.cs:71-73` 断言 1m 近点返回 ≥30s。**残留 P2**：该 30s 是**返程计时下限**而非完整往返下限——`RunSameFrameCollection` 取货后同帧 `TickDrones` 会立刻扣掉一帧 `dt`（≤0.05s），实际最短约 29.95s；远距离时返回时长取 `2*dist/9` 而移动只需 `dist/9`，无人机到达据点后还会悬停 `dist/9`，完整周期约 `3*dist/9`，偏保守（不违反上限但可能偏离设计节奏）；`Phase2Rules` 仅断言函数返回值，未断言 `TickDrones(29.9s)` 不交付/`30s` 交付及返程存档。 |
| **P1-06** | ✅ 已修复（逻辑+新增断言） | `DamageAndGadgets.cs:89-101,141` 的 `ResolveBatchInto` 增加 `out bool coreJustUnlocked = protoTitan.RefreshUnlockAfterBatch()`；`BreakerAndTitan.cs:18-60,76-104`、`C4Service:204-227,242-297` 全部下传 out；`Phase2RuntimeBootstrap.cs:217-231,259-261,386-389,393-425` 捕获并传给 `HandleDamageResults`，解锁时播 `sfxTitanCoreUnlock` 与横幅。`Phase2Rules.cs:86-96` 断言解锁批次 `unlockedFlag && titan.coreUnlocked`。**残留 P2**：`ResolveBatchInto:101` 空候选提前 return 不调用 `RefreshUnlockAfterBatch`（外部直接改 HP 后空批次不会刷新锁）；`HandleDamageResults:395-397` 在 `results==null && coreJustUnlocked` 时循环 NRE（当前调用方均传非 null）；多枚 C4 同帧解锁语义仍见 P2-03。 |
| **P1-07** | ✅ 已修复（逻辑+新增断言） | `DamageCandidate` 增加 `isPrimary`（`DamageAndGadgets.cs:67-73`）；`ResolveBatchInto:103-110` 先按 `isPrimary` 降序再按 `part.id`；`C4Service.DetonateInto:262,286-292` 主目标 `isPrimary=true`、溅射 false；`PneumaticBreakerLogic.StrikeInto:31-54` 直接目标 true、震荡 false。`Phase2Rules.cs:75-84` 断言 id=19 主目标吃满 900、同父 id17 不被溅射。**残留 P2-02/P2-03**：父预算仍按乘前 raw 扣减（Cryo/弱点可突破父预算）；`piercingBonus` 仍是批次级 bool；多 C4 同帧核心解锁仍可能被后续 C4 溅射。 |
| **P1-08** | ✅ 已修复（逻辑+新增断言，需实机边界测试） | `Phase2SceneBuilder.cs:60-71` 增加四面实体 Barrier（高 3m，贴合地板 x±55/z[-22,98] 内侧）；`Phase2RuntimeBootstrap.cs:143,201-203` 记录 `spawnPos` 并在 `y<-3` 时 `Place(spawnPos)` 同时更新 `state.playerPos`；`Phase2EconomyAndSave.cs:154-156` `Validate` 检查 `playerPos` NaN 与 x≤58、z∈[-25,102]、y∈[-2,25]；`Phase2Rules.cs:66-69` 断言越界位置被拒。**残留 P2**：Validate 边界（x58/z102/y25）宽于实际围栏/地板（x±55/z[-22,98]），`trikePos` 仍未校验，加载存档 `Start:153` 未做碰撞/安全点检查（非法位置可能落围栏外后靠重生兜底）；玩家在读档时若 `y∈(-3,-2]` 处于坠落中会被 Validate 拒绝。 |

### 8.2 复审结论与剩余 P2

- **P0-01 与 8 项 P1 均已在当前代码中落实修复，未发现修复引入的新 P0/P1 回归**（静态复核；`Phase2Rules.cs` 新增 6 条回归断言覆盖 P0-01、P1-05 返回值、P1-06、P1-07、P1-08 边界，46 条断言由 Antigravity 报告通过，本次未重跑）。
- **门禁状态更新**：由「不通过（P0-01 阻断）」更新为 **「有条件通过静态复审」**——需在 Unity 6000.0.23f1 中按第 6 节实机复验：新局 F5/自动保存生成有效文件、`.bak` 恢复后备份仍有效、Profiler 空载/常态 `GC.Alloc=0 B/帧`、重新 Build Phase 2 后部件碰撞盒与瞄准命中、围栏/坠图重生、无人机 30s 周期与解锁音效/横幅。
- **P2 项（14 项）仍开放/部分开放**：
  - **P2-01 仍部分存在**：酸施放等级仅以批次最大 `maxCaster` 作为 `toolLevel`，未逐部件使用各自固定等级；`acidRemaining==0f`/delay/时长 clamp/NaN 防御未改。
  - **P2-02 仍存在**：父预算按乘前 raw 扣减，Cryo+弱点 2.0× 可突破预算；`piercingBonus` 批次级；空候选早退不刷新锁。
  - **P2-03 仍存在**：多 C4 同帧逐个 Detonate，首枚解锁后后续 C4 可命中核心。
  - **P2-04 仍大部分存在**：`Validate` 未校验 `layoutVersion/runSeed/next* 计数器/重复 batchId/pileId/chargeId/模板 tier,parentObjectId,isTitan*,isLocked,position/容量/fixed capacities/ownBreaker/spentTotal/protoTitan null/数组长度/胜利一致性`；且 `protoTitan==null` 跳过校验、`outerPartIds` null 可 NRE（仅补了 `startingGrant` 与 `playerPos` 基本范围）。
  - **P2-05 部分改善**：`LateUpdate` 已加 try/catch 并 `ClearPending`/提示/Log，但仍无 `OnApplicationQuit/OnApplicationPause` 保存、`Load` 双坏异常未在 `Start` 捕获显示、F5 先提示后提交、失败无重试/临时文件清理。
  - **P2-06 仍存在**：分项 floor（`SellInventory:105-107`）未改。
  - **P2-07/08/09/10/11/12/13/14 仍存在**（射线无 LayerMask/可选中 hp≤0/4m 回退、无商店/补给/道具模型/所有权门控、压缩/ID 边界、300 代理前序非近区优先、Editor 场景/构建设置/URP/Mixer/音频/模型规格、Stage 2 范围差距、测试缺口、浮点/NaN 边界等，详见第 4 节）。
- **建议**：P2 不阻断 Phase 2 原型验收，但 **P2-01/02/03/04 与存档/性能可信度直接相关**；建议在 Phase 3 开始前对 P2-01/02/04 做一轮收口，并补 `Phase2Rules` 对新加修复（尤其 P1-01/02/03/04/05 完整周期）的自动化/Editor 测试。
