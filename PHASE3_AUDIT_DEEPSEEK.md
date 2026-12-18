# Phase 3 门禁深度审计报告（DeepSeek）

- 审计范围：Phase 3 的 7 个 C# 文件 + `UnityProject/tools/tests/Phase3Rules.cs` + 直接依赖的 Phase 2 共用模块（只读静态审计）。
- 审计依据：`GDD.md` §3~§9、`TEAM_WORKFLOW.md` Phase 3 门禁、Phase 2 复审后的共用事务/存档实现。
- 约束：本次审计**未修改任何 `.cs` 文件**；`Phase3Rules` 的 386 条断言按交接说明“已通过”，本次**未重新运行** Unity Test Runner/独立测试与 Player 压测。
- 结论：**P0 = 0，P1 = 4，P2 = 14**。未发现新局无法启动、必然崩溃或“购买 Lv.8 资金闭环断裂”的阻断级问题；但 P1-01~P1-04 涉及 15 次三选一词条效果、读档重验/篡改拒绝、固定来源等级等门禁内容，建议修复并重跑规则测试与 Player 压测后再正式放行。

---

## 1. 严重度总表

| 编号 | 级别 | 位置 | 标题 | 核心影响 |
|---|---|---|---|---|
| P1-01 | P1 | `Phase3EconomyAndSave.cs:13-33,45-90`；`Phase3RuntimeBootstrap.cs:599,608,918,1009,1069` | 多个词条效果与名称/GDD 不一致，重装冲撞车斗 +20% 完全缺失 | 15 次三选一的实际收益错误：选“车斗+20%”容量不变；“奇点共振”全局拾取 +20%；引信/回收接力/弱点打击未按 GDD 实现 |
| P1-02 | P1 | `Phase3RuntimeBootstrap.cs:184-197`；`Phase3EconomyAndSave.cs:166-178` | 已完成词条历史与一次性词条标记未做读档重验，可伪造词条构筑 | 篡改 `perks.picked` 的 13 个 true 组合或提前写入 `oneShotSaleBonusPct/oneShotNextHitBonus`，仍可通过 `Read`/`ValidateSnapshot` |
| P1-03 | P1 | `Phase3RuntimeBootstrap.cs:147-160,182-183`；`Phase3EconomyAndSave.cs:371-447` | `nextDroneId` 只校验 `>maxDroneId`，篡改存档可被接受并在下一次买无人机后永久保存失败 | `droneId` 要求 1..n 连续但计数器可跳号；买下一台后 `ValidateSnapshot` 永远失败，F5/自动保存持续报错 |
| P1-04 | P1 | `Phase3RuntimeBootstrap.cs:1024`；`Phase3TitanAndChunkSystem.cs:159-165` | 强酸腐蚀弹施放等级绑定当前手持工具等级，违反“伤害道具固定来源等级” | 切 Lv.8 量子再按 G 可获得 Lv.8 酸蚀 DoT/硬度穿透；切 Lv.1 手锤则酸蚀几乎无效；酸蚀强度随工具切换跳变 |
| P2-01 | P2 | `Phase3RuntimeBootstrap.cs:1267-1288` | `OptionalBudget()` 只预留未来工具，不预留 GDD 要求的本幕背包/磁铁中位扩容预算；注释称“不统计 T6 收益”但会统计已实现的 T6 库存/现金 | 可选消费预算偏宽；已验证主线工具资金闭环不会因此断链，但不符合 GDD §5/§6 的预留口径 |
| P2-02 | P2 | `Phase3EconomyAndSave.cs:92-149`；`Phase3TitanAndChunkSystem.cs:342-367` | 清理权重阈值按“已拆件数/总件数”而不是 GDD 的固定部件权重；后续抽牌未实现流派联动/前置/自由牌优先规则 | 发牌节奏与构筑成型路线偏离 GDD §7；不同价值/体积部件破拆贡献相同 |
| P2-03 | P2 | `Phase3EconomyAndSave.cs:122,140-146` | 词条抽牌哈希 `Math.Abs(int.MinValue)` / int 乘法溢出风险 | 特定 `runSeed` 或后续哈希值命中 `int.MinValue` 会抛 `OverflowException`，抽牌/读档 pending 重验中断 |
| P2-04 | P2 | `Phase3RuntimeBootstrap.cs:1043-1051` | 酸蚀到期那一跳仍通过 `piercingBonus=true` 获得 -1 硬度，且 `Add` 参数借用穿甲语义 | 违反“状态到期恢复原硬度”“穿甲雷仅自身命中”；酸蚀到期 tick 可多打一跳降门槛伤害 |
| P2-05 | P2 | `Phase3RuntimeBootstrap.cs:916-928` | 极寒剥离只把“本次命中产生的新掉落”精件化；本次未跨阈值/未掉件时精件收益丢失，不处理既有未兑付掉落 | 与 GDD §7“把一件未兑付的既有掉落标记为精件”不完全一致 |
| P2-06 | P2 | `Phase3EconomyAndSave.cs:371-547`；`Phase3RuntimeBootstrap.cs:147-198` | 两套存档校验严格度不一致；直接 `Validate` 漏项更多；`TrackBatches` 不追踪未压缩子批次 ID | Phase3Rules/Phase3Validation 直接调用的 `Validate` 会接受运行时 `Read` 会拒绝的状态（`startingGrant>0`、`layoutVersion>1`、`runSeed>1e9`、非泰坦 `isLocked`、车辆顺序、死亡件状态等） |
| P2-07 | P2 | `Phase3TitanAndChunkSystem.cs:92-113`；`Phase3RuntimeBootstrap.cs:688-699` | `TryHubAutoUnload` 速度参数本身未取绝对值，依赖调用方；空车进区不预置 `unloadLock`；高速入区后停车仍可交付 | 当前运行时传入 `Mathf.Abs(speed)` 不会倒车绕过，但方法/测试直调可传负速；空车在区内装货后可立即交付，未严格执行“一次进区锁” |
| P2-08 | P2 | `Phase3RuntimeBootstrap.cs:212-246,381-393,1381-1418` | 移动/冷却期间几乎每帧 `Changed()`，每 3 秒在主线程执行完整 `ValidateSnapshot` + 两次 `JsonUtility.ToJson` + `Substring/Concat` + 同步原子磁盘写 | 稳态逐帧无托管分配，但存档周期产生持续 GC 与 I/O 毛刺；与“常态拆解/拾取 0 B GC/帧”压力验收存在风险 |
| P2-09 | P2 | `Phase3RuntimeBootstrap.cs:952-985,1216-1229` | 掉落/压缩拆分/新代理仍是事件式 `new`：`GroundPile2`、`BatchInventory`、`ScrapBatch`、split/packed 库存、`Instantiate` | 破段/终结/新掉落帧产生 GC；稳态空闲与 `Update/RefreshHUD/SyncViews/TickStatus` 本身无分配 |
| P2-10 | P2 | `Phase3RuntimeBootstrap.cs:448-483,724-744` | 步行上下车/装车只按 5.2m 距离触发，不检查准星、遮挡或朝向；读档不恢复玩家朝向 | 与 GDD §5“步行 E 仅触发准星上的驾驶座/车斗”不一致；可隔墙/背对车辆交互；读档后固定朝北 |
| P2-11 | P2 | `Phase3RuntimeBootstrap.cs:987-1034,1067-1081`；`CompressionService`（Phase 2） | 元素/黑洞范围效果不做遮挡/地面吸附；背包 12 格时黑洞无条件拒绝（即使附近松散件可装下）；`CollapseLoosePiles` 仍可能生成多个金属球 | 可能隔墙喷涂；黑洞可用性提示过于保守；GDD §6“吸成一颗高密度金属球”未完全满足 |
| P2-12 | P2 | `Phase3RuntimeBootstrap.cs:604-650,665-672`；`HaulerDroneSystem.cs` | Phase 3 自维护无人机返程/结算账本，未复用 Phase2 Tick；无人机交付不应用 `oneShotSaleBonusPct`；返程时长 `max(30,2*dist/9)` 与移动逻辑需持续对齐 | 双份逻辑漂移风险；一次性报价词条对无人机交付是否生效存在口径歧义；返程计时/移动重复计算 |
| P2-13 | P2 | `Phase3TitanAndChunkSystem.cs:71-84`；`Phase3SceneBuilder.cs:381-410,837-867` | T5 四个 Lv.6 先行件在 z=50 被 `GetZoneAt` 归为 T3；`BuildHubComplex` 忽略 `hubPos` 参数；SSAO 反射字段依赖 URP 版本；`BuyVehicle` 未同步载具根 Transform | 区域提示/BGM 与 zoneId 不一致；场景复用脆弱；URP 升级风险；购车依赖场景根已在车位且旋转为 0 |
| P2-14 | P2 | `Phase3Validation.cs:1-327`；`Phase3Rules.cs` | 验证/测试盲区：未覆盖 OptionalBudget、上下车/召回/卸货重入、区块隐藏与计时器、15 词条实际效果、0 B GC、斜坡净空高度 | 规则测试全绿仍漏掉 P1-01~04 与若干边界；门禁信心不足 |

