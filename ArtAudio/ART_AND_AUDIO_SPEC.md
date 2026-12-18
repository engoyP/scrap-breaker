# Scrap Breaker — 美术审美与音频交接规格书（Art & Audio Spec v1 · Phase 1）

> **致 Codex（开发 & 建模）与 DeepSeek（审核）**：本文档与 `textures/`、`audio/` 下的真实资产一起构成 Phase 1 视听基线。所有颜色、光照、HUD、音频总线与 Blender UV 映射均以本目录为准。

---

## 1. 视觉风格定位：冷夜科幻工业风（Cold Night Sci-Fi Industrial）

- **画面铁律（防脏、防塑料、防光污染）**：
  1. **克制的冷夜底色**：80% 画面保持低饱和深夜板岩蓝（`#141B29` ~ `#2D3748`）与工业枪灰，让剩下的 20% 高亮霓虹强调色（弱点电光青 `#00F0FF`、稀土金 `#FFD23F`、回收站安全绿 `#2CE89B`、警报红 `#FF2E54`）一眼跳出。
  2. **粗糙度/金属度分层**：全项目使用一套 `512×512` 三联贴图（Albedo + Emission + URP MetallicGlossMap），木箱/橡胶完全哑光，废车/钢架/泰坦带高金属冷反光，避免全场景塑料感。
  3. **低特效可读性**：即使玩家在设置中关闭 Bloom、抖动与闪光，所有弱点、可拾取物与纯装饰碎片仍须通过**独立几何外形 + 明确静态边框/图标**清晰区分。

---

## 2. 512×512 全局共享材质与 Blender 5.3 对接规范

### 贴图清单（`ArtAudio/textures/`）
| 文件 | Unity URP Lit 槽位 | 导入设置要求 |
| :--- | :--- | :--- |
| `palette_albedo_512.png` | `Base Map` | sRGB = ON，Filter = **Point** 或 Bilinear（配合 4px 内缩防渗色），Compression = High Quality / None |
| `palette_emission_512.png` | `Emission Map`（勾选 Emission，HDR Color = `#FFFFFF` × `Intensity 2.2`） | sRGB = ON，Filter = Point |
| `palette_metallic_smooth_512.png` | `Metallic Map`（URP 默认读取 R=Metallic, A=Smoothness） | **sRGB = OFF**，Smoothness Source = Metallic Alpha |
| `palette_map.json` | Blender `bpy` 脚本读取源 | 含 64 格 ID、名称、Hex、金属/平滑度及 Unity/Blender 标准 UV 中心与安全边界 |

### Blender 5.3 自动赋 UV 约定（给 Codex 的 `bpy` 脚本）
- 比例：`1 Blender Unit = 1 Unity Meter`；导出前务必 `Apply Rotation & Scale`。
- 倒角：可见硬边统一 `Bevel Modifier`（`width = 0.025m`，`segments = 2`，`harden_normals = True` 或配合 `Weighted Normal`）。
- UV 映射：直接读取 `palette_map.json` 中对应色块的 `uvCenter`，将材质面片的 UV 顶点收缩至 `[uMin, vMin, uMax, vMax]` 中心点即可，全项目绝大多数静/动态物体可共享 **1 个 URP Lit 材质球**（最大化 SRP Batcher 效率）。

---

## 3. Unity 6 URP 冷夜光照与后处理预设

