# Scrap Breaker / 废墟拆解者

> A 3D first-person industrial demolition & salvage incremental game built with **Unity 6 (URP)** and **Blender**.  
> 一款基于 **Unity 6 (URP)** 与 **Blender** 打造的第一人称 3D 工业拆解与废墟回收增量游戏。

![HUD Preview](ArtAudio/hud_scenes/hud_scene_normal.png)

## Features / 核心特性

- **260m × 260m Multi-Elevation Open Salvage Yard（260m × 260m 六大立体废墟分区）**
  - **Hub 回收枢纽**：安全交付坪、三载具停泊车库、回收终端商店。
  - **T1 外围轻废堆场 → T2 废弃汽修车棚 → T3 锈蚀双层炼钢厂（+4.5m 二层钢构平台与双斜坡）→ T4 废弃重工干船坞（+3.0m 船坞与 22m 龙门吊）→ T5 地下能源机电深坑（-8.0m 下沉深坑与 18m 宽斜坡）→ T6 中心泰坦反应堆广场（+2.5m 高台、四向斜坡与 12 部件沉睡泰坦）**。
  - 4×4 空间区块（65m/格）动态视觉剔除，逻辑状态与计时器全图保持守恒。
- **8 Tiered Demolition Tools（8 把拆解工具，Lv.1–Lv.8）**
  - 生锈手锤/撬棍、电动圆锯（过热管理）、气动铆钉破碎锤（震荡波/震地猛击）、工业热熔焊枪（热爆）、高频声波震荡器（共振标记引爆）、重型等离子切割枪（高能激光）、引力磁力拆解炮（18m 旋涡吸尘）、量子解构射线（产出压缩块 + 25s 轨道轰击 + 核心专属解构）。
- **3 Drivable Vehicles & 4 Hauler Drones（3 款可驾驶载具 + 4 台搬运无人机）**
  - 工业三轮斗车、履带重型工程机甲（最高 Lv.6 车载钻 + 磁力吸盘 + 车载压缩）、磁悬浮回收快艇（低空悬浮 + 14m 尾流吸附）。
  - 支持低速驶入绿区单次自动倾倒、车库安全召回（保留货物、防白嫖售卖）与最多 4 台自动搬运无人机。
- **4 Elemental / Tactical Gadgets & 15-Milestone Perk Draft（道具协同 + 15 次三选一）**
  - 粘性 C4、液氮喷罐（脆化）、强酸腐蚀弹（固定来源等级腐蚀 + 破甲）、微型黑洞（单次不可重入压缩）。
  - 15 次确定性种子三选一（含池耗尽后一次性兜底词条），支持完整历史重放校验。
- **Cold Night Industrial Art & Layered Dynamic Audio（冷夜工业低模美学 + 分层动态音画）**
  - 32 件 Blender 倒角低模 GLB 资产搭载定制 `IndustrialPropPBR` 着色器（拉丝金属/哑光做旧质感、逐件随机风化、接触压暗、冷月菲涅尔边缘光与 GPU Instancing），配合解析导数三平面 `IndustrialWorldPBR`（雨湿沥青积水反光、混凝土接缝）、流动夜空与天际线、`VolumetricLightCone` 体积光锥、ACES 色调映射、2× MSAA + SMAA、半分辨率 Depth SSAO 与三档自动减面 LOD（LOD0/LOD1/LOD2）。
  - 16,462 件高密度壁对壁三至四层叠放废墟零件（支持旧版 9,839 件存档无损自动扩容迁移），支持抽底后重力连锁垮塌；32×32 零 GC 空间网格细粒度分帧流式渲染（远景全图可见 + 近距投影/碰撞）+ 单线程后台分页原子存档；5 首全图平滑交叉淡入淡出连续 BGM 歌单 + 28 条工业打击/压缩/无人机/泰坦 SFX，经 `ColdNight.mixer` 与 `MasterCeiling` 限幅器输出。
- **Standalone Windows App & Strict Atomic Saves（独立 Windows 应用体验 + 严格守恒与原子双备份存档）**
  - 启动标题主菜单（继续存档 / 归档开新局 / 操作指南 / 主音量、震动顿帧与「高/均衡/流畅」三档画质 / `F3` 性能监视浮标 / 新手三步上手引导）与一键打包 `.exe` / 可分享 `.zip` 管线。
  - 原始零件数与基础价值全链路守恒（`Sold + Bag + 3 Vehicles + 4 Drones + Ground == Paid Parts`），写临时文件后原子替换 `.bak`，自动归档跨版本布局旧档并支持双坏档只读保护。

## Asset Showcase / 资产预览