---

## 2. 关键核查矩阵

### 2.1 T1→T5 零词条买齐 Lv.8 与 `OptionalBudget()`

**结论：资金闭环成立，无 P0/P1 主线工具断链；OptionalBudget 对“未来工具”的预留逻辑正确，但口径未完全对齐 GDD。**

按 `Phase3SceneBuilder.cs` 写死数据与 `Phase3Catalog.Tools` 价格重算（零词条、零分拣、全部按基础价卖出）：

| 阶段 | 可拆件（req=当前等级） | 收入 | 买下一工具 | 买后余额 |
|---|---|---:|---:|---:|
| Lv.1 | T1 18 件 | 924 | Saw Lv.2 420 | 504 |
| Lv.2 | T2 15 件 | 6,760 | Breaker Lv.3 2,400 | 4,864 |
| Lv.3 | T3 req3 8 件 | 17,600 | Torch Lv.4 9,500 | 12,964 |
| Lv.4 | T3 req4 18 件 | 67,860 | Sonic Lv.5 32,000 | 48,824 |
| Lv.5 | T4 req5 10 件 | 122,400 | Plasma Lv.6 110,000 | 61,224 |
| Lv.6 | T4 req6 14 件 + T5 req6 8 件 | 241,080 + 432,000 | Magnet Lv.7 360,000 | 374,304 |
| Lv.7 | T5 req7 22 件 | 1,663,200 | Quantum Lv.8 1,100,000 | **937,504** |

