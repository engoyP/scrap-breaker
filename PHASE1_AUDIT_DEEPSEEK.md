# Phase 1 边界漏洞与质量审核报告（DeepSeek · QA & Edge-Case Auditor）

> **审核对象**：`D:\Program Filme\GAME\UnityProject\Assets\_Project\Scripts\`（30 个运行时脚本 + 2 个 Editor 脚本）
> **对照基准**：`D:\Program Filme\GAME\GDD.md`（GDD v4）、`D:\Program Filme\GAME\ArtAudio\ART_AND_AUDIO_SPEC.md`（Art & Audio Spec v1）、`D:\Program Filme\GAME\TEAM_WORKFLOW.md`
> **辅助核对**：`UnityProject\README.md`、`UnityProject\tools\tests\Phase1Rules.cs`、`UnityProject\tools\tests\run_rules.ps1`、`Phase1SceneBuilder.cs` 生成的场景布局、`ColdNight.mixer`、`ColdNight.shader`
> **审核日期**：Phase 1 Vertical Slice 交付后首次门禁审计
> **审核方式**：全量 C# 静态逐行审计 + 守恒不变量推演 + 场景坐标/碰撞体/图层几何核验。**本次未修改任何 Unity C# 代码**，仅输出本报告。
> **验证限制**：当前工作区快照中没有 `Assets/_Project/Generated/`、`Assets/_Project/Scenes/` 以及 `.meta` 文件，且未能在 Unity Editor / 独立 Player / Profiler 中实机执行 `Build Phase 1`、`Validate Phase 1` 与 60 秒压测；因此运行时表现、GC 实测与 Windows 文件替换行为以静态审计与代码路径推导为准。建议 Codex 在修复后按第 6 节清单在 Unity 6000.0.23f1（URP 17.0.3）中逐项实机复验。

---

## 0. 审核结论摘要

| 等级 | 数量 | 说明 |
| :--- | :---: | :--- |
| **P0（Blocker）** | **0** | 未发现会在 Phase 1 正常流程中稳定阻断首卖→购锯→购三轮→装卸→读档→通关的确定性缺陷 |
| **P1（Severe）** | **4** | 1) HUD/UI 每帧 IMGUI 字符串与绘制分配违反 0 B GC 基线；2) 每次拆解/装卸/售卖都同步全量 JSON 存档 + Windows 文件替换，产生常态 GC 与主线程 I/O 尖峰；3) 圆锯「猛推」热量模型与 GDD 相反，且空挥/锁定态可误触发过热；4) 分拣加成可叠到 +30%，超过 GDD「精密分拣最高 +15%」，并与未来精件 +25% 的 1.40× 封顶冲突 |
| **P2（Suggestion）** | **15** | 见第 4 节（含 Phase 2+ 扩展性硬编码、存档校验盲区、浮点阈值回读、Windows 存档健壮性、消息覆盖、持久化脏标记缺口、编辑器脚本风险与测试缺口等） |

**门禁建议**：Phase 1 核心交易、库存守恒、部分 HP 读档、卸货锁读档、车斗守恒、待选牌恢复、`.bak` 回退、硬度门槛与安全下车胶囊检查在静态推演下**逻辑成立**（详见第 5 节“已验证通过项”）。但 **P1-01～P1-04 会直接违反 GDD 的性能基线与工具/经济规格，建议在交付试玩前修复**；P2 中与存档校验、Phase 2 扩展性相关的条目建议排入紧邻迭代。

---

## 1. 发现总表

| ID | 等级 | 类别 | 标题 | 关键位置 |
| :--- | :---: | :--- | :--- | :--- |
| P1-01 | **P1** | GC / UI | HUD 与菜单 `OnGUI` 每帧字符串拼接与高频 `GUI.DrawTexture`，常态拆解/拾取非 0 B GC | `UI\HUDController.cs:80,102,111-120,130,146,163`；`UI\ShopUI.cs:10,12,18`；`UI\PerkDraftUI.cs:14` |
| P1-02 | **P1** | 性能 / 存档 | 每次 Break / 装卸 / 售卖都在 `LateUpdate` 同步全量快照 + JSON + 临时文件替换；GC 与磁盘尖峰 | `Core\GameBootstrap.cs:164,236-242,285-307`；`Save\SaveManager.cs:38-46`；`Save\SaveDataSchema.cs:22-82` |
| P1-03 | **P1** | 状态/工具 | 圆锯猛推语义与 GDD 相反（加 0.5 热而非消耗一半），空挥/锁定/无目标也加热情形与冷却；过热边界不严谨 | `Tools\SawHeat.cs:8-20`；`Tools\ToolController.cs:62-72,85-96` |
| P1-04 | **P1** | 经济 | 分拣每级 +10%、最多 3 级 = +30%，超过 GDD「分拣最高 +15%」；未来精件 +25% 与 1.40× 封顶叠加会静默截断 | `Perks\PerkDraftSystem.cs:32-39`；`Economy\EconomyManager.cs:37-48`；`Core\GameBootstrap.cs:139-145`；`Editor\Phase1SceneBuilder.cs:183-192` |
| P2-01 | P2 | 库存/部件 | `PartState.Paid` 在 `pieces < 3` 时按位计数会超过真实件数，可超发/负数掉落并破坏存档校验 | `Scrap\IDamageablePart.cs:24-37` |
| P2-02 | P2 | 存档校验 | `SaveDataSchema.Valid` 只校验 `bonus <= soldBase*0.4`，未绑定 Sorting 等级；`ranks` 只校验总和未复现阶段选择 | `Save\SaveDataSchema.cs:42-52` |
| P2-03 | P2 | 存档校验 | `hp`/`heat` 浮点经 JsonUtility 回读后与阈值精确比较，边界可能误拒合法存档 | `Scrap\IDamageablePart.cs:16-22`；`Save\SaveDataSchema.cs:32,67-68` |
| P2-04 | P2 | 存档 I/O | Windows 原子替换缺少目录创建、`Flush(true)`/WriteThrough、`File.Replace` 失败回退与 `.tmp` 清理 | `Save\SaveManager.cs:12-15,38-46` |
| P2-05 | P2 | 扩展性 | Phase 1 常量硬编码（单价上限 45、堆上限 18、OnMap 80×90、tool≤1、rank≤3、3 次发牌）将阻断 T3+ 拾取与存档；`Choose` 无 rank 上限 | `Economy\InventorySystem.cs:13-14`；`Save\SaveDataSchema.cs:19-20,28,50-52,58`；`Perks\PerkDraftSystem.cs:32-39` |
| P2-06 | P2 | 存档/UI | 自动保存 `Notice("已保存")` 覆盖「出口被挡/车位被占用」等提示并长期压住 HUD 提示；`Save()` 失败后 `dirty` 已清空不重试 | `Core\GameBootstrap.cs:110-114,170,226-228,269,277,291-306` |
| P2-07 | P2 | 持久化 | 拾取、切换工具、上下车未置 `dirty`；强制结束进程会回滚这些进度；读档首帧被动拾取与坠图重生在回收站内会触发自动售卖 | `Core\GameBootstrap.cs:158-165,215,218-223,244-250,275-282` |
| P2-08 | P2 | 交互/经济 | `AtHub`（5m）与 `InDelivery`（3m）范围不一致：4m 处 Shift+E 提货会立即售卖，但普通自动交付不触发 | `Core\GameBootstrap.cs:23,35,221-243`；`Economy\ShopTerminal.cs:7` |
| P2-09 | P2 | 购买流程 | `Purchase(Trike)` 在 `Economy.Buy` 之前调用 `trike.Recall()`：购买失败也有副作用；AtHub 与车库碰撞盒有约 5cm 重叠区会误提示「请先离开三轮车位」 | `Core\GameBootstrap.cs:116-127`；`Vehicles\DumpTrikeController.cs:26-31,61-66` |
| P2-10 | P2 | GC/生成 | `Drop` 每次 new `PileState`/`InventorySystem`，`ObjectPool.Rent` 首次 Instantiate 且无预热；`SpatialGrid.Add` 新格 new List；堆掉落点可能落在未破坏部件碰撞体内 | `Core\GameBootstrap.cs:147-156`；`Core\ObjectPool.cs:18-27`；`Scrap\SpatialGrid.cs:14-20,44-50` |
| P2-11 | P2 | GC/CPU | 发牌 `Refresh` 构造 `List<int>`/`int[3]`；保存校验每次都 new `PerkDraftSystem`（待选牌时再分配一次 List/数组）；清场后每帧 `TotalPieces()` 遍历 31 部件 | `Perks\PerkDraftSystem.cs:15-30`；`Save\SaveDataSchema.cs:74-79`；`Core\GameBootstrap.cs:197-210` |
| P2-12 | P2 | 音频/性能 | `Mix` 每帧 `mixer.SetFloat("MusicDuckVolume", …)`；`Awake` 主线程生成 96,000 采样风声；Pause 未暂停非 UI 总线但 F5 提示只在 Interactive 生效；滑条不持久化 | `Audio\AudioManager.cs:42-52,60-85`；`UI\HUDController.cs:151-159`；`Core\GameBootstrap.cs:176-182` |
| P2-13 | P2 | CPU/性能 | 驾驶每帧 `Physics.SyncTransforms()`；交互射线每帧 `GetComponentInParent<ScrapPart>()`；HUD 每事件最多 48 段背包条 + 36 段弧形条 DrawTexture | `Core\GameBootstrap.cs:273`；`Player\InteractionRaycaster.cs:19`；`UI\HUDController.cs:75-79,113-114` |
| P2-14 | P2 | 物理/状态 | `TryExit` 未显式校验地图边界、胶囊查询含触发器（与 Restore 不一致）、`Restore` 备用安全点硬编码；驾驶时玩家根节点位置陈旧；`Restore` 仅在 OnMap 粗范围内即接受 | `Vehicles\DumpTrikeController.cs:68-82`；`Core\GameBootstrap.cs:93-98`；`Player\FirstPersonController.cs:26-32`；`Save\SaveDataSchema.cs:19-20,26` |
| P2-15 | P2 | 美术/音频规格 | HUD 面板 alpha 0.88 vs 规格 0.78、无 45° 斜切、锁定文案硬编码「LV.2 圆锯」、目标标签无材质/等级；持续切割无切口火花；主限幅器 -1.1 dBTP vs 规格 -1.0 dBTP；F5 在 Pause 页不响应 | `UI\HUDController.cs:12,58-65,80,101-104`；`Tools\ToolController.cs:85-96`；`Audio\PeakLimiter.cs:9`；`Editor\Phase1SceneBuilder.cs:299-319` |
| P2-16 | P2 | Editor 构建 | 程序化创建 URP Renderer/Pipeline 未显式初始化默认资源；SSAO 序列化字段路径未校验；`GameObject.Find("Paving")` 脆弱；`ConfigurePipeline` 在已有非空 feature 列表时不会补 SSAO；共享 `ScrapObjectData` 按模型覆写 `hp` 的模式有维护风险 | `Editor\Phase1SceneBuilder.cs:91-121,163-168,170-179,333-340,366-384` |
| P2-17 | P2 | 测试覆盖 | `Phase1Validation`/`Phase1Rules` 未覆盖首 T1 预算顺序、满包音效、读档后卸货锁/车斗/驾驶恢复、召回保货、圆锯锁定边界、HUD GC 与 Windows 文件失败路径 | `Editor\Phase1Validation.cs:16-92`；`tools\tests\Phase1Rules.cs:15-117`；`tools\tests\run_rules.ps1:4-9` |

---

## 2. P0（Blocker）审核结果

**未发现 P0。** 以下高风险路径已经逐条推演并确认在 Phase 1 数据与正常流程下成立（详见第 5 节）：

- 相邻转移/部分转移的价值守恒（`ScrapTransferService.TryTransferScrap`）。
- 经济不变量 `wallet + spent == soldBase + bonus` 与原始件/价值总量守恒（`SaveDataSchema.Valid`）。
- 第一次 T1 预算与「先买背包 + 磁铁仍可解锁圆锯」的预留逻辑。
- 半血部件读档后不会重复掉落已兑现阈值件。
- 卸货区锁在存档/读档后不会触发免费售卖；读档不会触发车斗倾倒。
- 车斗货物在召回、坠落召回、退出驾驶与读档中保持守恒。
- 待选三张牌及其顺序可恢复，且待选期间商店被关闭。
- 主存档损坏时 `.bak` 回退与修复路径成立。
- 硬度门槛在 `ToolController` 与 `PartState.Hit` 双重校验，无绕过。
- 下车出口的坡度/胶囊/安全间距检查在 Phase 1 场景几何下成立。

> 需要强调：上述结论是**静态逻辑成立**；P1-02/P1-01 的性能与 GC 违规仍可能在 60 秒压测中造成 P95/P99 超标，属于门禁性能风险，故列为 P1。

---

## 3. P1（Severe）详细发现

### P1-01 HUD 与菜单 `OnGUI` 每帧堆分配，违反「常态拆解与拾取 0 B GC/帧」

- **文件/行号**：
  - `UnityProject\Assets\_Project\Scripts\UI\HUDController.cs:83-164`（`OnGUI`），重点：
    - `:80` `"T" + target.data.tier + "  ·  " + Mathf.CeilToInt(target.state.hp) + " HP"`
    - `:102` `arrow + "  回收站  " + (int)home.magnitude + " m      /      清理  " + game.Cleared * 100 / game.parts.Length + "%"`
    - `:111` `"$ " + economy.wallet`
    - `:112` `(ratio >= 1 ? "满包返程  " : "背包  ") + bag.count + " / " + bag.capacity`
    - `:120` `"车斗  " + economy.cargo.count + " / " + economy.cargo.capacity`
    - `:130` `"E 装货  ·  Shift + E 取货    " + economy.cargo.count + " / " + economy.cargo.capacity`
    - `:146` `"已交付 " + economy.sold + " 件      总收入 $" + (economy.soldBase + economy.bonus)`
    - `:163` 通过 `Text(...)` 绘制 `game.Message`/`hint`
  - `UI\ShopUI.cs:10,12,18`（商店打开时每个 OnGUI 事件拼接金额/价格/已购）
  - `UI\PerkDraftUI.cs:14`（三选一打开时 `card.title + "      " + card.description`）
  - `UI\HUDController.cs:113-114` 每次 OnGUI 遍历 `bag.capacity`（12/24/48）调用 `GUI.DrawTexture`；`:75-79` 每次 OnGUI 绘制 36 段弧形血条
- **问题根因与影响**：
  - Unity IMGUI 的 `OnGUI` 每个事件至少触发 `Layout` 与 `Repaint`（输入事件时更多）。上述所有 `string + int` 拼接在每次 `OnGUI` 都创建新 `string`，常态行走/拆解下每帧至少 6～10 次小字符串分配（约 300～600 B/帧，且 GC 触发后产生尖峰）。
  - 这与 GDD §8「常态拆解与拾取 0 B GC/帧」、`TEAM_WORKFLOW.md` 性能漏洞门禁以及 `ART_AND_AUDIO_SPEC.md` 的低开销 HUD 目标冲突。`HUDController.Styles()`（`:20-31`）虽然在首次 `OnGUI` 才创建字体/皮肤（一次性分配可接受），但字符串分配是每帧持续发生的。
  - 另外 `HUDController` 每帧用 `GUI.DrawTexture` 画 12～48 个背包分格 + 36 段血条（双事件下可超过 100 次绘制调用/帧），CPU 开销偏高。
- **复现步骤**：
  1. 在 Unity 打开生成的 `Phase1.unity` 进入 Play。
  2. 打开 Profiler → Hierarchy，切到 `HUDController.OnGUI`（或 CPU Usage 的 GC Alloc 列），保持站立或持续用圆锯切割任意木箱。
  3. 观察每帧 `GC Alloc` 持续非 0（Layout/Repaint 各一次字符串拼接），GC 周期出现帧尖峰。
  4. 打开商店/三选一后同样每帧分配。
- **修复建议**：
  1. 将 HUD 改为**事件驱动 + 缓存字符串**：缓存 `walletText`、`bagText`、`cargoText`、`compassText`、`reticleHpText` 等字段，仅在对应数值变化（或冷却/状态变化）时用 `StringBuilder`/整数缓存重新生成；IMGUI 内只传引用。
  2. 避免每帧 `Mathf.CeilToInt` 与拼接；`Reticle` 标签按数值缓存（目标 hp 整数变化才更新）。
  3. 背包分格条与血条改为单张预生成纹理/一次 `GUI.DrawTexture` + 缩放，或用 `GUI.BeginGroup`/`GUI.DrawTextureWithTexCoords` 绘制进度条，消除 48+36 次分段绘制。
  4. 中长期建议按 GDD 性能基线将 HUD 迁移到事件驱动 uGUI/UI Toolkit Canvas，完全移出 IMGUI `OnGUI` 热路径；`ShopUI`/`PerkDraftUI` 也缓存按钮文本或仅在打开时构建一次。
  5. 回归：Profiler 连续 60 秒常态拆解与拾取 `GC Alloc = 0 B/帧`。

---

### P1-02 每次 Break / 装卸 / 售卖触发同步全量存档，违反存档触发范围与帧预算

- **文件/行号**：
  - `Core\GameBootstrap.cs:158-165`（`Break` 置 `dirty = true`，`:164`）
  - `Core\GameBootstrap.cs:231-242`（车斗 E 装卸置 `dirty = true`，`:241`）
  - `Core\GameBootstrap.cs:139-145`（`Sell` 置 `dirty = true`，`:144`）
  - `Core\GameBootstrap.cs:285-307`（`LateUpdate` 发现 `dirty` 即调用 `Save()`；`Save()` 内 `new PartState[parts.Length]`、`grid.Snapshot()`、`new SaveDataSchema`、`JsonUtility.ToJson`、`saves.Commit`）
  - `Scrap\SpatialGrid.cs:44-50`（`Snapshot` 每次 new `List<PileState>` + `ToArray`）
  - `Save\SaveManager.cs:38-46`（`Commit` 调 `Valid` → `JsonUtility.ToJson` 字符串 → `File.WriteAllText(temp)` → `File.Replace`/`File.Move` 主线程磁盘 I/O）
  - `Save\SaveDataSchema.cs:22-82`（每次 `Commit` 重新 `Valid` 全量校验并 `new PerkDraftSystem`、`expected.Refresh`，待选牌时再次分配 `List<int>`/`int[3]`）
- **问题根因与影响**：
  - GDD §8 明确「购买、交付、选牌、通关及手动保存请求合并，已提交事务结束后生成快照」；但实现把每次部件解体（一局 31 次）、每次车斗存取（可远多于 31 次）都标脏，导致每次动作后的 `LateUpdate` 都执行一次**完整 JSON 序列化 + 校验分配 + 临时文件写入 + `File.Replace`**。
  - 在 60 FPS 下，拆解/装卸本身就是最频繁的操作，`File.Replace` 在 Windows 上是同步文件系统事务，容易造成数毫秒到数十毫秒尖峰；叠加 P1-01 的常态 GC，直接威胁 GDD §8「P95 ≤16.7 ms、P99 ≤25 ms、常态 0 B GC/帧」。
  - 此外 `Save()` 在 `Commit` 前就执行 `dirty = false`（`:292`），若磁盘暂时失败（`catch` 分支 `:306` 仅 `Notice("保存失败")`），该次脏状态丢失且不会在下一帧重试，只能等待下一个事件或 `OnApplicationQuit` 的强制保存；期间崩溃会丢失进度。
- **复现步骤**：
  1. Play → 用锤子连续拆完两个起始木箱（每个木箱 3 次命中、1 次 Break），观察 `LateUpdate` 中 `Save()` 的 GC Alloc 与主线程耗时（Profiler Timeline 可见 `File.WriteAllText`/`File.Replace` 阻塞）。
  2. 对三轮车车斗反复 E/Shift+E 装卸，每次成功转移都会触发一次完整存档。
  3. 将 `phase1.json` 设为只读或锁定，触发 Break：HUD 显示「保存失败」，但 `dirty` 已为 false，后续帧不再自动重试，直至玩家手动 F5/退出。
- **修复建议**：
  1. 严格按 GDD 事务清单置 `dirty`：**购买、交付（bag/cargo 售卖）、选牌、通关、手动 F5/暂停保存**；`Break`、车斗 E 装卸不再每次即时保存，改为暂停/退出/定时节流（如 2～5 秒合并或切换区块/里程碑）保存，或至少把 `dirty` 合并到下一次允许的存档窗口。
  2. 若需要保存拆解进度，增加**节流/异步**：`Save()` 内复用预分配缓冲区（`PartState[]`、`PileState[]` 列表、`StringBuilder`），用后台线程/协程写入临时文件后再在主线程 `File.Replace`，并把 `Save` 请求合并为最多每 N 秒一次。
  3. `Save()` 中先 `bool wasDirty = dirty; dirty = false;`，仅在 `Commit` 成功后确认；`catch` 中恢复 `dirty = wasDirty` 并记录错误，允许下次重试（同时避免循环刷屏）。
  4. `SaveDataSchema.Valid` 在 Commit 前会重复计算 `expected.Refresh`；可将预算的期望结果与运行时校验共用同一实现并参数化，避免每次保存都分配 `List<int>/int[3]`。
  5. 回归：60 秒满负荷拆解/装卸 Timeline 中不再出现同步 File.Replace 尖峰，P95/P99 达标。

---

### P1-03 圆锯「猛推切入」热量模型与 GDD 相反，且存在空挥/锁定/冷却冻结边界

- **文件/行号**：
  - `Tools\SawHeat.cs:8-20`（`Tick`）
    - `:10` `push = push && heat <= .5f;`
    - `:11-15` `if (!locked && (held || push)) { heat = Math.Min(1f, heat + (push ? .5f : dt * .17f)); locked = heat >= 1f; return true; }`
    - `:17-18` 仅冷却分支释放锁。
  - `Tools\ToolController.cs:62-72`（`secondary`/`push` 在目标判定之前；`:63` `push = index == 1 && secondary && delay <= 0 && heat <= .5f;`；`:64-65` 先结算 `Cutting`；`:66-72` 之后才取 `part` 与计算伤害）
  - `Tools\ToolController.cs:85-96`（`:85` 无 `part` 直接 return；`:86-92` 硬度不足 return；`:93-96` 仅此处结算伤害/掉落/破坏）
  - `Core\GameBootstrap.cs:176-187`（仅 `Walk()` 调 `tool.Tick`，驾驶/暂停/商店/选牌期间不调，热量不冷却）
- **问题根因与影响**：
  1. **规格相反**：GDD §4 明确圆锯右键为「**猛推切入：消耗一半热量**造成瞬间高伤切口」。当前实现是仅在 `heat <= 0.5` 时允许发动，然后**增加** 0.5 热量（`heat = min(1, heat + .5)`），当 `heat == 0.5` 时立刻 `heat=1` 并锁死过热；它不是「消耗一半热量」，而是「花费半格热量+直接过热」，且无法在高温时使用高温爆发。Phase1Rules 单元测试 `Phase1Rules.cs:42-50` 固化了该反向行为（`"push locks"`）。
  2. **空挥/打在硬度锁部件上也会加热情形并进入冷却**：`push`/`Cutting` 在 `aim.Target` 与 `blocked` 判定之前就更新了热量；若玩家对空气或未来 T3+ 高硬目标右键，热量 +0.5、可能过热锁定并设置 `delay=.45`，但伤害为 0（`:85` 或 `:92` 提前 return）。左键持续切割同样会在无目标/被锁目标上空转升温并播放锯切循环音。
  3. **锁定态右键无反馈**：在 `locked == true` 且 `heat` 处于 `(0.15, 0.5]` 的冷却过程中，`ToolController.cs:63` 的 `heat <= .5f` 仍为 true，于是调用 `SawHeat.Tick`；但 `SawHeat` 因 `!locked` 为 false 走冷却分支返回 false，右键既不加伤害也不进入延迟，玩家只看到无响应（HUD 仍显示「过热冷却」）。功能上未造成伤害，但输入状态机边界不严谨。
  4. **热量的冷却只在 `Walk()` 的 `tool.Tick` 中执行**：进入驾驶/暂停/商店/三选一/胜利时 `SawHeat.Tick` 完全不调用，过热条与锁定状态冻结（包括暂停很久后回来仍锁死）；GDD 未定义此冻结行为，且与 `SawHeat` 注释「Only cooling can release the lock」的自动冷却语义不一致。
- **复现步骤**：
  1. 解锁圆锯，Play；对准空处按住左键约 1 秒，观察热量上升、锯切音播放（即使无目标）。
  2. 在热量 0.5 时按右键：圆锯立刻过热锁定并进入冷却；对照 GDD §4 应为消耗一半热量后造成高伤切口。
  3. 在过热锁定的冷却过程中（热量 0.4 左右）按右键：无任何效果与反馈。
  4. 过热锁定时进入商店/暂停/驾驶等待 10 秒再返回：热量条停在原值未降低。
- **修复建议**：
  1. 与设计确认后按 GDD 实现：推荐 `push` 仅在 `!locked` 时可用，发动时 `heat = Mathf.Max(0f, heat - 0.5f)`（或 `heat *= 0.5f`，按“消耗一半热量”字面），并保持 `locked=false`；若设计希望「高热量才可猛推」，应在 GDD 同步更新并写入测试。当前 `heat <= .5f` + `+ .5f` 与 GDD 相反，至少需修正其中一方。
  2. 把 `push` 与 `Cutting` 的判定移动到确认 `part` 存在且通过硬度检查之后，或区分「空挥视觉/音效」与「有效切割热量/冷却」：只有命中可拆目标且未触发硬度锁时才累积切割热量、设置 push 冷却与扣减耐久；空挥不应导致过热。
  3. `ToolController` 的 push 条件加入 `!overheated`，避免锁定态无响应；`SawHeat.Tick` 内部保持防御性 `push && heat <= .5f`（若保留现有消耗模型）。
  4. 将热量冷却从 `Walk()` 迁移到 `GameBootstrap.Update` 的每帧公共逻辑（暂停/商店/选牌时按设计决定是否冻结；至少驾驶与暂停退出后应一致），或在 `ToolController` 增加 `TickPassiveCooling(dt)` 由 `GameBootstrap.Update` 调用。
  5. 回归：新增/更新 `Phase1Rules.cs:42-50` 测试覆盖 push 消耗、无目标不升温、锁定态右键无效但不加延迟、冷却释放边界（`.15` 精确边界与跨帧冷却）。

---

### P1-04 分拣加成可叠到 +30% 超过 GDD +15% 上限；与未来精件 +25% 的 1.40× 封顶冲突

- **文件/行号**：
  - `Perks\PerkDraftSystem.cs:32-39`（`Choose`：`:35` `ranks[pending[index]]++;` 无单 perk 上限）
  - `Core\GameBootstrap.cs:139-145`（`Sell`：`:141` `Economy.Sell(inventory, Perks.Rank(Perk.Sorting) * 10)`）
  - `Economy\EconomyManager.cs:37-48`（`:41` `int premium = stock.baseValue * Math.Min(40, Math.Max(0, bonusPercent)) / 100;`）
  - `Editor\Phase1SceneBuilder.cs:183-192`（卡牌描述「交付收益 +10%」，Sorting 卡 `Card_Sorting`）
  - `Perks\PerkDraftSystem.cs:15-30`（Phase1 共 3 次发牌，因此 Sorting 最高 rank=3）
  - `Save\SaveDataSchema.cs:42`（校验 `e.bonus > e.soldBase * .4`，即允许最高 40%）
- **问题根因与影响**：
  - GDD §4/§6 规定「报价 = 批次基础价 ×（1 + 分拣加成 + 精件加成），最高 1.40×，整批向下取整。**分拣最高 +15%，精件 +25%**」。当前每级 Sorting +10% 且可叠 3 次，最高 **+30%**，超过分拣上限 +15%。
  - Phase 1 目前没有「精件标记/精件 +25%」实现，所以总报价最高 1.30×，暂时未触及 1.40× 总封顶；但一旦按 GDD §7「极寒剥离」和「精件 +25%」接入精件加成，现行 `Math.Min(40, bonusPercent)` 会把 30%+25%=55% 静默截断为 40%，导致分拣与精件的叠加收益不符合设计预期，且 `SaveDataSchema` 的 `bonus <= soldBase*.4` 只验证总百分比上限，无法发现分拣本身超标。
  - 取整本身正确：`baseValue + floor(baseValue * bonusPercent / 100) == floor(baseValue * (1 + bonusPercent/100))`；分批售卖（bag/cargo 分账）逐批 floor 只会使总额不高于整批 floor，不会产生刷钱漏洞。
- **复现步骤**：
  1. 正常游玩获得 3 次三选一，全部选择「精密分拣」（或写一个小脚本/单元测试直接 `PerkDraftSystem.Choose` 三次选择 Sorting）。
  2. 载入满车斗 T2 货物（例如 80 件×$30 = 2400 base）驶入卸货区售卖。
  3. 观察 `bonus` = 2400 × 30% = 720，总报价 1.30×；对照 GDD 分拣最多 +15%（应最多 360 bonus，总 1.15×）。
  4. 模拟加入精件 +25%（调用 `EconomyManager.Sell(cargo, 30 + 25)`）：`Math.Min(40,55)` 截为 40%，精件收益实际只剩 +10%。
- **修复建议**：
  1. 将 Sorting 每级收益改为 **+5%**（3 级合计 +15%，符合 GDD 上限），或保留每级 +10% 但显式将分拣总加成 clamp 到 +15%；同步更新卡牌描述与 `Phase1SceneBuilder.Cards()` 文案。
  2. 在 `EconomyManager.Sell` 中拆分为明确的 `sortingPercent` 与 `premiumPercent` 参数（或传入已封顶的总加成），并写清 `totalAdd = Min(40, Max(0, sorting) + Max(0, premium))`；保持整批向下取整 `base + base*totalAdd/100`；`SaveDataSchema.Valid` 将 `bonus` 上界绑定到 `soldBase * Min(40, Rank(Sorting)*5或10)/100` 的合法累计上界（若中途升级 rank，用最终 rank 的百分比作为上界）。
  3. 回归：新增测试覆盖 Sorting rank0/1/2/3、15%+25%=40% 封顶、分批售卖 floor 不大于整批 floor、篡改 bonus 超上界被 `Valid` 拒绝。

---

## 4. P2（Suggestion）详细发现

### P2-01 `PartState.Paid` 在 `pieces < 3` 时会超发件数 / 返回负掉落

- **文件/行号**：`UnityProject\Assets\_Project\Scripts\Scrap\IDamageablePart.cs:24-37`
  - `:24-28` `Paid(int mask, int pieces)`：`mask == 15` 时返回 `pieces`，否则直接按 `mask` 的 3 个 bit 计数 `(mask&1)+((mask>>1)&1)+((mask>>2)&1)`，不使用 `pieces`。
  - `:30-37` `Hit`：`paidMask |= Mask(hp, maximum); return Paid(paidMask, pieces) - before;`
- **问题**：
  - 当 `pieces = 1` 时，从满血打到 50% HP：`Mask(3)`，`Paid(3,1) = 2`，`Hit` 返回 `2`（多于 1 件）；打到 25% 返回 `3`。死亡时 `Paid(15,1)=1 - before 2` 返回 `-1`。
  - 当 `pieces = 2` 时，打到 25% 返回 `3`（多 1 件），死亡时 `Paid(15,2)=2 - before 3 = -1`；`SaveDataSchema.Valid` 用同一 `Paid` 也会得到超发数量，加上实际 `Drop` 的 `count` 与 `paid*price` 不一致时报错或产生多件。
  - Phase 1 场景所有部件 `pieces` 为 6/5/15（`Phase1SceneBuilder.cs:385-395`），GDD 数据表最低 T1 也是 4 件，因此**当前 Phase 1 内容不会触发**；但这是 `PartState` 公共静态 API 的边界漏洞，任何新数据（例如 1～2 件的装饰件/道具）会直接造成掉落和存档损坏。
- **复现步骤（纯逻辑，可加入 `Phase1Rules`）**：
  1. `var p = new PartState { hp = 100 };`
  2. `p.Hit(1, 1, 50, 100, 1)` → 返回 `2`（期望最多 1）；`p.Hit(1, 1, 100, 100, 1)` → 返回 `-1`（期望 0）。
  3. 同样用 `pieces=2` 在 25% 阈值触发返回 3。
- **修复建议**：
  - `Paid` 对非死亡 mask 使用 `Math.Min(pieces, bitCount)`；死亡 `mask == 15` 返回 `Math.Max(0, pieces)`；并确保 `Hit` 的返回值 `Math.Max(0, Paid - before)`（或提前保证 `paidMask` 的 bit 不超过 `pieces`）。
  - 新增单测覆盖 pieces=1/2/3/4 的各阈值与死亡组合；`SaveDataSchema.Valid` 保持复用 `Paid` 并增加 `paid <= pieces` 断言。

### P2-02 存档校验未绑定 `bonus` 与 `Sorting` 等级，且 `ranks` 仅校验总和

- **文件/行号**：`Save\SaveDataSchema.cs:42-52`
  - `:42` `e.bonus < 0 || e.bonus > e.soldBase * .4`（只限制 40% 上限，不验证与 `Perks.Rank(Perk.Sorting)` 对应）
  - `:44-49` 遍历 `perks.ranks` 校验 0..3 与总和 == `chosen`
  - `:74-79` 只重算 `triggered/pending`，不重算每个已选 perk 的合法性与顺序
- **问题与复现**：
  - 单机玩家或损坏文件可把 `bonus` 改为 `soldBase * 0.4`、同时把 `wallet` 增加对应差额（保持 `wallet + spent == soldBase + bonus`），`Valid` 会接受；即使 `Sorting` rank 为 0 也能白得最高 40% 加成。
  - 可把「力量」的 rank 改写为「移速」而保持总和不变，`Valid` 同样接受；不影响待选牌校验（`pending` 由 seed/chosen/economy 推导），但允许偏好篡改。
  - Phase 1 单机环境下属于存档完整性盲区，非安全问题；若后续引入云存档/排行榜会成为作弊面。
- **修复建议**：
  - `SaveDataSchema.Valid` 将 `bonus` 上界收紧为 `soldBase * Min(40, Rank(Sorting) * perRankPercent) / 100` 的累计上界（考虑中途升级 rank，最终 rank 上界有效且保守）；`bonus` 必须为非负且每笔售卖有记录时可进一步逐批校验。
  - `ranks` 可结合 `seed + chosen` 与历史装备状态重放（若保存每档时的 `upgrades` 历史，或保存选择序列 `int[] picks` 后重放）；至少保存/校验 `picks` 数组可完全关闭偏好篡改面。
  - 新增测试：篡改 `bonus` 超过 rank 上界、篡改 rank 分布、篡改 `picks` 均被拒绝且原文件保留。

### P2-03 存档浮点阈值精确比较可能在 JsonUtility 回读后误拒合法存档

- **文件/行号**：
  - `Scrap\IDamageablePart.cs:16-22`（`Mask` 用 `<= maximum * .25f/.5f/.75f` 精确浮点比较）
  - `Save\SaveDataSchema.cs:32`（`(overheated && heat <= .15f) || (!overheated && heat >= 1)`）
  - `Save\SaveDataSchema.cs:67-68`（`PartState.Mask(part.hp, data.hp) != part.paidMask` 直接拒绝）
  - `Scrap\IDamageablePart.cs:30-37`（`hp = Math.Max(0, hp - damage)` 用 float 累减）
- **问题与复现**：
  - 圆锯连续伤害为 `110 * Time.deltaTime` 的浮点累减，`hp` 可能停在距 25/50/75% 阈值极近的位置；`JsonUtility` 对 float 的回写/回读若发生末位舍入（`Phase1Validation.cs:56` 本身就用 `Mathf.Approximately(load.parts[20].hp, states[20].hp)` 而不是 `==`，说明作者也预见到精度不精确），可能使回读后的 `Mask(hp)` 与原 `paidMask` 不一致，`Load` 将丢弃合法主存档并回退 `.bak`（回退又会回滚一次进度）。
  - 同理 `heat` 在过热锁定冷却到 `0.15f` 上方的瞬间若被取整为恰好 `0.15f`，`overheated=true` 的合法存档会被 `Valid` 拒绝。
  - 触发概率低，但属于可确定构造的边界：可手工构造 `hp = 495.00001f`（T2 660 的 75% 阈值）、`paidMask=0` 的存档；若序列化回读为 `495.0f` 则 `Mask=1 != 0`，加载失败。
- **修复建议**：
  - 存档前对 `hp` 量化（例如 `Mathf.Round(hp*1000)/1000`）或在 `Valid` 中做容差比较：当 `|hp - threshold| <= 1e-4 * maxHp` 时，允许 `paidMask` 等于相邻两个 canonical mask 之一，再在 `Restore` 时按 `paidMask` 夹紧 hp 到对应区间（并保留精确值）。
  - `heat`/`overheated` 校验同样加 epsilon（如 `heat > .15f + 1e-4f`），或保存时一并保存 `locked` 并量化 `heat`。
  - 新增测试：构造阈值精确边界、上下 `1e-5` 的 hp/heat 存档，验证可加载且 `paidMask`/hp 不重复兑现。

### P2-04 Windows 原子替换健壮性：目录创建、刷盘、失败回退与临时文件清理

- **文件/行号**：`Save\SaveManager.cs:12-15,17-36,38-46`
  - `:14` `path = Path.Combine(directory ?? Application.persistentDataPath, "phase1.json");` 未 `Directory.CreateDirectory`
  - `:42` `File.WriteAllText(temp, JsonUtility.ToJson(data));` 未 `FileOptions.WriteThrough`/`Flush(true)`
  - `:43` `File.Replace(temp, path, recovering ? null : path + ".bak");` 未捕获平台/文件系统不支持（FAT32/网络盘/被占用等）并回退
  - `:44` 首次保存 `File.Move`；失败后 `.tmp` 残留未清理（下次会覆盖，但占用/残留需清理）
  - `:27` 加载 `.bak` 时 `recovering=true`，`:43` 用 `null` 备份名：逻辑上可接受（旧主档已损坏，`.bak` 保留），但若调用方自定义目录不存在会直接抛 `DirectoryNotFoundException`，`GameBootstrap.Save` 只能提示失败。
- **问题与复现**：
  - 自定义/首次运行时若 `persistentDataPath` 目录尚未创建（或测试传入新目录），`Commit` 抛 `DirectoryNotFoundException`，`OnApplicationQuit` 无法保存。
  - 在 FAT32/网络盘或杀毒软件锁定目标文件时，`File.Replace` 抛 `IOException`；当前无回退策略，用户无法保存。
  - 断电/强制关机时，`WriteAllText` 关闭文件但未刷盘，可能替换后新档内容未持久化；虽仍可从 `.bak` 回退，但建议显式 `Flush(true)`。
  - 复现：删掉 `Application.persistentDataPath` 目录后启动，触发首次保存 → 失败；或把 `phase1.json` 设为只读后保存 → `UnauthorizedAccessException`，`.tmp` 残留。
- **修复建议**：
  - 构造函数或 `Commit` 开头 `Directory.CreateDirectory(Path.GetDirectoryName(path))`（判空）。
  - 用 `FileStream` + `FileOptions.WriteThrough` 写入并 `Flush(true)`；替换成功后删除残留 `.tmp`；失败分支保留主档并恢复 `dirty`（见 P2-06）。
  - 捕获 `IOException`/`PlatformNotSupportedException`/`UnauthorizedAccessException`，先尝试 `File.Replace`，不可用时回退为「备份主档为 `.bak.tmp` → 删除/覆盖主档 → 移动临时档 → 重命名备份」的两阶段策略，并在失败时给出明确错误原因。
  - 回归：新增测试覆盖目录不存在、主档只读、`.bak` 存在、`.tmp` 残留、模拟 `File.Replace` 异常回退。

### P2-05 Phase 1 常量硬编码会阻断 T3+ 数据与后续阶段

- **文件/行号**：
  - `Economy\InventorySystem.cs:13-14`：`baseValue <= count * 45`
  - `Save\SaveDataSchema.cs:19-20`：`OnMap` 固定 `|x|<=40, z∈[-15,75], y∈[-1,10)`
  - `Save\SaveDataSchema.cs:28`：`tool < 0 || tool > 1`
  - `Save\SaveDataSchema.cs:50-52`：`triggered > 3`、`pending.Length` 固定 3
  - `Save\SaveDataSchema.cs:58`：`pile.stock.capacity > 18` 拒绝
  - `Save\SaveDataSchema.cs:36`：`e.upgrades < 0 || e.upgrades > 31`（仅 5 个升级）
  - `Perks\PerkDraftSystem.cs:32-39`：`ranks[pending[index]]++` 无单 perk rank 上限（而 `Valid` 限 0..3）
- **问题**：
  - GDD 表中 T3 单件基础价 $75～160、T4 $220～480、T5 $650～1400、T6 $1800～4000，T3+ 单件价全部超过 45：`InventorySystem.Valid` 会把任何含 T3+ 零件的背包/车斗/堆判为非法；`TryTransferScrap` 因 `!source.Valid` 直接返回 0，**未来 T3+ 零件将完全无法拾取/装车**，`SaveDataSchema` 也会拒绝保存。
  - T3 件数 18～32、T4 30～55、T5 50～90、T6 300～400：单次阈值/终结掉落堆若 `capacity > 18`，存档直接被拒。
  - OnMap 80×90、tool 0..1、rank≤3、triggered≤3 都是 Phase 1 切片常量；GDD 终局为 260m×260m、8 工具、15 次发牌。
  - `PerkDraftSystem.Choose` 不限制单 perk rank；Phase 1 因 `triggered<=3` 不会越界，一旦开放 15 次发牌，同一 perk 选 4 次后 `SaveDataSchema.Valid` 会拒绝 `rank > 3`，导致自动保存全部失败（比普通功能 bug 更严重）。
- **复现（纯逻辑/后续内容）**：
  1. `new InventorySystem(80){count=1, baseValue=75}.Valid` 返回 false；`TryTransferScrap(pileStockPrice75, bag)` 返回 0。
  2. 构造 `pile.stock.capacity=20` 的合法堆：`SaveManager.Commit` 抛「存档校验失败」。
  3. 连续调用 `PerkDraftSystem.Choose` 使同一 perk 达到 rank 4（模拟 >3 次发牌）：`SaveDataSchema.Valid` 返回 false。
- **修复建议**：
  - 用数据驱动常量为替换硬编码：库存上限由 `ScrapObjectData`/配置的最大单价推导（或改为只校验 `count>=0, baseValue>=count` 与逐件来源校验，而非固定 45）；`PileState` 容量上限由部件最大件数/配置推导；`OnMap` 改为场景/区块可配置边界或移除（由实际碰撞/安全点校验）。
  - `SaveDataSchema` 对工具/升级/发牌次数的检查改为读取 `ToolData[]`/配置长度，而非 1/31/3。
  - `PerkDraftSystem.Choose` 对单 perk rank 做最大值 clamp（或允许更多等级并同步更新存档校验）；并在 `Refresh` 中按 GDD 的权重体系扩展 `triggered`。
  - 建议在 Phase 2 开始前把 `InventorySystem.Valid`/`SaveDataSchema` 泛化作为首要前置任务；否则新增第一件 T3 资产时就会复现无法拾取+无法存档。

### P2-06 自动保存消息覆盖、HUD 提示长期被「已保存」压住、保存失败不重试

- **文件/行号**：
  - `Core\GameBootstrap.cs:110-114`（`Notice` 直接覆盖 `Message`）
  - `Core\GameBootstrap.cs:170`（`if (Time.time > messageUntil) Message = null;`）
  - `Core\GameBootstrap.cs:291-306`（`Save()`：`:292` `dirty = false;`，`:304` `Notice("已保存")`，`:306` `catch` 仅 Notice 失败）
  - 触发覆盖的提示：`:226` `Notice("回站后按 R 召回三轮车")`、`:228` `Notice("车位被占用")`、`:269` `Notice("车位被占用")`、`:277` `Notice("出口被挡，按 R 脱困")`
- **问题与复现**：
  - 因为 P1-02 的每次 Break/装卸/售卖都触发 `Save()`，`LateUpdate` 的 `Notice("已保存")` 会立刻覆盖同帧/前 2 秒内的业务提示。典型复现：驾驶进入卸货区售卖（`dirty=true`）后按 E 出口被挡 → `Drive()` 设置 `Notice("出口被挡，按 R 脱困")` → 同帧 `LateUpdate` `Save()` 成功 → `Notice("已保存")` 覆盖，玩家永远看不到脱困提示。
  - 即使无错误提示，`HUDController.cs:134` 的 `game.Message ?? hint` 使底部操作提示在每次拆解/装卸后的 2 秒内都被「已保存」占据，操作引导可读性下降。
  - `Save()` 失败时 `dirty` 已在 try 之前清零，且无重试机制（`lateUpdate` 下一帧看到 `dirty=false` 不再保存），只依赖下一次事件或退出。
- **修复建议**：
  - 自动保存不调用 `Notice("已保存")`（或仅在手动 F5/暂停按钮保存时提示）；`Notice` 内部若已有未过期且优先级更高的消息则排队或延长而非覆盖。
  - `Save()` 成功后才清 `dirty`；`catch` 中保留/恢复 `dirty=true` 并节流重试（例如指数退避/每 2 秒一次），同时显示一次「保存失败」而非刷屏。
  - 回归：驱动进卸货区后立刻按 E（出口被挡）确认提示不被覆盖；锁定存档文件时确认失败后下一帧仍尝试并最终在解除锁定后保存成功。

### P2-07 持久化脏标记覆盖不全；读档首帧被动拾取与坠图重生自动售卖边界

- **文件/行号**：
  - `Core\GameBootstrap.cs:218-223`（`grid.Collect` 成功拾取未置 `dirty`）
  - `Core\GameBootstrap.cs:231-243`（车斗 E 装卸置 dirty，但工具切换未置 dirty）
  - `Tools\ToolController.cs:51-60`（切换工具不通知 `GameBootstrap`）
  - `Core\GameBootstrap.cs:244-250,275-282`（上下车改变 `Driving`/位置但未置 `dirty`）
  - `Core\GameBootstrap.cs:215`（`player.Position.y < -3` 重生到 `spawn`，`spawn=(0,.04,2)` 位于交付区）
  - `Core\GameBootstrap.cs:66,222-223`（`wasAtHub = InDelivery` 防首帧自动卖包；但 `grid.Collect` 不抑制）
- **问题与复现**：
  - 玩家在非回收站拾取地面堆、切换工具、上下车后若进程被强杀/崩溃（非正常退出），存档停留在上次 `dirty` 事件；读档后地面堆仍在原地、背包回退（不会复制，但进度回滚）。正常窗口退出 `OnApplicationQuit` 会保存，因此仅影响异常退出。
  - 严格按 GDD §8「加载不得激活倾倒或拾取」：`Restore` 本身不拾取，但读档后第一帧 `Update→Walk()` 会立即执行 `grid.Collect(player.Position, reach, bag)`，若存档时玩家身边正有掉落堆，会被**读档首帧自动拾取**；若此时玩家又在交付区，`units>0` 会触发 `Sell(bag)`（与 `wasAtHub` 无关）。虽然没有复制漏洞，但状态在玩家未操作时发生变化。
  - 玩家（在极端掉出地图 y<-3 时）被 `Place(spawn,0)` 送到交付区的 `spawn` 点；若 `wasAtHub` 为 false（此前在区外）且背包有货，下一帧进入 `InDelivery && !wasAtHub` 分支会自动卖掉整包；GDD 只说「回安全站点保留货斗」，未明确是否自动交付背包。
- **修复建议**：
  - 明确存档触发策略：将拾取、切换工具、上下车纳入 `dirty`（若担心保存频率，可统一由 P1-02 的节流机制合并），或在这些操作后设置 `dirty` 让退出/暂停/定时保存兜底。
  - 读档后增加一帧输入抑制/恢复标记（如 `suppressAutoCollectOnce` 或要求玩家移动/输入后才恢复被动拾取），并在 `Restore` 中记录 `restoredInDelivery` 用于抑制首帧自动售卖；确保「加载不得激活倾倒或拾取」可被测试验证。
  - 坠图重生点应使用回收站内的安全点，并明确是否触发背包交付；如果不应自动交付，重生后设置 `wasAtHub = InDelivery`（或在 `Place(spawn)` 后同步标志）。
  - 新增读档回归：存档时玩家身边有堆/在交付区，读档首帧背包、地面堆、现金均不变化。

### P2-08 `AtHub`（5m）与 `InDelivery`（3m）范围不一致

- **文件/行号**：
  - `Core\GameBootstrap.cs:23`（`AtHub => terminal.Nearby(player.Position)`）
  - `Economy\ShopTerminal.cs:7`（`Nearby`: `sqrMagnitude < 25`，半径 5m）
  - `Core\GameBootstrap.cs:35`（`InDelivery`: `sqrMagnitude <= 9`，半径 3m）
  - `Core\GameBootstrap.cs:221-243`（`:221` `home = AtHub`；`:222` 普通自动交付用 `InDelivery`；`:240` `if (home && take) Sell(bag)` 用 `AtHub`；`:251` F 用 `home`）
- **问题与复现**：
  - 站在距终端 4m 处（`AtHub=true`, `InDelivery=false`）：普通碰取/走近不会自动卖包；但按 Shift+E 从车斗提货后 `if (home && take) Sell(bag)` 会立刻卖出（甚至卖到刚提出的货），结算范围随操作按键不一致。
  - 同样在 4m 处按 F 会先 `Sell(bag)` 再开商店，但背包不会因走近而自动交付；HUD 提示在 3～5m 处已显示「F 交付与商店」。
  - 若未来把 `AtHub` 用于更多自动结算（信标/无人机），这种双半径会造成隐藏的边界差异。
- **修复建议**：
  - 统一交付判定：拆分 `deliveryRadius = InDelivery` 与 `shopRadius = AtHub`，只有 F 打开商店使用 5m；自动售卖与 `home && take` 的提货后立即售卖使用 `InDelivery`，或直接去掉 `Sell(bag)` 依赖 `AtHub` 的分支（提货后让下一帧 `InDelivery` 自动售卖即可）。
  - HUD 提示根据「在交付区/在商店范围」显示不同文案，避免误导。
  - 回归：在 2.9m/3.1m/4.9m/5.1m 四个点分别验证走入、Shift+E 提货后、背包自动售卖与 F 行为。

### P2-09 `Purchase(Trike)` 的 Recall 副作用与车库/AtHub 重叠误提示

- **文件/行号**：
  - `Core\GameBootstrap.cs:116-127`
    - `:119` `if (upgrade == Upgrade.Trike && !trike.Recall()) { Notice("请先离开三轮车位"); return; }`
    - `:124` `if (!Economy.Buy(upgrade)) return;`
  - `Vehicles\DumpTrikeController.cs:26-31,61-66`（`Free(garage, identity)` 对 layer 0 与 layer 10 做盒检测；`Recall` 直接 Park 到 garage）
  - `Editor\Phase1SceneBuilder.cs:353-359`（车库位置 `(-6,0,2)`；三轮碰撞盒 1.65×1.4×2.78）
  - `Core\GameBootstrap.cs:23` / `Economy\ShopTerminal.cs:7`（AtHub 半径 5）
- **问题与复现**：
  - `Purchase(Trike)` 在 `Economy.Buy` 之前就调用 `trike.Recall()`：若 `Buy` 因钱包不足/预约失败而返回 false，三轮车已被移动/重置朝向到车库（购买未成也有副作用）。当前 UI 对按钮做了 `Available && wallet >= price` 禁用，所以正常点击不会走失败分支，但任何脚本/测试/输入重放调用 `Purchase(Trike)` 都可能触发；且若未来开放「已购车辆召回」按钮，当前 `Available` 返回 false 但 `Recall` 仍先执行，等于免费车库召回。
  - 车库盒在玩家胶囊半径 0.31 下与 AtHub(<5m) 在原点附近存在一个很小的重叠带（几何最近点约 5.19m，减去胶囊半径 0.31 后约 4.88m）：玩家站在约 `(-4.9, 2)` 附近可以打开商店却会因 `Free` 检测到自身 CharacterController 而提示「请先离开三轮车位」，购买被拒。不是死锁（移动即可），但会困惑玩家。
  - 复现：在商店内把玩家/测试桩放在 `(-4.9,0,2)` 点击三轮车 → `Recall` 返回 false → Notice，车未购买；直接调用 `Purchase(Trike)` 但钱包不足 → Recall 仍执行（车位置被改）。
- **修复建议**：
  - 先执行 `Economy.Buy(upgrade)` 校验并扣款，成功后再做车辆激活/召回；召回失败时回滚购买（或先做无副作用的 `CanRecall` 检查，再扣款/召回/激活，任一步失败原子回滚）。
  - `Recall()` 的 `Free` 检查在购买时忽略 `AtHub` 内的玩家（或使用更大的车库空位/把车库移出 5m 商店圈），或提示明确「请后退一步离开三轮车位」。
  - 给 `Purchase` 增加 `if (upgrade == Upgrade.Trike && Economy.Owns(upgrade)) return;` 顶层守卫，避免 API 误调用导致免费召回。
  - 回归：钱包不足时购买失败且车辆位置/朝向不变；站在 AtHub 内各位置均可成功购买；已拥有时调用 `Purchase(Trike)` 无任何副作用。

### P2-10 掉落/池化路径的堆分配、无预热与掉落点嵌入部件碰撞体

- **文件/行号**：
  - `Core\GameBootstrap.cs:147-156`（`:153` `new PileState` + `:154` `new InventorySystem(count)` 每次掉落）
  - `Core\ObjectPool.cs:18-27`（`:21-22` 池空时 `Object.Instantiate(...)` + `AddComponent`，无预热）
  - `Scrap\SpatialGrid.cs:14-20`（`:18` 新格 `new List<ScrapPickupPile>()`；`:19` `pool.Rent`）
  - `Core\GameBootstrap.cs:149-152`（`p = hit + away.normalized * .42f; p.y=.12f;`）
- **问题**：
  - 每次跨越 75/50/25% 阈值或终结掉落都会分配 `PileState`（含 `InventorySystem`）并可能触发 `Object.Instantiate`/`AddComponent` 与 `new List`；虽然一局最多约 100 次，不属于每帧常态，但会命中「常态拆解」中的阈值帧，造成小 GC 尖峰；首次掉落每类拾取物还可能触发 Instantiate 卡顿（3 类 prefab 共 31 个堆，池会增长到最大并发堆数）。
  - 非致命阈值掉落时原部件仍处于激活态并带 BoxCollider，掉落点 `hit + 0.42m` 朝玩家方向，可能落在部件碰撞体内部（视觉上被模型遮挡/玩家胶囊无法贴近），虽然 `SpatialGrid.Collect` 只按距离判定仍可拾取，但体验与可达性边界差。
  - `SpatialGrid` 单元格字典只增不减，空桶不清理；`Snapshot` 在每次保存时分配 `List+ToArray`（并入 P1-02）。
- **修复建议**：
  - 启动时按场景最大掉落数预热 `ObjectPool`（例如 MetalChunk 17、CircuitCore 7、RareGold 7），或改造为结构体池/数组存储 + 渲染用池化对象，消除掉落路径 managed 分配；`PileState` 可在 `ScrapPickupPile` 池对象内复用，避免每掉落 new。
  - 掉落点做简单安全采样：若目标点在任一活跃 BoxCollider 内部或不足 `radius`，沿 away 方向再外推或使用 `Physics.ComputePenetration`/最近点修正；至少保证不在原部件 AABB 内且 y 高度匹配地面。
  - 回收空 cell 列表（Collect 时若 `items.Count==0` 可 `cells.Remove(key)`），或使用去中心化的小区列表；`Snapshot` 复用预分配列表/数组。
  - 回归：拆解时 Profiler 观察掉落帧 GC 为 0；检查阈值掉落堆位置可见且玩家可走到拾取范围内。

### P2-11 发牌/校验/清场后的次要分配与每帧遍历

- **文件/行号**：
  - `Perks\PerkDraftSystem.cs:15-30`（`:20` `new List<int>{0,1,2,4}`，`:23` `new int[3]`，仅在真正生成 pending 时发生，非每帧）
  - `Save\SaveDataSchema.cs:74-79`（每次 `Valid` 都 `new PerkDraftSystem`；若存在待选牌，`:75` `expected.Refresh` 会再次分配 `List<int>`/`int[3]`）
  - `Core\GameBootstrap.cs:197-210`（清场后每帧 `Resolve` 调用 `Economy.sold == TotalPieces()`，`TotalPieces()` 每次遍历 31 个部件）
  - `Core\GameBootstrap.cs:189-203`（`Resolve` 每帧调用 `Perks.Refresh`；稳态提前 return，无分配）
- **问题**：非常态路径分配较小；`TotalPieces()` 在 `Cleared == parts.Length` 后到通关销售完成前每帧遍历，属于轻微 CPU；`SaveDataSchema.Valid` 在每次自动保存（P1-02 场景更频繁）都会重复分配 `PerkDraftSystem` 及待选牌列表。
- **修复建议**：
  - `PerkDraftSystem.Refresh` 使用预分配 `options[6]`/`pendingBuffer[3]` 或静态只读数组复用（注意 SaveSchema 的独立 expected 实例不要污染游戏实例）；只在必要时创建 `pending`。
  - `GameBootstrap` 缓存 `TotalPieces`（`parts` 布局不变，可在 Awake/Start 计算一次），或仅当 `Cleared` 或 `sold` 变化时检查通关。
  - `SaveDataSchema.Valid` 与运行时 `Refresh` 共享一个静态无分配校验函数（复用局部数组/栈缓冲），避免保存时重复生成新对象。
  - 回归：Profiler 中发牌/清场阶段不产生额外 GC；`Resolve` 稳态调用 0 分配。

### P2-12 音频热路径、启动分配、暂停与滑条持久化

- **文件/行号**：
  - `Audio\AudioManager.cs:67-85`（`:75` 每帧 `mixer.SetFloat("MusicDuckVolume", duck)`）
  - `Audio\AudioManager.cs:28-53`（`:42-51` `Awake` 在主线程序列生成 96,000 采样风声并 `AudioClip.Create`/`SetData`；`:30-36` 创建 22 个 AudioSource + 多路 BGM 调度）
  - `Audio\AudioManager.cs:55-58,60-65`（音量公式符合规格；滑条值仅存内存 `sliders`，不保存/不持久化）
  - `UI\HUDController.cs:151-159`（暂停页标题/按钮文案「保存进度 F5」；`:158` 按钮可保存）
  - `Core\GameBootstrap.cs:176-182`（`F5` 仅在 `state.Interactive` 生效；Pause/Shop/Draft/Victory 中按 F5 无反应）
  - `Audio\AudioManager.cs:30-36` + `Phase1Validation`（未校验 `music/wood/metal/blocked` 数组元素非空；`Variant` 在空数组时会 `% 0`）
- **问题**：
  - `Mix` 每帧调用 `AudioMixer.SetFloat`（字符串参数跨 native 调用），即使 duck 未变化；可轻易降到仅在值变化 >0.01 时设置，降低 CPU/串口开销。
  - `Awake` 中 96,000 次循环+浮点数组（约 384 KB）在启动帧执行，可能延迟首帧；建议缩减采样数/预生成资产或异步生成。
  - Pause 只停止逻辑更新，未设置 `AudioListener.pause`/`timeScale`；`ui.ignoreListenerPause=true` 实际未发挥作用（因为从不 pause listener）；F5 按钮标注 F5 但暂停页按键不响应；音量滑条不持久化（重启恢复默认），且规格只要求 UI 总线不受暂停影响，若实现暂停应仅 pause 非 UI 总线。
  - 防御性：`AudioManager.Source` 用 `FindMatchingGroups(...)[0]`，若场景配置错误数组为空会初始化异常；`Variant` 空数组除零。当前 Builder 会校验 group 且注入 clips，但运行时无空值 fallback。
- **修复建议**：
  - `Mix` 缓存 `lastDuck`，差值超过阈值再 `SetFloat`；`cutting.isPlaying` 用状态标志避免每帧重复查询（可选）。
  - 风声改为较小采样（如 24k 采样/2～4 秒）或在 `Start` 协程分帧生成/编辑器烘焙为 `.ogg` 资产；`AudioManager.Awake` 预热无需动态生成。
  - Pause 若需暂停非 UI 总线，使用 `AudioListener.pause=true`（`ui.ignoreListenerPause=true` 已配置）或 mixer snapshot；F5 提到 `Update` 顶层对所有非 Draft 模式响应；滑条值写入 PlayerPrefs 或并入 SaveDataSchema（或明确规格不要求持久化）。
  - `Source` 增加 `FindMatchingGroups` 空数组检查并 `Debug.LogError` 降级；`Variant` 处理 `clips.Length==0`（返回 null 并 `Play` 判空）；`Phase1Validation` 校验音频数组非空。
  - 回归：音频回调无 managed 分配；启动帧耗时记录；Pause 后 UI 音仍可播、其他总线按设计暂停/恢复；重启后滑条值保持（若实现持久化）。

### P2-13 每帧 CPU 热点：`Physics.SyncTransforms`、射线 `GetComponentInParent`、HUD 分段绘制

- **文件/行号**：
  - `Core\GameBootstrap.cs:273`（`Drive()` 每帧 `Physics.SyncTransforms()`）
  - `Player\InteractionRaycaster.cs:19`（每次 `Scan` 对命中 collider `GetComponentInParent<ScrapPart>()`）
  - `UI\HUDController.cs:75-79,113-114`（每事件 36 段弧形 + 最多 48 段背包条 `GUI.DrawTexture`）
- **问题**：
  - `Physics.SyncTransforms()` 会强制把所有已修改 Transform 同步进 PhysX，场景静态碰撞体多（31 个部件 BoxCollider + 围栏/地面/站点/三轮）时每次调用成本不低；当前为了 `DumpTrikeController.Free` 的 `Physics.CheckBox` 能看见上一帧移动后的三轮/部件状态而放在 `trike.Drive()` 之后。驾驶是持续状态，每帧宽相/变换同步会吃掉帧预算。更优方案是给三轮使用 kinematic Rigidbody + `MovePosition`/`MoveRotation`（或只对三轮刚体做查询，静态场景不变时无需全局同步），并仅在瞬移（Recall/Recover/Restore）后显式 `SyncTransforms`。
  - `InteractionRaycaster.Scan` 每帧对命中体做 `GetComponentInParent<ScrapPart>()`（层级遍历）；可在 `ScrapPart` 或 collider 缓存组件/使用 `Collider.TryGetComponent<ScrapPart>(out _)` 或为可拆碰撞体挂 `ScrapPart` 引用，降低每帧 CPU。
  - HUD 分段绘制见 P1-01；合起来与 GDD §8 P95 ≤16.7 ms 相关，建议纳入 Profiler 60 秒压测验收项。
- **修复建议**：
  - 将三轮驾驶改为 kinematic Rigidbody 或仅在瞬移/场景变化后 `Physics.SyncTransforms()`，在 60 秒驾驶压测中对比 CPU Physics 峰值；`Free` 查询前确保物理状态最新（Rigidbody 同步或显式一次）。
  - `Scan` 缓存目标 `ScrapPart`（`hit.collider.TryGetComponent` 或 `GetComponentInParent` 结果按 collider instanceID 字典缓存），减少每帧组件查找。
  - HUD 条/弧合并绘制（见 P1-01）。
  - 回归：GTX 1650/Ryzen 5 3600 1080p 中档，满载快艇跨格/多无人机/满场景拆解 P95≤16.7ms、P99≤25ms；三轮驾驶 Profile 中 Physics.SyncTransforms 不再占据显著主线程时间。

### P2-14 物理/状态边界加固：出口查询、Restore 安全点与驾驶期玩家根节点陈旧

- **文件/行号**：
  - `Vehicles\DumpTrikeController.cs:68-82`（`TryExit`）
    - `:74` 地面 Raycast 仅 layer 9；`:75` 法线阈值 .85；`:77-78` `Physics.CheckCapsule(... .34f, (1<<0)|(1<<8))` **未传 `QueryTriggerInteraction.Ignore`**（与 `Restore` `:95-96` 的 Ignore 不一致）
    - 仅遍历 4 个固定偏移（`Exits` 定义 `:10-11`），未显式检查候选点是否在地图/可行走区域内（Phase 1 因三轮 `Free` 约束在 `:28` 的 `|x|<36, z∈(-10,69)` 内，加上偏移 1.5/2.2 后仍在围栏内，但未来地图/狭道会暴露问题）
  - `Core\GameBootstrap.cs:93-98`（`Restore` 中 `TryExit` 失败回退 `(0,.04,4)`，胶囊检测失败回退 `(-6,.04,-12.2)`——均为 Phase 1 场景硬编码安全点；`:94` 仅驾驶存档使用 TryExit）
  - `Player\FirstPersonController.cs:26-32`（`Board` 只禁用 motor、把 `view` 挂到载具，**不移动玩家根节点**）与 `Core\GameBootstrap.cs:299-301`（保存 `playerPosition = player.Position`、`heading` 为根节点旧值）；`SaveDataSchema.cs:26` 校验旧位置 OnMap，`Restore:94` 驾驶存档改用 TryExit 位置）
  - `Save\SaveDataSchema.cs:19-20,26`（OnMap 粗范围 `|x|≤40, z∈[-15,75]`，未排除围栏外侧条带/与部件重叠；依靠 `Restore` 胶囊检测兜底）
- **问题**：
  - 出口胶囊查询默认包含触发器；若未来在场景加入 Trigger（例如区域触发器、滑索落点、噪音区），下车会被误判阻拦；与 Restore 的 `Ignore` 不一致。
  - 驾驶时玩家根节点留在上车位置（可能远离车辆），虽当前读档走 TryExit/fallback 不直接使用，但保存的 `playerPosition`/`heading` 与真实驾驶状态不一致；若未来驾驶存档逻辑改为先放置玩家再退出车辆，可能出现错误位置/朝向；也增加理解成本。
  - 固定安全点 `(-6,-12.2)` 与 `TryExit` 的 4 偏移在未来布局改动时可能落入障碍；`TryExit` 只校验落点而非完整路径/边界显式条件。
  - 这些在 Phase 1 现有场景下均不会阻断（已核验几何：车库/围栏/站点/部件坐标与图层），属于加固建议。
- **修复建议**：
  - `TryExit` 的 `Physics.CheckCapsule` 加 `QueryTriggerInteraction.Ignore`（与 Restore 一致）；增加候选点边界/安全区域校验（使用场景标记点/`NavMesh`/可站立层或 `OnMap` 与 `Physics` 双层），并支持更多采样偏移/扫描。
  - 场景中放置几个 `SafePoint` 锚点替代硬编码 `(0,.04,4)`/`(-6,-12.2)`；`Restore` 优先 TryExit→最近安全点，最后才保底。
  - `FirstPersonController.Board` 将根节点移动到载具座位锚点（或保存独立的 `seats` 引用与 `playerPosition` 逻辑位置）；`SaveDataSchema` 保存驾驶时改用座位/车位置并同步 `heading`，或在 `Save()` 中明确写入 `state.Driving` 时使用 `trike.transform` 派生位置。
  - 回归：在出口偏置处放置 Trigger 验证不再阻挡下车；读档驾驶状态玩家出现在安全位置且不激活售卖/拾取；修改场景布局后硬编码安全点不再失效。

### P2-15 Art & Audio 规格一致性细节

- **文件/行号**：
  - `UI\HUDController.cs:12`：`Back = new Color(.043f,.071f,.125f,.88f)`，规格要求面板基底 `rgba(11, 18, 32, 0.78)`（RGB 一致，alpha 0.88 vs 0.78）
  - `UI\HUDController.cs:40-45,101`：`Plate` 为矩形细边+色条，规格要求 16:9 紧凑型 45° 斜切角细条/卡片；`HUDController.cs:63` 锁定原因硬编码 `"需要 LV.2 圆锯"`（未来 T3+ 工具等级会错误；Phase 1 T2 正确）
  - `UI\HUDController.cs:80`：目标标签为 `T2 · 450 HP`，规格要求 `材质/等级` 小标签（如 `T1 · LV.1`），缺少材质/所需等级展示
  - `Tools\ToolController.cs:85-96` + `Core\GameBootstrap.cs:158-165`：仅在 `Break` 时 `sparks.Emit(16)`，持续切割/锯切过程无「切口火花」反馈（规格 §1/§4 要求持续切割/射线有稳定音效与切口火花反馈）；`ToolController.cs:73-83` 手锤蓄力 1.8× 应用于所有目标，而 GDD §4 为「对箱体/盖板」破段伤害
  - `Audio\PeakLimiter.cs:9`：`Ceiling = .881f`（约 -1.1 dBTP），规格要求 Master Limiter -1.0 dBTP；`README.md` 注明故意留 0.1 dB 余量，实测需在独立 Player 验证峰值 ≤ -1.0 dBTP
  - `Core\GameBootstrap.cs:176-182` 与 `UI\HUDController.cs:158`：暂停页按钮「保存进度 F5」但 F5 按键仅在 `state.Interactive` 生效，暂停时无效
  - `Audio\AudioManager.cs:60-65` + HUD 滑条：音量设置不持久化；`Master` 组无显式 Limiter 效果而是脚本 `MasterCeiling` 挂在 AudioListener 相机（功能等价，需确认只有单个 AudioListener）
  - `Editor\Phase1SceneBuilder.cs:223-224`（滑条默认 Ambience 0.6 与规格无冲突，符合）
  - `Phase1SceneBuilder.cs:135-147`、`266-297`：调色板 sRGB/Filter/MetallicAlpha/自发光 2.2、光照方向/强度/阴影距离 65、雾、SSAO、Bloom、ACES、色彩调整均按规格落地（正向确认）
- **问题/复现**：
  - 视觉/音频规格偏差不会阻断玩法，但会影响 Antigravity 的体验验收；特别是 HUD 透明面板观感、持续切割缺少火花、锁定文案硬编码。
  - 复现：对照 `ART_AND_AUDIO_SPEC.md` §4 逐项检查 HUD 截图；播放圆锯持续切割观察只有音效无切口火花；Pause 界面按 F5 无保存响应；独立 Player 用音频分析工具测 Master 峰值确认是否满足 -1.0 dBTP。
- **修复建议**：
  - 将 `Back` alpha 调为 0.78；为 `Plate` 增加 45° 斜切角（或至少顶部条斜切纹理）；`Reticle` 锁定文案按 `target.data.tier` 与当前工具动态生成（`需要 LV.{tier} {toolName}`），并显示 `T{tier} · LV.{tool.level}` 标签；持续切割时按当前命中点小频率触发粒子（池化少量粒子/每 0.1s 一次，不逐 tick 抖屏）。
  - 手锤 1.8× 限制到 GDD 定义的木箱/盖板类（可通过 `ScrapObjectData` 增加 `cover`/`crate` 标记或按 `wood`/模型类别）；如设计允许全目标则更新 GDD。
  - Master Limiter 目标按规格调整为 `.891f`（-1.0 dBTP）或经独立 Player 实测决定并同步文档；F5 处理移到 `Update` 顶层（Draft 除外）或在 Pause 文案改为「保存进度（点击）」；滑条值按需要持久化。
  - 回归：Art & Audio 验收清单逐条打勾，截图与音频峰值记录归档。

### P2-16 Editor 场景构建脚本风险

- **文件/行号**：
  - `Editor\Phase1SceneBuilder.cs:91-121`（`ConfigurePipeline`：`Data<UniversalRendererData>` + `ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>()` 用反射字段 `m_Settings`/`Intensity`/`Radius`/`DirectLightingStrength` 赋值；`renderer.rendererFeatures.Count == 0` 时才添加 SSAO）
  - `Editor\Phase1SceneBuilder.cs:108-114`（`UniversalRenderPipelineAsset.Create(renderer)` 程序化创建；未显式 `ResourceReloader` 初始化 renderer 的 `postProcessData`/`shaders` 等默认资源）
  - `Editor\Phase1SceneBuilder.cs:149-161`（`ImportModel` 假设 `LoadAssetAtPath<GameObject>` 返回单 MeshFilter 根；依赖 glTFast 导入形态）
  - `Editor\Phase1SceneBuilder.cs:163-168,170-179,197-219`（`Place`/`Tool`/`ConfigureAudio` 依赖 `models` 字典与路径；`ConfigureAudio` 用 `FindMatchingGroups("Master/"+group)` 的路径约定）
  - `Editor\Phase1SceneBuilder.cs:335-336`（`Block("Paving",...); GameObject.Find("Paving").layer = 9;` 用名字查找而非返回引用，场景中若已有同名或 Find 失效会 NRE/错设图层）
  - `Editor\Phase1SceneBuilder.cs:366-384`（`Spawn` 用 `Data<ScrapObjectData>(model + "_Intro")` 共享资产并按模型覆写 `hp`；当前模型↔hp 映射固定所以一致，但若同一模型不同 hp 会互相覆盖导致后续部件 HP/存档校验错乱）
  - `Editor\Phase1SceneBuilder.cs:266-297`（`Setting<T>`/`VolumeProfile` 子资源添加；`renderer.SetDirty`；无 SSAO 生效验证）
  - `Editor\Phase1SceneBuilder.cs:24-54`（Build 仅检查 `models.Count == 12`，未在构建后自动跑 `Phase1Validation` 或检查 URP/SSAO/渲染资源）
- **问题/复现**：
  - 在 URP 17 中若 `m_Settings`/`Intensity` 等序列化字段路径变化，`FindPropertyRelative` 返回 null 会 NRE 或静默不赋 SSAO 参数；若 `UniversalRendererData` 程序化创建缺少默认 shader/postProcessData，可能运行时渲染粉红/后处理失效；重建时若 `rendererFeatures.Count` 已非 0（例如上次构建残留其他 feature），SSAO 不会补加。
  - `GameObject.Find("Paving")` 返回 null 时 NRE；若 Build 在已有同名对象场景运行（虽然 NewScene Single 降低风险）会误设。
  - 复现：执行 Build Phase 1 后检查 `ColdNightRenderer` 的 SSAO 参数与 `ColdNightURP` 的 shader 引用；在 `Generated` 中保留旧 renderer 添加任意 feature 后重跑 Build，检查 SSAO 是否缺失；查看 Console 是否有字段路径异常。
- **修复建议**：
  - `ConfigurePipeline` 在创建 `UniversalRendererData` 后调用 `ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath)`（或复制默认 URP asset 模板），并在 `Setting` 中判空字段/抛明确异常；SSAO 用类型查找避免重复添加（不只依赖 Count）。
  - `Block` 返回 GameObject，直接 `var paving = Block(...); paving.layer = 9;` 替代 `GameObject.Find`。
  - `Spawn` 若未来需要同模型不同 hp，可把 `ScrapObjectData` 按实例参数克隆/命名，或全局校验同一模型只使用一组 hp/pieces/price。
  - `Build()` 完成后调用 `Phase1Validation.Validate()` 或至少检查 mixer groups、clips、URP renderer features、shader 引用、`models.Count`、场景对象数；在 `ImportModel` 抛错中加入文件路径（已有）与 mesh 数量诊断（已有）。
  - 回归：在 Unity 6000.0.23f1 空工程执行两次 Build + Validate，确认材质/SSAO/后处理/场景/音频总线均生效且可重复构建。

### P2-17 自动化测试与验证覆盖缺口

- **文件/行号**：
  - `Editor\Phase1Validation.cs:16-92`（覆盖场景引用 31 部件、mixer 参数、20 部件击杀与首卖 $12/$60 校验、购买 Saw/Trike、半血装卸、`SaveManager` 提交/恢复/`.bak` 回退、`HubUnloadZone` 单次进区售卖）
  - `tools\tests\Phase1Rules.cs:15-117`（覆盖限幅器、`PartState` 多阈值、过热 push、状态机、T1 预算、1.40 上限、车床转移、种子发牌）
  - `tools\tests\run_rules.ps1:4-9`（仅编译 11 个纯 C# 文件，不含 `SaveDataSchema`/`SaveManager`/`GameBootstrap`/`HUDController`/`DumpTrikeController` 等 Unity 依赖）
- **缺口（建议补充为可自动化检查）**：
  1. **首卖/预算顺序**：验证「先买 Bag24 ($60) + Magnet ($120) 后仍可买 Saw ($420)」及预留上限拒绝逻辑；验证各价格组合不会卡死；当前 `Phase1Rules` 只按特定顺序测试并已拥有 Saw/Trike 后直接购买。
  2. **满包音效/状态**：Bag 12→24→48 容量切换、从非满到 100% 只触发一次 `sfx_bag_full`、满包时 `Collect` 返回 0。
  3. **存档全状态往返**：驾驶中存档→步行恢复；卸货区锁 `unloadLock` 读档后必须出区再进；车斗货物召回/坠落召回/读档守恒；待选牌显示中存档→恢复顺序一致；损坏主档回退 `.bak` 且修复；`.tmp` 残留、目录缺失、Windows `File.Replace` 失败回退；`dirty` 失败重试。
  4. **状态机/物理**：三轮出口被挡时保留驾驶且速度归零；R 就近脱困失败→车库召回；召回不丢货、不触发售卖；`TryExit` 遇 Trigger 不应阻挡（修复 P2-14 后）。
  5. **圆锯边界**：空挥不升温/不加冷却（按修复后规则）；锁定态右键无副作用；`heat` 精确 `.15` 解锁、`1.0` 锁定；`Phase1Rules` 的 push 测试与 GDD 对齐。
  6. **GC/性能**：自动测试难以断言 Unity GC，但可在 Player 压测脚本中采样 Profiler Recorder `GC.Alloc`、帧时间 P95/P99；对 HUD 字符串缓存做单元/审查检查。
  7. **`PartState.Paid` pieces=1/2**：加入纯 C# 边界测试（修复 P2-01 后）。
  8. **Phase1Rules 编译清单**：若将 `SaveDataSchema` 的纯函数部分抽出（如 `PartState`/`InventorySystem` 不依赖 Unity 的部分），可纳入 PowerShell 规则测试；`SaveManager`/`HUD` 需 Unity Test Framework（当前 manifest 未含 `com.unity.test-framework`，Phase 1 可先用 Editor 校验+PlayMode 手测）。
- **修复建议**：按上述条目扩展 `Phase1Validation.Validate`（编辑器态可跑的部分）并新增 `Phase1Rules` 纯逻辑边界用例；在 README 中记录每项测试对应的 GDD 条款。

---

## 5. 重点排查项结论矩阵（含已验证通过项）

| 排查项 | 结论 | 依据 / 说明 |
| :--- | :---: | :--- |
| **部分转移拆分守恒** | ✅ 通过（附 P2-05 上限硬编码） | `ScrapTransferService.cs:8-19`：`value = (long)base*moved/count` 向下取整，源扣多少目标加多少，总 `count`/`baseValue` 严格守恒；`Phase1Rules.cs:85-95` 覆盖 1..80 件×容量 1..48 往返。堆的 `baseValue=count*price`，拆分后仍逐件精确。仅 `InventorySystem.Valid` 的单价上限 45 会在 T3+ 阻断。 |
| **1.40× 报价封顶/取整/叠加** | ⚠️ 部分问题（P1-04、P2-02） | 取整正确：`base + floor(base*bonus/100) == floor(base*(1+bonus/100))`；分批售卖 floor 不高于整批、无刷钱；`Min(40,...)` 总上限存在。但分拣每级 +10%×3=30% 超 GDD +15%；精件 +25% 尚未实现，未来叠加会被 40 截断；`SaveDataSchema` 对 bonus 校验未绑定 rank。 |
| **层级预留死锁 / 首次 T1 预算 Soft-lock** | ✅ 通过（附 P2-09/P1-04 维护性） | 计算：T1 总计 2×$30+15×$50=$810（=GDD 基线 $660 + 3 件可选 $150）；Bag24 $60 + Magnet $120 + Saw $420 = $600，剩 $210；即便按 GDD 基线 $660 也剩 $60。`Buy` 预留 `spent+price > 240`：Saw 前非 Saw 可选仅 Bag24+Magnet=$180≤240，Saw 本身不受预留限制；`Available` 对 Trike/Bag48 要求 Saw，对 Bag48 要求 Bag24，无死锁。`Purchase(Trike)` 的 Recall 先于扣款是副作用风险（P2-09），不构成预算死锁。 |
| **半血部件读档重复掉落** | ✅ 通过（附 P2-03 浮点边界） | `PartState` 保存 `hp` 与 `paidMask`；`SaveDataSchema.Valid:67-68` 强制 `Mask(hp)==paidMask`；`Restore:80-81` 整体替换 `state`；读档后 `Hit` 仅对新增阈值/终结差额掉落（`Phase1Validation.cs:64-66` 实测剩余 14 件且 `Valid` 拒绝无账掉落）。无重复兑现路径；仅 JSON 浮点阈值回读存在低概率误拒（P2-03）。 |
| **卸货区锁跨读档** | ✅ 通过 | `Restore:88` 设置 `platform.locked = save.unloadLock || Contains(trikePos)`；`RequestSale:14-23` 仅在驾车且低速在区内且 `!locked` 时触发，出区才清锁；读档在 `Restore` 阶段不调用 `RequestSale`，`Start` 不触达驾驶售卖；车在区内读档后必须出区再进。`Start:66` 用 `wasAtHub=InDelivery` 抑制背包首帧售卖。唯一边角：读档首帧 `Walk` 仍会 `grid.Collect`（P2-07）。 |
| **三轮车斗守恒** | ✅ 通过 | 车斗库存就是 `Economy.cargo`（`VehicleCargoBed.cs:5-10` 委托 `TryTransferScrap`）；`Restore` 恢复整个 Economy；`Recall`/`RecoverNearby` 仅移动 Transform，不改 Economy、不调用 Sell；`Drive` 仅在 `RequestSale` 返回 true 时售 `Economy.cargo`；`DumpTrikeController.Recall` 不触碰 cargo。召回/坠落/退出驾驶/读档均守恒。 |
| **待选三张牌恢复与排序** | ✅ 通过（附 P2-02 篡改面） | `PerkDraftSystem` 保存 `seed/chosen/triggered/ranks/pending`；`SaveDataSchema.Valid:74-79` 用相同 seed/chosen/economy/dead 重建 `expected` 并逐项比对 `triggered` 与 `pending`；`Refresh:17` 在 `sold==0` 时返回，`pending.Length != 0` 时保持原牌；待选期间 Shop 无法打开（`Walk:251-255` 仅在 pending==0 时 Panel Shop，Resolve 立即切 Draft），所有权无法变化，因此重建一致；`Phase1Validation.cs:59-62` 覆盖顺序与篡改拒绝。 |
| **坏档 `.bak` 回退与修复** | ✅ 通过（附 P2-04 环境健壮性） | `SaveManager.Load:19-35` 依次主档/`.bak`，校验失败继续；有效则 `recovering=candidate!=path`；两者都坏才抛「文件已保留」；`Commit:43` 恢复期用 null backup 替换坏主档并保留 `.bak`；`Phase1Validation.cs:67-73` 覆盖 `{}` 损坏→`.bak` 恢复→修复主档。 |
| **Windows 原子临时文件替换** | ⚠️ 基本正确（P2-04/P2-06） | 写 `.tmp` → `File.Replace(temp, path, bak)` 是同目录 ReplaceFile 原子替换；首次 `File.Move`；校验在写前。缺目录创建、`Flush(true)`/WriteThrough、Replace 失败回退、`.tmp` 清理、失败后 dirty 重试与消息覆盖。 |
| **上下车安全胶囊/出口检查** | ✅ 通过（附 P2-14 加固） | `TryExit:68-82` 对 4 个偏移做地面层 9 Raycast（距离 2）、法线点积 ≥0.85、胶囊半径 0.34 从点+0.36 到 +1.48 检查层 0|8；覆盖 CharacterController（半径0.31、高1.8、中心0.9）空间并留余量；偏移 1.5/2.2 与三轮盒半长 0.825/1.39 保持 0.335/0.47m 间隙不会自碰；`Restore:94-98` 驾驶存档用 TryExit/备用点再胶囊检查；失败则 `Drive:277` Notice 并保留驾驶。`TryExit` 未忽略 Trigger、未显式边界校验为加固项；Phase 1 场景无 Trigger 且三轮 Free 约束使偏移仍在围栏内。 |
| **卡住 R / 车库召回丢货或白嫖售卖** | ✅ 通过（附 P2-09 购买副作用） | `Walk:224-230` 仅回站可 R 召回，`Recall` 只 Park 到 garage 并置 `platform.locked=false`；`Drive:261-271` R 先 `RecoverNearby` 再 `Recall`，召回后 `platform.locked = Contains(trike.position)`（车库在区外 false），`return` 跳过 `RequestSale`；cargo 保持不变；未触发售卖。`Purchase(Trike)` 的 Recall 先于 Buy 是 API 副作用（P2-09），不丢货但应修正。 |
| **硬度门槛绕过** | ✅ 通过 | `ToolController.cs:86-92` 攻击前 `blocked = Current.level < part.data.tier` 直接 return；`PartState.Hit:32` 再次 `level < hardness` 返回 0；`ScrapPart` 唯一伤害入口调用 `Hit`；T2 需 Lv2 圆锯（`Phase1SceneBuilder.cs:374,394`：price≥20→tier2；工具等级 1/2）；工具切换与存档 `tool==1` 均校验 `Owns(Saw)`。手锤蓄力/圆锯 float 伤害无法绕过。无 Phase 1 外调用入口。 |
| **圆锯热量边界** | ⚠️ 有问题（P1-03） | 连续切割热量 `dt*.17`、冷却 `.32+.08*cooling/s`、锁在 `heat>=1` 设置/`<=.15` 释放、存档校验 `overheated/heat` 边界逻辑完整；但 push 语义与 GDD 相反、空挥/硬度锁/无目标也加热并冷却、锁定态右键无响应、驾驶/暂停/菜单期间热量冻结。 |
| **每帧 GC 分配** | ❌ HUD 不达标（P1-01）；热路径其余基本无分配（附 P2-10/11） | `HUDController.OnGUI` 每事件字符串拼接与分段绘制；`ShopUI`/`PerkDraftUI` 菜单拼接。热路径无分配：`SpatialGrid.Collect`（无 new）、`InteractionRaycaster.Scan`（只 `GetComponentInParent` CPU 无 managed alloc）、`FirstPersonController.Walk`、`DumpTrikeController.Drive`（`Physics.SyncTransforms` CPU 非 GC）、`AudioManager.Mix`（仅 `SetFloat` 字符串调用，无 managed 分配）、`PeakLimiter.Process`/`MasterCeiling.OnAudioFilterRead`（数组预分配、无 Unity API）；`Resolve` 稳态 `Refresh` 无分配。**事件路径分配**：`Drop` new `PileState`/`InventorySystem`、池首次 Instantiate、`Save()` 每次 `PartState[]`/`List`/`SaveDataSchema`/JSON 字符串/文件写入。 |
| **事件解绑/泄漏** | ✅ 无问题 | 全部脚本无 C# `event`/`Action` 订阅、无线程/协程长期持有未释放对象；`OnApplicationQuit/Pause` 仅调用 Save；`MasterCeiling` 音频回调数组固定；`ObjectPool` 复用池对象。仅 `SpatialGrid` 空 cell 列表不清理（内存很小，P2-10）。 |
| **GDD Phase 1 验收项** | ✅ 基本覆盖（细节见 P1/P2） | 两档废品（T1 17/T2 14，共 31/297 件/$7110 base，README 一致）、手锤/圆锯、背包/售卖、背包 12→24→48、三轮 80 格车斗、首卖+1/3+2/3 三次三选一、部分损伤、车斗装卸、JSON 存读、通关面板均已实现。规格细节/性能/GC 问题见 P1/P2；GDD 全量 8 工具/15 道具/T3–T6 等属于后续阶段范围（见第 7 节）。 |
| **Art & Audio Phase 1 规格** | ⚠️ 大部分一致（P2-15） | 调色板导入参数、URP 光照/雾/SSAO/Bloom/ACES/色彩、天空盒三色、HUD 主色 Token、混音器总线/暴露参数、音量 dB 公式、BGM 交叉淡入/强化层 0.8s、受击变体不连播/阻挡冷却 .18s/圆锯音高 .95→1.18/拾取 +.04 cap1.48/售卖 60ms/满包一次/三选一 duck -8dB 均按规格实现；偏差：HUD alpha/斜切/标签/持续切割火花/限幅器 -1.1dBTP/F5 提示/滑条持久化。 |

---

## 6. 建议的复审验证清单（交 Codex 修复后执行）

1. **构建与基础验证**：Unity 6000.0.23f1 打开工程 → `Scrap Breaker/Build Phase 1` → `Validate Phase 1`，确认 Console 无异常，`Generated/`、`Scenes/Phase1.unity`、`ColdNightRenderer` SSAO、URP Pipeline 资源、Mixer 参数、12 模型全部生效。
2. **核心流程回归**：拆 2 起始木箱→收 12 件→首卖 $60→三选一→买 Bag24+Magnet→拆 T1→买 Saw $420→买 Trike $1200→T2 用圆锯→装斗→驶入卸货区低速倾倒→首次/1/3/2/3 三次三选一→全清 297 件→通关面板。
3. **存档回归**（每项存读两次）：
   - 圆锯跨 75/50/25% 阈值（半血+已兑现 1/2 件）读档核对剩余 HP、`paidMask`、地面堆件数/价值、无重复掉落。
   - 车斗有货时：步行存档读档、驾驶中存档读档（应步行恢复）、R 召回后存档读档、坠图召回后存档读档；核对 cargo 件数/价值不变、未白嫖售卖。
   - 车停在卸货区（锁 true/false）存档读档：必须驶出再进才售卖一次；读档瞬间不售卖。
   - 待选牌显示中存档读档：牌面/顺序/`chosen/triggered/seed` 一致；待选期间不可开商店。
   - 主档写入 `{}`/截断/改版本：从 `.bak` 恢复；双坏：保留文件并显示原因；恢复后再次保存修复主档；目录不存在/文件只读/模拟 `File.Replace` 失败的提示与重试。
   - 修改 `bonus` 超上界、改 `ranks` 分布、改 `picks`（若实现）：`Load` 拒绝并保留文件。
4. **状态机/物理回归**：
   - 把三轮四侧贴近部件/围栏/站点，按 E：所有出口被挡时保留驾驶、速度归零；按 R：RecoverNearby 或车库召回；召回不丢货、不售卖、后续仍可卸货一次。
   - 站到 AtHub 内各位置买 Trike；钱包不足时调用 Purchase 不应改变车辆位置/朝向。
   - 出口位置放 Trigger（测试修复后）不应阻止下车；读档驾驶状态玩家落点安全。
   - 圆锯：空挥不升温；无目标/被硬度锁目标不触发 push 冷却；锁定态右键无副作用；热量 `.15`/`1.0` 边界与冷却；驾驶/暂停/菜单回来热量行为符合设计。
5. **性能/GC 回归**：Profiler Recorder 采样 60 秒常态拆解+拾取，`GC.Alloc` = 0 B/帧；60 秒满负荷驾驶+拆解+多 UI 压力，P95≤16.7ms、P99≤25ms；检查 `Physics.SyncTransforms`/HUD 绘制/音频 SetFloat 峰值；独立 Player 音频测 Master 峰值 ≤ -1.0 dBTP（如按规格调整）。
6. **规格验收**：Antigravity 按 `ART_AND_AUDIO_SPEC.md` §1–§5 逐项核对 HUD 视觉（alpha/斜切/锁定文案/标签/满包标识）、切割火花、BGM 交叉淡入/强化层/duck、SFX 音高与冷却、调色板材质/光照参数。

---

## 7. 范围与路线图说明（非缺陷，供阶段对齐）

- 本审计针对 Phase 1 垂直切片（2 档废品、手锤/圆锯、背包/售卖、三轮单货舱、首组/前 3 次三选一、基础 JSON 存读与通关）。GDD v4 中 T3–T6、8 把工具、其余 13 种道具、机甲/快艇、无人机/蜘蛛/激光塔、压缩包/黑洞、元素/酸/霜、12 件泰坦与 15 次构筑里程碑均未在 Phase 1 实现，按 `TEAM_WORKFLOW.md` 阶段划分属于 Phase 2–4 交付；本报告未将其作为 Phase 1 缺陷计分，但 **P2-05 的硬编码会让 Phase 2 一接入 T3 数据即触发拾取/存档失败，务必在 Phase 2 开发前先泛化**。
- GDD §8 的 4×4 区块剔除、300 拾取代理/32 动态刚体、260m 地图、P95/P99 与 0 B GC 独立 PC Player 压测尚未在仓库中提供场景/报告；当前 HUD 与存档热路径（P1-01/P1-02）已可预见不达标，需在 Phase 2 压测前解决。

---

### 审核签署

- **审计角色**：DeepSeek（QA & Edge-Case Auditor）
- **代码改动**：无（仅生成本报告 `D:\Program Filme\GAME\PHASE1_AUDIT_DEEPSEEK.md`）
- **门禁结论**：**有条件通过静态初审**——Phase 1 核心交易/存档/状态机不变量未见 P0 阻断；**P1-01～P1-04 需修复并复审**，P2 条目建议按优先级排期。修复后请附 Unity Editor `Validate Phase 1` 结果、Profiler 60 秒数据与独立 Player 音频峰值记录，提交复审放行。