| 项目 | 推荐参数 | 设计目的 |
| :--- | :--- | :--- |
| **天空盒（Skybox）** | Procedural / Gradient 深夜蓝：天顶 `#070C18` → 地平线 `#13203A` → 地面 `#0B101B` | 衬托冷夜轮廓，不抢发光物件亮度 |
| **主方向光（冷月光）** | Color `#7FA6D9`，Intensity `0.85`，Rotation `(42°, -35°, 0°)`，Soft Shadows（Shadow Distance `65m`） | 勾勒倒角边缘高光与清晰投影 |
| **环境光（Environment）** | Trilight Gradient：Sky `#1D2D4D` / Equator `#162138` / Ground `#0C111C` | 暗部不死黑，保留工业结构细节 |
| **距离雾（Fog）** | Exponential Squared，Color `#101A2E`，Density `0.0065` | 制造 `260m×260m` 废墟的层次纵深并柔和远景过渡 |
| **SSAO（URP Renderer Feature）** | Intensity `0.45`，Radius `0.35`，Direct Lighting Strength `0.25` | 强化倒角接缝和废品堆叠的立体模型感 |
| **Global Volume — Bloom** | Threshold **`1.15`**，Intensity **`0.42`**，Scatter `0.62` | **仅让 Emission 发光色块起晕**，普通漫反射面绝不泛白 |
| **Global Volume — Tonemapping** | **ACES**，Post Exposure `+0.15`，Contrast `+8`，Saturation `+6` | 电影级冷暖高光压缩 |
| **局域补光（点/聚光灯）** | 仅放于回收站（安全绿 `#2CE89B` + 暖白工灯 `#FFF2CC`）与 T6 泰坦广场（电光青 `#00F0FF`）；其余区域用自发光 + Light Probe，控制实时光源数量 | 保障 GTX 1650 1080p 稳定 60 FPS |

---

## 4. 科幻工装头盔 HUD 视觉规范（Sci-Fi Visor HUD）

### 颜色 Token
- 面板基底：`rgba(11, 18, 32, 0.78)`（深蓝半透明磨砂）
- 主边框细线：`#1E3A5F`（1px），激活/聚焦态：`#00F0FF`（电光青）
- 警示/满包/硬度锁：`#FF9F1C`（琥珀黄）或 `#FF2E54`（警报红）
- 收益/安全区：`#2CE89B`（安全绿）与 `#FFD23F`（稀土金）
- 字体：数字强制等宽（`JetBrains Mono / Cascadia Mono / Roboto Mono`），中文用无衬线科技体（如思源黑体 Medium/Bold）。

### 屏幕分区与状态规则（16:9 基准，Safe Area 外留 `24px` 边距）
1. **顶部中央（罗盘 + 总进度）**：
   - 紧凑型 45° 斜切角细条，仅显示总清理进度百分比 + **单个主方向信标**（满包优先指回收站，进入 T6 指核心，其余指回收站）。
2. **屏幕中心（动态准星）**：
   - **默认态**：4 段极细冷白短线，中心 2px 弱点。
   - **可拆目标态**：准星微亮电光青，外圈附着部件弧形血条 + 材质/等级小标签（如 `T1 · LV.1`）。
   - **硬度不足/锁定态**：优先级高于血条！中心切换为琥珀/红**锁形图标** + 简短原因（`需要 LV.2 圆锯` 或 `需先拆除外部部件`）。
   - **弱点锁定态**：准星四角收缩并高亮电光青菱形。
3. **左下角（背包 + 现金 + 无人机）**：
   - 斜切角工装卡片：大号等宽现金数字（变化时向上跳动）、分格背包容量条（`18 / 24`，≥85% 转琥珀黄，100% 转警报红并亮起「满包返程」静态标识）、购入无人机后追加紧凑「在途格数」徽标。
4. **右下角（主工具 + 热量/蓄力 + 消耗品）**：
   - 当前主工具图标与槽位号（`1~8`）、电动圆锯过热条 / 磁力炮蓄力条、当前道具库存与信标冷却倒计时。

---

## 5. 音频架构与 Phase 1 资产清单（AudioMixer + BGM/SFX）

### Unity 6 AudioMixer 总线图
```text
Master (Limiter -1.0 dBTP)
├── Music (暴露 MusicVolume)
│   └── MusicDuck (三选一弹窗 / 重大通关播报时平滑衰减 -8 dB，0.25s)
├── SFX (暴露 SFXVolume)
├── Ambience (暴露 AmbienceVolume，冷夜低频工业风声铺底)
└── UI (暴露 UIVolume，不受 Pause 暂停影响)
```
- **音量滑块转 dB 公式（强制）**：
  ```csharp
  float db = slider01 <= 0.0001f ? -80f : 20f * Mathf.Log10(slider01 * slider01);
  mixer.SetFloat(paramName, db);
  ```