- 总基础产值 = 2,551,824；工具总价 = 1,614,320；与 `Phase3Validation.CheckProgression` 日志口径一致。
- `OptionalBudget()`（`Phase3RuntimeBootstrap.cs:1269-1288`）按 `level = highestToolLevel..7` 逐层加入“当前层可拆剩余件 + 未来恰好新解锁层”，并减去每层工具价，再取与当前钱包的最小值；不会重复计算已掉落/已入账件，且工具购买入口在 `Purchase`（1385 行）用 `i != 0` 豁免，因此**不会误锁主线工具**。
- 已确认的偏差：
  1. 未预留 GDD §5/§6 要求的“本幕中位路线背包/磁铁扩容”预算（P2-01）。只预留工具价， OptionalBudget 比 GDD 口径更宽。
  2. 注释（1267-1268 行）写“Never count T6 proceeds”，但 `liquid` 初值包含 `wallet/bag/vehicles/drones/groundPiles`；玩家若已用 Lv.7 拆掉 T6 外组并卖掉，已实现的 T6 收益会被计入。该行为不会造成断链（钱已真实到账），但注释与实现不一致；未拆 T6 的 `p.zoneId > 5` 已跳过。
  3. 背包 12 格仍可分批拾取/交付所有 T1~T5 掉落（`Drop` 对量子压缩包按 `BagCapacity*2` 分拆，12 格最大包 24 原始件/12 槽），不存在“必须背包扩容才能通关工具主线”的硬锁。

### 2.2 三款载具、上下车、召回、卸货与机甲