| Phase 1 (Core Yard) | Phase 2 (Gadgets & Proto Titan) | Phase 3 (Heavy Tools & Vehicles) |
| :---: | :---: | :---: |
| ![Phase 1 Models](ArtAudio/model_previews/showcase_12models.png) | ![Phase 2 Models](ArtAudio/model_previews/showcase_phase2_10models.png) | ![Phase 3 Models](ArtAudio/model_previews/showcase_phase3_10models.png) |

## Quick Start / 快速运行

### Requirements / 环境要求

- **Unity `6000.0.23f1`**（含 URP `17.0.3`、`com.unity.cloud.gltfast` `6.10.3`，已在 `UnityProject/Packages/manifest.json` 声明）
- Windows PC（默认 Input Manager 键位）

### Build & Play in Unity Editor / 在 Unity 编辑器中生成并试玩

1. 在 Unity Hub 中打开 [`UnityProject/`](UnityProject/)，等待资源与包导入完成。
2. 在顶部菜单执行：
   - **Phase 3 完整大世界（推荐）**：`Scrap Breaker → Build Phase 3 World (260m)` → `Scrap Breaker → Validate Phase 3`
   - **一键打包独立可分享应用（发给朋友）**：`Scrap Breaker → Package Shareable App (.zip)`，自动生成含自定义图标与 `开始前必读.txt` 的 `Release/ScrapBreaker-Win64-v1.1.0.zip`（或选 `Build Windows Game (.exe)` 仅生成 `Build/ScrapBreaker/ScrapBreaker.exe`）
   - Phase 2 机制原型场：`Scrap Breaker → Build Phase 2 Prototype` → `Scrap Breaker → Validate Phase 2`
   - Phase 1 垂直切片：`Scrap Breaker → Build Phase 1` → `Scrap Breaker → Validate Phase 1`
3. 点击 **Play** 即可开始试玩。

### Controls / 基础操作

| Action / 操作 | Key / 按键 |
| --- | --- |
| 移动 / 冲刺 / 跳跃 | `WASD` / `Shift` / `Space` |
| 主拆解 / 副功能（蓄力/激光/轨道轰击等） | 鼠标左键 / 鼠标右键 |
| 切换工具（Lv.1–Lv.8） | `1`–`8` 或鼠标滚轮 |
| 切换 / 部署道具（C4 / 液氮 / 强酸 / 黑洞） | `Q` / `G` |
| 45m X 光稀土扫描 | `V` |
| 回收站商店终端 / 手动保存 / 性能监视 / 暂停菜单 | `F` / `F5` / `F3` / `Esc` |
| 载具上下车 / 背包装车 / 机甲压缩 / 召回归位 | `E` / `Shift+E` / `C` / `R` |
| 切换全屏 / 窗口模式 | `Alt + Enter` |

## Automated Rule Tests / 自动化规则测试

项目内置 3 套离线纯 C# 规则回归套件（总计 **13,466** 条检查断言）：

```powershell
# Phase 2 规则回归（86 条断言）
powershell -ExecutionPolicy Bypass -File UnityProject/tools/tests/run_phase2_rules.ps1

# Phase 3 规则回归（822 条断言）
powershell -ExecutionPolicy Bypass -File UnityProject/tools/tests/run_phase3_rules.ps1
```

> Phase 1 规则套件（`UnityProject/tools/tests/run_rules.ps1`，12,558 条检查）需使用支持 C# 9+ 的 Roslyn `csc`。

## Project Structure / 目录结构

```text
├── ArtAudio/                  # 美术与音频规范、512x512 调色板、渲染预览图、BGM/SFX 源文件
├── UnityProject/
│   ├── Assets/_Project/
│   │   ├── Art/               # 32 件 GLB 模型与调色板贴图
│   │   ├── Audio/             # ColdNight.mixer、5 首 BGM 与 SFX
│   │   ├── Scripts/           # Phase 1 / Phase 2 / Phase 3 Core、Runtime 与 Editor 构建校验脚本
│   │   └── Shaders/           # Cold Night 天空盒着色器
│   ├── Packages/              # Unity 包清单
│   ├── ProjectSettings/       # Unity 6 项目配置
│   └── tools/                 # Blender 建模/预览生成脚本与 C# 规则回归测试
├── GDD.md                     # 游戏设计文档
├── TEAM_WORKFLOW.md           # 三方协作工作流与质量门禁规范
├── PHASE1_AUDIT_DEEPSEEK.md   # Phase 1 边界漏洞审计报告
├── PHASE2_AUDIT_DEEPSEEK.md   # Phase 2 边界漏洞审计报告
└── PHASE3_AUDIT_DEEPSEEK.md   # Phase 3 边界漏洞审计报告
```

## License / 开源协议

本项目基于 [MIT License](LICENSE) 开源。
