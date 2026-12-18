# 废墟拆解者 · Phase 1 试玩与审核

用 Unity 6000.0.23f1 打开本目录，等 URP 与 glTFast 包解析完毕。工程使用旧版 Input Manager 的默认键轴，目标为 Windows PC。首次导入后按以下顺序操作。

1. 执行 **Scrap Breaker → Build Phase 1**。此命令重建 `Assets/_Project/Generated/` 中的预制体、材质和数据，写入 `Assets/_Project/Scenes/Phase1.unity`，设置渲染管线与构建场景列表。保留手工改动前请另存场景。
2. 在该场景编辑模式执行 **Scrap Breaker → Validate Phase 1**。检查场景引用、混音参数、首趟收益、半血掉落、待选牌、备份恢复和进区锁。检查使用临时目录，不改玩家存档。
3. 按 Play。拆掉正前方两个木箱，收满 12 件回站交付，基础收入应为 $60。首卖和清理 1/3、2/3 时各选一张牌。先买背包和磁铁仍能靠 T1 解锁 $420 圆锯。三轮车售价 $1,200。

| 操作 | 按键 |
| --- | --- |
| 行走、加速、跳跃 | WASD、Shift、空格 |
| 拆解、蓄力松锤或圆锯猛推、切换 | 左键、右键、1 / 2 或滚轮 |
| 回站交付与商店 | 靠近自动交付，F 打开商店 |
| 对准后车斗装入或取回，对准驾驶座上下车 | E、Shift + E、E |
| 驾驶、制动、卸货 | WASD、空格，驶入绿色平台降至 2 m/s 以内，每次入区只卖一次 |
| 召回与脱困 | 在回收站步行按 R 召回，驾驶按 R 就近脱困，保留车斗 |
| 存档与设置 | F5 或 Esc。存档位于 Application.persistentDataPath 下的 phase1.json，上一份为 phase1.json.bak |

本切片计 17 个 T1 和 14 个 T2。全清共 297 件，基础总值 $7,110，全部交付后结算。驾驶中保存后会在安全位置步行恢复。审核时可在圆锯跨越掉落阈值后、车斗未空时、待选牌显示时分别退出重进，核对剩余 HP、原始件数、总价值及选项顺序。车停在卸货坪读档应先出区再进区才会卸货。

## 复验工具

以下命令在本目录用 PowerShell 执行。生成器依赖同级 `ArtAudio/textures/palette_map.json` 和已复制的色板。规则测试需要支持 C# 9 的 Roslyn 编译器，可用 `-CompilerPath` 指定 csc.exe。

```powershell
& 'D:\Program Filme\Blender\blender.exe' --background --python-exit-code 1 --python tools/blender/build_phase1_assets.py
& 'D:\Program Filme\Blender\blender.exe' --background --python-exit-code 1 --python tools/blender/verify_phase1_assets.py
& .\tools\tests\run_rules.ps1
```

规则测试覆盖掉落、硬度、过热、库存、报价、驾驶状态、种子发牌及限幅器。Unity 导入、实际音频输出峰值、15–25 分钟节奏和帧时间须在编辑器与独立 Player 中另验。主输出使用四倍插值估计峰值，目标留出 0.1 dB 余量。