**已静态验证成立：**
- 载具三款参数与 GDD §5 一致（价格/容量/升级价/速度/转向/硬度/吸盘/压缩/悬浮）。
- `VehicleState.RecallToGarage()`（`Phase3TitanAndChunkSystem.cs:67-73`）只改位置/朝向/`unloadLock`，**不触碰 cargo、不触发售价**；运行时 `Recall`（`Phase3RuntimeBootstrap.cs:542-553`）先做泊位 `Obstructed` 检查，失败不移动；商店召回经 `Purchase -> Recall`，不会售卖（`CollectAndSell` 在 `recalled` 时直接返回）。
- `TryHubAutoUnload`（`:92-113`）与 `CollectAndSell`（`Runtime:688-699`）用矩形平台 `ClosestDockPoint` 把“到边缘距离”折叠为径向距离：`platformRadius=0.02`、`leaveRadius=1`，出售后 `unloadLock=true`，必须离平台边缘 >1m 才解除；运行时 `currentSpeed` 传 `Mathf.Abs(speed)`，倒车负速不会绕过。`Start`（`:292`）对已在卸货区 1m 内的车辆强制上锁，满足“读档在区内须离区再进”。
- 下车 `FindExit`（`:493-505`）生成 8 个方向候选并调用 `SafeFoot` 检查地面法线/胶囊净空/边界；失败保留驾驶并提示。载具驾驶采用 ≤0.45m 子步进 + `Ground` + `Obstructed`，`Obstructed` 对可行走斜坡 BoxCollider（`up.y ∈ (0.7,0.99999)` 且脚下贴合）放行，对普通碰撞体阻挡；防穿透与斜坡逻辑完整。
- 机甲车载钻 `GetMountedDrillLevel` 封顶 6（`Phase3TitanAndChunkSystem.cs:80-85`），运行时 `TickTools` 以 `level-1` 取工具 DPS 并固定 0.14s 间隔；`VehicleAttachment` 来源无法伤害泰坦核心。
- 车载压缩 `CompressCargo` 仅 Mech 支持、仅压当前车斗未压缩批、单次调用不重入；`CompressionService` 保留已压缩包，重复按 C 返回 0。

**仍需修复/注意：**
- P1-01：`picked[3]` 重装冲撞只把撞击伤害 ×2（`Runtime:599`），**车斗 +20% 从未实现**；`VehicleState.Valid`/存档校验仍按 `spec.cargoCapacities[tier]` 严格相等，修词条时必须同步容量校验口径。
- P2-07：`TryHubAutoUnload` 内只判断 `currentSpeed > 6`，若测试/未来调用传有符号速度，负速会绕过；空车进区不设 `unloadLock`，可停在区内通过商店装车后直接触发一次交付；高速入区后停稳仍可交付（当前是“区内低俗即可”，不是严格“低速驶入”）。
- P2-10：上下车/装车仅 5.2m 距离判定，没有准星/遮挡检查；与 GDD §5 描述不符。
- P2-13：购车成功后未把 `vehicleTransforms[index]` 同步为 `v.position/yawDegrees`；当前依赖场景根已在车位且旋转为 0，属脆弱假设。

### 2.3 12 部件泰坦 4 组锁与核心量子独占

**已静态验证成立：**
- 场景装配：4 组 ×3 件，外两组 `requiredToolLevel=7`，内两组=8，核心=8 且 `Titan12System` 绑定 4 组数组；`SyncLocksFromPartHp` 按“前组全灭才开下一组”推导 `currentUnlockedGroup/coreUnlocked/coreDestroyed`。
- 组切换严格在伤害批处理结束后：`Phase3DamageResolver.ResolveBatchInto` 只在批次循环结束后调用 `titan.RefreshAfterBatch`（`Phase3TitanAndChunkSystem.cs:398-399`）；C4 循环每个 C4 传 `deferTitanRefresh=true`，全部 C4 处理完后 `TickStatus` 统一刷新一次（`Runtime:1081-1090`），**同帧多 C4 不会出现中途解锁下一组/核心被同帧 C4 溅射的时序漏洞**。
- 核心独占：`Phase3PartState.ApplyHit`（`:153-157`）要求 `source == QuantumHandheld && toolLevel >= 8`。因此：
  - 量子左键（t7 primary）传 `QuantumHandheld` + level8，可伤核心；
  - 量子右键轨道轰击传 `OrbitalStrike`，Reject；
  - C4 传 `GadgetExplosive`，Reject；酸蚀 tick 传 `GadgetAcid`（且 Deploy 已跳过 `isTitanCore`），Reject；车载钻/撞击传 `VehicleAttachment`，Reject；其余工具 `ToolNormal`，Reject；
  - 锁定组/核心由 `Add`/`ResolveBatchInto` 双重跳过，酸/穿甲对 `ImmuneToHardnessBypass`（锁定、所有 `isTitanPart`、核心）不降门槛，符合“所有 T6 采用原始门槛”。
- 核心 `isTitanCore` 与组锁状态在存档中被 `Phase3SaveSnapshot.Validate`（`:490-516`）校验：组 ID 唯一、组内锁定与存活状态、锁定组不可受损、核心锁定/解锁/清零与 `coreDestroyed`/`victory` 一致。