- **严禁裸 AudioSource**：所有音效组件必须指定 Mixer Output Group。

### Phase 1/2 Studio v2 BGM 轨道（`ArtAudio/audio/bgm/`，均已母带归一化至约 `-24 LUFS` / `≤ -1.5 dBTP`，16 小节 A/B 曲式无缝循环）
| 文件（均含 `.ogg` + `.wav`） | BPM / 调式 / 时长 | 用途与无缝切换策略 |
| :--- | :---: | :--- |
| `bgm_hub_chill` | 96 BPM · Dm9 · 40.0s | 回收站安全区循环（Juno 铺底 + FM 电钢 + B 段旋律抬升）；进出站 1.5s 交叉淡入淡出 |
| `bgm_ruins_t1_t2_base` | 112 BPM · Dm · 34.3s | T1–T2 冷夜探索拆解基底层（八度滚动贝斯 + 80s 门限军鼓 + 第 8/16 小节通鼓过门） |
| `bgm_ruins_t1_t2_intense` | 112 BPM · Dm · 34.3s | **垂直强化层（与 base 精确同样本长度对齐）**：同时静音播放，连续拆解/驾驶冲刺时 0.8s 淡入至 0 dB |
| `bgm_deep_pit_t5` | 104 BPM · Dm Phrygian · 36.9s | T5 地下能源深坑暗夜工业张力轨道（金属敲击回声 + 酸性滤波脉动） |
| `bgm_titan_preview` | 126 BPM · Dm Harmonic · 30.5s | T6 泰坦巨构终局决战 Darksynth 燃曲 |

### Phase 1/2 SFX 资产与防重复规则（`ArtAudio/audio/sfx/`，共 34 项：Phase 1 核心 20 项 + Phase 2 拓展 14 项，真峰值 ≤ -1.5 dBTP）
| 文件 | 播放规则与 Game Feel 调参 |
| :--- | :--- |
| `sfx_hit_wood_01~03.wav` | 随机抽取且不连播同一变体，叠加 `Pitch 0.95 ~ 1.06` 抖动 |
| `sfx_hit_metal_01~03.wav` | 随机抽取不连播，叠加 `Pitch 0.94 ~ 1.07` 抖动 |
| `sfx_hit_blocked_01~02.wav` | 硬度不足触发，固定低沉辨识度，冷却 0.18s 防刷屏 |
| `sfx_saw_loop.wav` / `sfx_saw_overheat.wav` | 圆锯持续切割无缝循环（过热 Pitch `0.95→1.18`）；过热满槽瞬间播泄压音 |
| `sfx_trike_engine_loop.wav` / `sfx_trike_dump.wav` | 三轮电驱循环（随车速 Pitch `0.85→1.30`）；卸货平台整车倾倒播液压倾泻音 |
| `sfx_break_burst.wav` | 物件解体瞬间触发，大型物件 Pitch 降至 `0.85` 增强厚重感 |
| `sfx_pickup_pip.wav` | 连续拾取零件时，每次 Pitch 递增 `+0.04`（上限 `1.48`，间隔 >0.45s 复位），极度解压 |
| `sfx_sell_coin_tick.wav` / `sfx_sell_complete.wav` | 回收站连珠炮售卖每 60ms 触发一次（Pitch 递增），结束播确认和弦 |
| `sfx_bag_full.wav` / `sfx_ui_click.wav` | 满包瞬间触发一次；科幻菜单悬停/点击使用轻量 `sfx_ui_click` |
| `sfx_perk_appear.wav` / `sfx_perk_select.wav` | 弹出三选一时触发 `MusicDuck (-8 dB)` 并播放 appear；确认选牌后播 select 并恢复音乐 |