**边缘问题：**
- P1-04：酸蚀施放等级取 `Tool.level`，虽然泰坦对酸蚀降硬度免疫，但高等级酸蚀 tick 仍可能以高 toolLevel 通过 T6 原始门槛造成 DoT，且普通目标酸蚀强度随手持工具变化。
- P2-04：酸蚀到期 tick 通过 `piercingBonus=true` 强制保留减硬度，最后一跳不符合“到期恢复原硬度”。
- 建议补一条规则测试：解锁到核心后，对核心逐一调用 Quantum左键/Orbital/C4/酸蚀 tick/车载钻/满级 `ToolNormal`，并断言只有左键改变 hp；以及同帧多 C4 在最后一件外组死亡时核心不受伤、下一组不提前受伤。

### 2.4 4×4 区块剔除、隐藏区块与 0 B GC

**已静态验证成立：**
- `WorldChunkGrid` 常量/坐标/激活 3×3 掩码/16 区块索引与验证一致；`UpdateChunks` 只切换 `chunkRoots[i].gameObject` 激活，玩家、载具根不挂 chunk（`Start:290` 还做了防御性重挂）。
- 隐藏区块**仅影响 GameObject/Collider/代理显示**，逻辑状态不删：`state.parts`、`state.groundPiles`、`activeC4s`、`drones`、`part.status` 全部保留；`TickStatus` 遍历全部 `state.parts`（含隐藏），酸/霜计时与 C4 引信按逻辑时钟推进；`TickDrones` 全局推进在途交付；`SyncViews` 只隐藏不在激活掩码或 >65m 的代理，不删除地面批次。
- `SyncViews`（`:1230-1265`）复用 `proxyIndices/proxyDistance/used/pool`，接近 300 代理上限时仅按最近优先级换入；`Proxy` 仅当池容量不足时 `Instantiate`，稳态无新集合。
- 逐帧分配审查：
  - `Update`/`Simulate` 常规路径：输入、结构体 `Vec3/Vector3`、非分配物理查询 `RaycastNonAlloc/OverlapBoxNonAlloc/OverlapCapsuleNonAlloc`、复用 `hits/results/surfaceHits/overlaps/singleDrone`，无 LINQ/闭包/委托/隐式装箱。
  - `RefreshHUD`（`:1479-1688`）：区域/Bearing/锁级/距离/秒数/提示均为静态字面量或预构建数组，仅缓存值变化时做 `ToString/拼接`；逐帧 idle 无新字符串分配。
  - `SyncViews`/`TickStatus`（除掉落/事件）：无新托管对象；`foreach` 用的都是 `List<T>` 结构体枚举器，无装箱。
  - `HaulerDroneService.RunSameFrameCollection`/`CollectNear` 使用静态 `scratchOrderedDrones`、`singleDrone` 复用；Phase3 逐无人机传单元素列表避免了排序委托分配。
- 因此**稳态 Update/RefreshHUD/SyncViews/TickStatus 未发现每帧隐式装箱、string 拼接、LINQ 或委托分配**。

**GC/I/O 风险（P2-08/P2-09）：**
- `Simulate` 在移动/冷却/技能计时期间频繁调用 `Changed()`；`LateUpdate` 到达 3 秒后执行 `Flush`：`ValidateSnapshot` 内多处 `new HashSet` + `JsonUtility.ToJson(state)` + `JsonUtility.ToJson(clock)` + 两次 `Substring` + 字符串拼接 + 同步 `WriteAtomic`。这不是逐帧分配，但在持续移动/拆解中会周期性产生 GC 与磁盘 I/O 毛刺，Player 压测 60 秒内必定出现，建议改为事务后延迟序列化/后台线程写盘，或至少在空闲/打开菜单时保存。
- `Drop`（`:952-985`）在跨阈值/终结时 `new GroundPile2/BatchInventory/ScrapBatch`，量子小背包分拆还会创建 `split/packed` 库存；代理首次出现时 `Instantiate`。建议为掉落与压缩包对象池化，并评估 0 B GC 验收是否只统计稳态拾取/移动帧。
- 注意：`Phase3Rules` 的 386 条断言主要覆盖规则/守恒/备份恢复，不测量上述 GC；需在 Player 用 Profiler 验证。

### 2.5 15 次三选一与全量存档守恒

**已静态验证成立：**
- 里程碑公式：首次交付 1 次 + `floor(clearRatio/0.065 + 0.0001)` 最多 14 次，总上限 15；跨阈值在一次 `EvaluateMilestones` 内排队 `pendingCount`，不会超过 15 次。
- 发牌：首抽从 4 个起手 [0..3] 中跳过 `seed%4` 抽 3；后续从已选之外永久池抽 3；池不足 3 时固定 `{15,16,17}` 一次性选项；`Choose` 每次消费 `pendingCount` 并递增 `draftsCompleted`，选完立即准备下一抽。
- 待选牌读档重验：`ValidateSnapshot` 用相同 `seed/draftsCompleted/picked` 重新 `EnsureChoicesReady` 并比较 3 个选项（`:190-197`）；`ValidateSnapshot` 还校验 `draftsIssued == earned`、`pendingCount`、`picked` 数量与 `firstSaleGranted` 对 `soldRawCount` 的一致性。
- 守恒：`Sold + Bag + 3 Vehicles + 4 Drones + Ground == Paid Parts`（原始件数与基础价值），`TrackBatches` 检查批次 ID 全局唯一（含压缩包子 ID），`nextBatchId/nextPileId/nextChargeId/nextDroneId > max`；压缩/分拆/转移/精件/量子分拆均保持原始件数与基础价值不变量。
- 现金守恒：`wallet + spentTotal == startingGrant + soldBaseValue + soldBonusValue`，`soldBonusValue <= 40% base`；`spentTotal >=` 由当前配置反算的最低消费；新局 `startingGrant=0`。
- 原子存档：继承 `Phase2AtomicSaveStorage` 的临时文件+Flush+Replace/备份恢复；`Start` 对双坏档 catch 后置 `readOnly=true`，`Changed/Flush/F5` 全部阻止覆盖，保留原文件；从备份恢复后以 `RecoveredFromBackup` 修复主档且不覆盖好备份。

**P1/P2 归档：**
- P1-02：**已完成词条历史未重验**。`ValidateSnapshot` 只数 `picked` 中 true 的个数（`count == min(13,draftsCompleted)`），不验证这些词条是否确实由种子抽牌/选择产生；`pendingCount==0` 时不再重放任何抽牌。`Phase3PerkState.Valid` 对 `oneShotSaleBonusPct/oneShotNextHitBonus` 只检查取值域（0/5、布尔），不验证其只可能来自耗尽兜底（至少完成第 14/15 抽后）；`clock.sprintArmed` 同样可任意伪造。复现：取一份完成 15 次选牌的合法档，修改 `perks.picked` 为任意其他 13 个 true（保持数量 13），或在仅完成 13 抽的档把 `oneShotSaleBonusPct=5/oneShotNextHitBonus=true`、`clock.sprintArmed=true`，`Read/ValidateSnapshot` 仍通过。修复建议：保存 `chosenPerkIds[15]`（或每抽选项+选择序号）并在加载时按种子完整重放 `EnsureChoicesReady/Choose`，逐项比对 `picked`、一次性标记和 `clock.sprintArmed`。
- P1-03：**`nextDroneId` 跳号漏洞**。`Phase3SaveSnapshot.Validate:447` 只要求 `nextDroneId > maxDroneId`，而 `ValidateSnapshot:182` 要求已拥有无人机 `droneId == i+1`（1..n）。篡改档 `drones` 为 1..4、`nextDroneId=6` 可通过加载；随后 `Move.BuyDrone` 生成 id=6，下一次 `Flush -> ValidateSnapshot` 因 `drones[4].droneId==6 != 5` 永久失败，玩家无法再保存（且无人机不可出售/移除）。修复：由于无人机从不移除，强制 `nextDroneId == drones.Count+1`（或至少 `maxDroneId == drones.Count` 且计数器连续），并在 `Phase3SaveSnapshot.Validate` 同步检查 `drones[i].droneId == i+1`。
- P2-06：直接 `Phase3SaveSnapshot.Validate` 与运行时 `ValidateSnapshot` 严格度不一致：直接校验允许 `layoutVersion>1`、`runSeed>1e9`、`startingGrant>0`、非泰坦部件 `isLocked` 篡改、车辆 `kind` 与下标不匹配、车库点偏离、死亡件保留元素状态、`status.acidCasterLevel>highestToolLevel` 等；而 `Phase3Rules`/`Phase3Validation` 很多路径直接调用 `Validate`，导致规则绿灯但运行时 `Read` 可能拒绝，或反之。`TrackBatches` 对未压缩批次不把 `items[0].batchId` 加入 `seen`，可接受未压缩子批次 ID 重复/与后续计数器冲突（当前无游戏后果，但破坏批次 ID 唯一性契约）。建议将运行时额外检查全部下沉到 `Phase3SaveSnapshot.Validate`，提供统一 `ValidateForLoad/ValidateForSave`。
- P2-02/P2-03/P2-05：见总表与词条章节。

### 2.6 Editor 构建与 Phase3Validation

**已静态验证成立：**
- `Phase3SceneBuilder` 有 126 件部件（T1 18 / T2 15 / T3 26 / T4 24 / T5 30 / T6 12+核心 1），32 个模型文件与 5 首 BGM、全部 SFX 文件在工程中均存在；地面层9、边界/斜坡/平台/甲板/深坑/泰坦广场几何与 `CheckLayout` 检查相符；车辆根不在 chunk 内、Bootstrap/Player 不挂 chunk；Build Settings 注册已做。
- `Phase3Validation` 覆盖模型/音频/Mixer/布局/斜坡中心线净空/新局快照/泰坦组/资金闭环/备份恢复/双坏档保留，设计合理。

**P2 项：**
- P2-14：Validation 未检查 `OptionalBudget`、`TryHubAutoUnload` 的进入/离开/召回/读档锁、上下车候选、隐藏区块计时/掉落、15 词条实际效果、`Flush`/Player 0 B GC；斜坡检查只做中心线 1.6m 半径盒且垂直范围约 +0.65..+3.05m，未覆盖大型载具/机甲顶部及门架横梁净空。
- P2-13：`Phase3SceneBuilder` 中 T5 四个 `zoneId=5` 的 Lv.6 先行件放在 z=50，被 `WorldChunkGrid.GetZoneAt` 判为 T3（HUD/BGM 区域提示不一致）；`BuildHubComplex(Transform parent, Vector3 hubPos)` 完全忽略 `hubPos`，改用硬编码世界坐标（当前 `worldStatic` 在原点才正确）；SSAO 字段仍通过 `SerializedObject.FindProperty("Source"/"Intensity"/"Falloff")` 反射，URP 版本升级存在静默失败风险。
- P2-11/P2-12：见总表。

---

## 3. 建议修复顺序（放行前）

1. **P1-01 词条效果**：先统一以 GDD §7 为准修正 15 个词条名称/效果；至少补齐 `picked[3]` 载具车斗 +20%（注意同步 `VehicleState.Valid`、`Phase3SaveSnapshot.Validate`、`BuyVehicleCargoUpgrade` 和 HUD），把 `picked[7]` 从全局 `PickupRadiusMultiplier` 中拆出，单独实现金属球/黑洞范围，补上引信、回收接力、弱点打击的真实机制或明确降级说明；为每个词条增加“选项效果”单测。
2. **P1-02/P1-03/P2-06 存档校验**：保存并完整重放词条选择历史/一次性标记；强制无人机计数器连续；把所有加载级校验下沉到 `Phase3SaveSnapshot.Validate`，统一 `Read`/`Phase3Validation`/`Phase3Rules` 的验证口径，并补篡改用例。
3. **P1-04 酸蚀来源等级**：改为固定道具来源等级（并明确对应解锁档/上限），同时修正 P2-04 到期 tick 的硬度判定，不要把 `piercingBonus` 当酸蚀内部标记。
4. **P2 性能与体验**：将 3 秒自动保存从“持续移动/冷却”路径移出或改为后台/事务后保存；对掉落/压缩对象池化；修复上下车准星/遮挡、空车卸货锁与区域标签；补 Validation 场景与 Player 压测。

---

## 4. 审计声明

- 本报告基于当前工作区源码静态审查，未运行 Unity，也未修改任何 C#/场景/测试文件。
- 引用行号为当前文件实际行号；Phase 2 共用类（`ElementalStatusState`、`Phase3PartState.PaidPieces/ThresholdMask`、`Phase2AtomicSaveStorage`、`HaulerDroneService`、`CompressionService`）按 Phase 2 Round 2 复审后的实现核对。
- 本次未重新执行 `Phase3Rules.cs` 386 条断言；建议在修复 P1 后同时重跑规则测试、`Phase3Validation` 与 Player 60 秒压力场景（含 Profiler GC）。
