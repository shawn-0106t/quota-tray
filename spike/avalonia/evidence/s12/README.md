# S12 视觉回归证据（HANDOFF §12 两项 S4 视觉缺陷 + FIX2 all-three / 选中态扩展）

状态：**FIX2 最终回归已完成：修复前基线 FAIL → FIX2 最终 PASS**（2027-01-02，`task-6` 完成；`task-3` 为上一轮 FIX1 验证，已保留记录）。

- `baseline.json`：修复前（HEAD `0411e77…`）**FAIL**：14/14 个 30 DIP 圆底目标 FAIL、28/28 个分段标签 FAIL；健康对照全部 PASS。
- `final.json`：**FIX2 构建（强制 Rebuild，DLL 19:18:00）PASS**：
  - 30 DIP 圆底目标 **38/38 PASS**（4 张 managed Kimi ×6 + 2 张 all-three Kimi ×6 + 2 张 DeepSeek four ×1）
  - 健康对照：mcost 圆底数字 **18/18**、`%` 单位 **24/24**、右侧小字扫描 **102/102**；FreeType 独立字体参考 **17/17**
  - all-three 专项 **12/12 PASS**（2 张整窗 ×6 检查：窗口高度、主/次卡行分离、16 DIP “73” 底缘、value-ink→Weekly bar 间隙、Weekly bar 高度/73% 填充、次卡高度）
  - 设置窗标签 **42/42 PASS**（6 张设置截图 ×7 标签）；选中覆盖 **complete=True**（7 个标签每个都至少 1 次选中 + 1 次未选中）；居中 panel-tab 对照自检 4/4
  - 生成 36 张标注自检图，JSON 中 `annotatedCrops` 全部与磁盘实际文件一致（`annotatedCropsBase = spike/avalonia/evidence/s12`）

范围：新增 `spike/avalonia/evidence/s12/**`（74 个文件）；最终阶段按 lead 指示重跑 S4 并保留重生成的 `spike/avalonia/evidence/s4/**` 截图/JSON（17 个 tracked 文件）；S2/S3 回归产生的 20 个 tracked 证据修改已 `git restore` 还原。未改产品代码、`REPORT.md`、`HANDOFF.md`，未 commit/push（产品代码由 num-fix/seg-fix 修改）。临时缓存/日志都在 gitignored 的 `.shots/s12-verify/`。

## 1. 覆盖的缺陷、FIX2 变化与判据

FIX2 产品代码（本回归验证的最终状态）：
- `Styles.axaml`：`TextBlock.num` 只保留字体样式；新增 `TextBlock.num-big`（`LineHeight=40` + `Margin=0,0,0,-8.5`）作为 30 DIP 读数的 opt-in；`TextBlock.num-placeholder` 用 `LineHeight=40`（占位符底 margin 由代码补 11−8.5）。
- 30 DIP 使用点标 `num-big`：`KimiPane.axaml` 的 `CacheWeekValue` / `CacheTodayValue`、`DeepSeekPane.axaml` 的 `BalanceTotal`、`KimiPane.BuildPrimaryCard` 的动态 value。
- 16 DIP 次卡 value 仅 `num` + 本地 `LineHeight=19.2`、无 margin（Review H-1 修复）；`KimiPane.axaml` 的 `QuotaHost` 由 Grid 改为 `StackPanel`（Review H-2 修复）。
- 新样例 `--kimi all-three`：5-Hour 31% + Monthly 12% 主卡行，Weekly 73% 次卡行在下方（窗高 608 DIP / 954×1368 px）。

### 1.1 面板大号数字底缘（`s12_glyph.py`）

30 DIP `num` 圆底数字检查对象：

- Kimi managed：`5-HOUR 31`（3）、`MONTHLY 12`（无圆底数字，仅识别/平底对照）、`CACHE 7D 99.5`（9、9、5）、`CACHE TODAY 99.7`（9、9）；`%`（`num-unit` 15 DIP）为健康对照。
- Kimi all-three：30 DIP 主卡 31/12 与 cache 99.5/99.7 与 managed 完全相同（6 个圆底目标）；16 DIP 次卡 “73” 在 §1.3 单独检查。
- DeepSeek four：余额 `¥45.44`（5 为圆底目标；¥/4 为平底/竖脚对照）；四个模型金额 `¥28.50 / ¥12.88 / ¥2.13 / ¥0.88`（`mcost` 15 DIP SemiBold，健康对照 9 个/主题）。
- 右侧 19–23 px 小字（header stamp、Decode `135.8 tok/s`、Extra `No data`、CLI `0.39.1` 等 17 个/张 Kimi 图）用同一硬切口判据作对照。

测量完全来自截图 PNG 像素，不依赖固定像素坐标：ROI 内分位数自适应估计 paper/ink → 亮度投影覆盖度 alpha → alpha ≥ 0.40 的 8 邻域连通域切字（暗色 `¥45.44` 的 `44` 连体时按列投影谷值拆为两个字形）→ 30 DIP 高度带（38–60 px）+ 行/间距聚类到读数（Kimi 恰好 4 组、DeepSeek 余额 1 组、mcost 4 组；数量/字数不符记 error 并 FAIL）→ 每个字形测底缘：

- `bottomMassRatio`：最底行 coverage 质量 / 峰值行质量；
- `opaqueRunRatio`：最底行 alpha ≥ 0.85 的最长连续段 / 字形 ink 高度；
- `bottomSolidity`：最底行 alpha ≥ 0.85 的像素数 / 最底行 alpha > 0.08 的像素数。

判据（`s12_glyph.THRESHOLDS`）：
- 30 DIP 圆底数字 `roundDigit`：`bottomMassRatio ≤ 0.68` 且 `opaqueRunRatio ≤ 0.32` 且 `bottomSolidity ≤ 0.80`。
- 15 DIP mcost / `%` 单位 / 小字与 16 DIP 次卡 ‘3’ 的 `smallControl`：只要求 `opaqueRunRatio ≤ 0.32` 且 `bottomSolidity ≤ 0.80`（小字号圆底的天然 `bottomMassRatio` 可达 ~0.68，不纳入该组判定）。

**标定证据（`baseline.json` 修复前 vs `final.json` FIX2）**：

| 证据 | 结果 | bottomMassRatio | opaqueRunRatio | bottomSolidity |
|---|---|---|---|---|
| 30 DIP 圆底目标（baseline，14 项） | **14 FAIL** | 0.712–0.917 | 0.404–0.489 | 0.864–0.958 |
| 30 DIP 圆底目标（FIX2 final，38 项） | **38 PASS** | 0.278–0.504 | 0.060–0.204 | 0.250–0.625 |
| mcost 圆底数字（18 项，baseline/final 数值不变） | **18 PASS** | 0.427–0.676 | 0.083–0.250 | 0.250–0.625 |
| `%` 单位（baseline 8 / final 24） | 全部 PASS | 0.638（浅）/ 0.719（深） | 0.000 | 0.000 |
| 右侧小字扫描（baseline 34 / final 102） | 全部 PASS | — | 0.000 | 0.000 |
| FreeType 参考 30 DIP（67.5 px，7 个） | **PASS** | 0.004–0.005 | 0.000 | 0.000 |
| FreeType 参考 15 DIP（33.75 px，9 个） | **PASS** | 0.138–0.186 | 0.000 | 0.000 |
| FreeType 参考 16 DIP “73” 的 ‘3’（36 px，1 个） | **PASS** | 0.484 | 0.074 | 0.200 |

修复前/后 30 DIP 具体值（节选，完整逐项在 JSON）：
- baseline：Kimi light `3` 0.912/0.447/0.875（h=47）、`9` 0.712–0.715/0.404/0.905、`5` 0.898/0.457/0.913；Kimi dark `3` 0.914/0.489/0.958、`9` 0.714–0.716/0.404–0.426/0.864–0.909、`5` 0.916/0.478/0.917；DeepSeek light `5` 0.904/0.457/0.913、dark `5` 0.917/0.478/0.917。
- FIX2 final：Kimi light `3` 0.363/0.100/0.357（h=50）、`9` 0.278–0.279/0.060–0.080/0.250–0.333（h=50）、`5` 0.394/0.102/0.357（h=49）；Kimi dark `3` 0.470/0.200/0.625（h=50）、`9` 0.367/0.140–0.160/0.500–0.615（h=50）、`5` 0.504/0.184/0.562（h=49）；DeepSeek light `5` 0.392/0.102/0.357（h=49）、dark `5` 0.504/0.204/0.625（h=49）；all-three 主卡/cache 与 managed 同值。
- 底缘 bbox 在底部恢复 2–3 px：Kimi `31` [101,348,129,394] → [101,348,129,397]；`99.5` [100,608,131,654] → [100,608,131,657]；DeepSeek `5` [176,337,203,382] → [176,337,203,385]。
- 平底/竖脚字形（`12` 的 1/2、`¥`、4、7）不参与 `roundDigit`，记录在 `nonTargetFlatGlyphs`（baseline 16 个，final 32 个）。
- FreeType 参考由脚本运行时现场用 Pillow/FreeType 以 4x 超采样渲染 `WINDIR\Fonts\seguisb.ttf`（缺失时退 `segoeuib.ttf`，都缺失记 available=false 并跳过自检），不参与 app PASS/FAIL 判定，只证明判据接受未裁切的自然字形。

### 1.2 设置窗分段标签居中（`s12_seg.py`）+ L-2 选中态覆盖

- 几何按 XAML DIP ×2.25：窗宽 404；卡片边距 28 + 边框 1 + pane 边距 14 → seg-track 左 43 DIP、宽 318 DIP；padding 3、列间距 2、cell 高 30 DIP、圆角 8 DIP。track 顶 y 从截图的 `SegTrackColor` 色带检出；Theme 3 格、Refresh interval 4 格。
- 校验：每张图恰好 2 条 track 色带；活动紫色 ring 在格边框带检出，其 bbox 中心/尺寸与解析格相差 ≤2.5 / ≤3.0 px，否则 error → FAIL；manifest 的 `expectedSelected` 逐图断言活动 ring 所在格的标签（命令行真实点击是否生效）。
- 标签 ink：格内圆角矩形（活动格腐蚀 4 px 排除 1 DIP ring 与 AA；非活动格腐蚀 2 px），相对格内背景亮度差 ≥ 40 且剔除紫色 fringe 的像素取 bbox。
- 偏差：`dx = ink 中心 x − 格中心 x`；`dy = ink 中心 y − 格中心 y`；`topOffset = ink 顶 − 格中心 y`；`bottomOffset = ink 底 − 格中心 y`。
- 居中对照取自同批 panel 截图的 provider tab（XAML 显式居中，同一 12.5 DIP `seg-item`、30 DIP 格高；无下伸部对照 Kimi，有下伸部 p 的对照 DeepSeek）。下表数值由 [final.json](final.json) 的 `segLabels.summary.reference` 直接生成/核对（每 theme×class n=4，脚本对 8 张 panel 的对照标签自动聚合；如重跑 final 请以 JSON 为准，勿手改）：

  | 主题 | descender 类（对照标签） | n | dx (px) | dy (px) | topOffset (px) | bottomOffset (px) |
  |---|---|---|---|---|---|---|
  | light | 无（Kimi） | 4 | −0.24 | +0.50 | −9.50 | +10.50 |
  | light | 有（DeepSeek，p） | 4 | −0.26 | +3.50 | −9.50 | +16.50 |
  | dark | 无（Kimi） | 4 | −0.12 | +0.50 | −9.50 | +10.50 |
  | dark | 有（DeepSeek，p） | 4 | −0.26 | +3.50 | −9.50 | +16.50 |

- 判据（225%）：`|dx| ≤ 2.5 px`；`|dy − 同 descender 类对照 dy| ≤ 2.0 px`；`|topOffset − 对照 topOffset(−9.50)| ≤ 2.0 px`。带下伸部：`System`(y)、`Light`(g)；其余 `Dark`、`1 min`、`5 min`、`10 min`、`30 min` 与对照 `Kimi` 无下伸部。

**L-2 选中态补齐**：S4 四张设置图只覆盖选中 System / Dark / 5 min / 10 min。新增 `capture_s12_settings_selected.py` 在隔离状态目录真实点击：
- `final/settings-light-light-1min.png`（light）：点击 Theme `Light`（DIP 202,111）与 Refresh `1 min`（84.25,189）→ ring 断言选中 `Light + 1 min`；
- `final/settings-dark-light-30min.png`（dark）：点击 Theme `Light`（202,111）与 Refresh `30 min`（319.75,189）→ ring 断言选中 `Light + 30 min`。

最终 6 张设置截图 ×7 标签 = **42 项**：`settings-light.png`(System/5 min)、`theme-dark-settings.png`(System/5 min)、`settings-selected.png`(Dark/10 min light)、`settings-restarted-dark.png`(Dark/10 min dark)、两张新图（Light/1 min light；Light/30 min dark）。选中覆盖（`segLabels.selectionCoverage`）：

| 标签 | selected 次数 | unselected 次数 |
|---|---|---|
| System | 2 | 4 |
| Light | 2（两张新图） | 4 |
| Dark | 2 | 4 |
| 1 min | 1（新图 A） | 5 |
| 5 min | 2 | 4 |
| 10 min | 2 | 4 |
| 30 min | 1（新图 B） | 5 |

final manifest `requireFullSelectionCoverage=true`，脚本在 7 个标签任一缺失 selected 或 unselected 时记 error → FAIL；FIX2 结果 `required=True complete=True missing=[]`。baseline manifest 为历史 4 张图（无 Light/1 min/30 min 选中态），`required=false complete=false`，仍 28/28 FAIL。

**修复前/后测量对比**：

| 指标 | baseline（28 项） | FIX2 final（42 项） | 容差 |
|---|---|---|---|
| dx | −84.00…−39.81 px | −0.94…+1.00 px | ±2.5 px |
| dy（原始 ink 中心） | −12.50…−9.00 px | +0.50…+4.00 px | — |
| dy 相对同 descender 类对照 | −13.00…−12.50 px | 0.00…+0.50 px | ±2.0 px |
| topOffset | −22.50 / −21.50 px | −9.50 / −8.50 px | 参照 −9.50 ±2.0 px |
| ring 几何误差 | ≤1.0 px | ≤1.12 px | 中心 ≤2.5、尺寸 ≤3.0 px |

final 逐标签：System dx −0.50 / dy +4.00（adj +0.50）/ top −8.50；Light dx +0.50…+1.00 / dy +3.50（adj 0.00）/ top −9.50；Dark dx −0.50…+0.50 / dy +0.50 / top −9.50；1 min dx +0.44 / dy +0.50；5 min dx −0.69 / dy +0.50；10 min dx +0.19…+0.69 / dy +0.50；30 min dx −0.94…−0.44 / dy +0.50（top 均 −9.50）。参照自检 4/4 PASS。

### 1.3 all-three（FIX2 新增，`s12_allthree.py`）

`--kimi all-three` 整窗（954×1368 px = 424×608 DIP）浅/深各一张，独立 `allThree` section（计入总 verdict）。全部锚点从像素检测（不硬编码 y）：

1. 30 DIP 主卡数字（31/12）与 cache 数字（99.5/99.7）：由 §1.1 同一判据在 `panelGlyphs.checks` 中检查（每张 6 个圆底目标，共 12 个/2 张）；`%` 单位与小字对照同样纳入。
2. 发丝线（hairline）：在内容宽度（97..856 px）上统计中性色、亮度落在 paper±(18..45) 的长行（≥500 px），合并连续行为 hairline band；accent 条：紫色像素（r−g≥12、b−r≥15）连续段 ≥6 px 的行合并为 band。
3. 主卡行 / Weekly 次卡行不重叠（H-2）：主卡 bars（第一组 accent band）之后、次卡顶部发丝线之前的所有 ink 行即主卡 notes（`Resets in 3h 33m` / `Resets in 17d 16h`）；次卡顶部 = 主卡 bars 之后第一条 hairline；次卡内 Weekly bar 上方左侧字形中高 12–20 px 的是 `WEEKLY` 标签（6 个字母），右侧高 20–32 px 的两个字形是 16 DIP `73`。断言主卡 notes 底 < 次卡顶部发丝线 < WEEKLY 标签顶，并给出 clear gap。
4. 16 DIP “73” 不被裁切（H-1）：`7` 是斜脚/平底字形（暗色天然底行 solidity=0.80 恰在阈值上），仅作参考记录；圆底 `3` 用 `smallControl` 硬切口判据（`opaqueRunRatio ≤ 0.32` 且 `bottomSolidity ≤ 0.80`）判定。
5. 16 DIP “73” 不与 Weekly bar 碰撞：`3` 的 ink 底到最后一行 AA 行（y=558）→ Weekly bar 顶行（y=580）的 clear gap 必须 ≥ 6.0 DIP；同时窗口高度、Weekly bar 高度（4.0 DIP ±0.5）、填充比例（73% ±0.03）、填充起点（content left ±2 px）、次卡高度（block span − 10 DIP QuotaHost 底 margin 与 50.222 DIP 的差 ≤1.0 DIP）各自断言。

阈值与理由（`s12_allthree.THRESHOLDS` / `EXPECTED`）：

| 检查 | 期望/阈值 | FIX2 实测（浅/深相同） | 理由 |
|---|---|---|---|
| 窗口高度 | 608.0 ± 1.0 DIP | 608.0 DIP（1368 px） | num-fix 布局探针 608.0；1 DIP 容差覆盖像素取整 |
| 主卡 notes → 次卡顶部发丝线 clear gap | ≥ 4.0 DIP 且 WEEKLY 标签在主卡 notes 之下 | 32 px = **14.222 DIP**（notes 底 y=465 → 次卡发丝线 y=498；WEEKLY 标签顶 y=545，距 notes 79 px=35.111 DIP） | H-2 旧 Grid 重叠时会 ≤0/负；14.2 DIP 的余量对行高取整稳健 |
| 16 DIP `73` 中 `3` 的底缘 | `opaqueRunRatio ≤ 0.32` 且 `bottomSolidity ≤ 0.80` | 浅：run 0.154 / solidity 0.400（ratio 0.500）；深：run 0.231 / solidity 0.545（ratio 0.637） | 与 15 DIP 对照同一尺寸无关硬切口判据；16 DIP 天然底行较厚，不用 30 DIP 的 ratio 阈值 |
| `73` ink 底 → Weekly bar 顶 clear gap | ≥ 6.0 DIP | 21 px = **9.333 DIP**（edge gap 22 px = 9.778 DIP；ink 底 y=558 → bar 顶 y=580） | 布局探针值盒底→bar 顶 7.111 DIP ≈16 px；ink 底高于值盒底约 5 px（16 DIP 基线到盒底的 descent 空间），故 ink 级期望约 9.3 DIP。阈值 6.0 DIP 给 ±3.3 DIP 余量；旧 H-1 样式模拟实测：值盒 y 13.778..33.333 DIP、bar top 32.000 DIP、数字 ink 底约 30.667 DIP → ink→bar clear gap ≈ **0.889 DIP**（为正但低于 6.0 DIP 阈值，weeklyValueToBarGap 会 FAIL）；同一旧布局窗口高约 **603.1 DIP**（低于 608±1，windowHeight FAIL）与次卡高 **45.333 DIP**（低于 50.222±1，secondaryCardHeight FAIL）。负向对照来自评审探针/旧样式模拟实测，未回退产品代码制造截图 |
| Weekly bar | 高 4.0 ±0.5 DIP；填充 0.73 ±0.03；起点 content left ±2 px | 高 9 px = 4.0 DIP；填充 97..651 = 555 px / 760.5 px = **0.7298**；起点 97 = content left | 73% 样例值；XAML MeterBar Height=4；`%` 为与宽度无关的绝对比例 |
| 次卡高度 | 由 block span − 10 DIP 推导，50.222 ±1.0 DIP | 次卡发丝线→cache 发丝线 135 px = 60.0 DIP → 推导 **50.0 DIP**（比探针 50.222 小 0.222，来自 0.5 px 取整） | 探针 50.222 DIP；发丝线 1 DIP 的像素取整允许 ±1.0 DIP |
| Weekly `73` 两字形 | 参考：`7` 浅 ratio .243/run .115/solidity .60；深 .273/.154/.80；`3` 浅 .500/.154/.400；深 .637/.231/.545 | 完整记录在 `referenceValueGlyphs` | `7` 为平底斜脚（暗色 solidity=0.80 在阈值边界），不作裁切判据；`3` 通过硬切口判据 |

FIX2 两条主题的 `allThree.checks` 12/12 PASS，`errors=[]`。标注图：`final/panel_kimi_allthree_{light,dark}__weekly-secondary.png`（蓝线=主卡 notes 底 / 次卡发丝线 / Weekly bar 填充，绿框=`3`，灰框=`7`）+ 4 张读数标注/主题。

### 1.4 L-1：`annotatedCrops` 路径修复

上一版 JSON 把裁剪路径写成 `final/panels/<name>`，但文件实际扁平写在 `final/<name>`（`baseline/panels/...` 同样不存在）。现已修复：
- 脚本 `crop_record()` 用实际写入文件（`crops_dir/filename`）的仓库相对路径记录（相对 `spike/avalonia/evidence/s12`：`final/<name>.png`、`baseline/<name>.png`），并在写入时 `is_file()` 断言；`annotatedCropsBase = "spike/avalonia/evidence/s12"` 随之写入 JSON。
- 退出前再次断言 `annotatedCrops` 每条记录对应磁盘文件存在，否则抛错 exit 2。
- 核对结果：baseline 16 条、final 36 条（`len(annotatedCrops)` 与 `missing` 均为 0）；`final/` 共 46 个文件 = 36 张标注图 + 6 张 panel 捕获 + 2 张设置捕获 + `capture-panels.json` + `capture-settings-selected.json`，全部被引用/允许，无旧产物残留（已按新清单核对并清理 `__pycache__`）。

## 2. 文件与复现

```
spike/avalonia/evidence/s12/
  tools/                               7 个文件
    s12_common.py                      路径/JSON/git blob 读取（相对定位，无本机绝对路径）
    s12_glyph.py                       字形覆盖度、连通域、底缘判据、mcost/%/小字对照、FreeType 参考
    s12_allthree.py                    all-three 行分离 / bar / 16 DIP “73” 检查（独立 section）
    s12_seg.py                         seg 几何、ring 校验、expectedSelected、标签 ink、对照聚合、判定
    verify_s12_visual.py               主脚本：manifest → 分析 → baseline/final.json + 标注图 + 路径断言
    capture_s12_panels.py              修复后 Debug exe 截 6 张 panel：Kimi managed/all-three + DeepSeek four × 浅/深
    capture_s12_settings_selected.py   修复后 Debug exe 真实点击截 2 张选中态设置图（Light+1 min 浅 / Light+30 min 深）
  manifests/
    baseline.json                      8 张 HEAD 证据（4 panel + 4 settings），全部 rev=0411e77…，带 expectedSelected
    final.json                         14 张 working-tree 证据（8 panel + 6 settings），requireFullSelectionCoverage=true
  baseline.json                        基线结果（verdict=FAIL：14/14 目标 FAIL、28/28 标签 FAIL；对照全 PASS；allThree N/A）
  baseline/                            16 张扁平标注自检图（12 panel 裁剪 + 4 settings）+ 路径在 JSON 中为 baseline/<file>
  final.json                           FIX2 最终结果（verdict=PASS，见开头统计）
  final/                               46 个文件：
    panel-kimi-{light,dark}.png        2 张 Kimi managed 捕获（954×1255）
    panel-kimi-allthree-{light,dark}.png  2 张 all-three 捕获（954×1368）
    panel-deepseek-{light,dark}.png    2 张 DeepSeek four 捕获（954×1352）
    settings-light-light-1min.png      新选中态设置图（909×1519，Light + 1 min，light）
    settings-dark-light-30min.png      新选中态设置图（909×1519，Light + 30 min，dark）
    capture-panels.json                6 张 panel 的参数/尺寸/sha256
    capture-settings-selected.json     2 张设置图的点击 DIP 坐标/期望选中/sha256/日志 backfill
    <role>__*.png                      36 张扁平标注自检图（Kimi managed 4 图×4 读数=16；all-three 2 图×(4 读数+1 次卡行)=10；
                                       DeepSeek four 2 图×(余额+mcost)=4；settings 6 图×1=6）
  README.md                            本文件
```

命令（worktree 根，`$env:PYTHONUTF8='1'`）：

```powershell
# 1) 基线（只读 HEAD blob，离线，约 12 s；verdict=FAIL，exit 0 与 --expect fail 相符）
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py `
  --manifest spike/avalonia/evidence/s12/manifests/baseline.json `
  --out spike/avalonia/evidence/s12/baseline.json `
  --crops spike/avalonia/evidence/s12/baseline --expect fail

# 2) 最终（需要先强制重建 + 重生成 S4 证据 + 下面的捕获；离线验证约 22 s；verdict=PASS，exit 0）
python spike/avalonia/evidence/s12/tools/capture_s12_panels.py            # 6 张 panel，约 26 s
python spike/avalonia/evidence/s12/tools/capture_s12_settings_selected.py # 2 张设置图，约 12 s
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py `
  --manifest spike/avalonia/evidence/s12/manifests/final.json `
  --out spike/avalonia/evidence/s12/final.json `
  --crops spike/avalonia/evidence/s12/final --expect pass
```

`verify_s12_visual.py --expect fail|pass|any`：0 = 与期望相符，1 = 不符合，2 = 脚本/清单/路径错误。两个捕获脚本会先检查 `tasklist` 中是否有 `QuotaTray.Avalonia.exe`（单实例互斥）并加载 S4 的 backdrop/隔离环境 helper；不触碰正式 `%APPDATA%`、`HKCU` 或产品代码。

## 3. FIX2 最终阶段执行记录（2027-01-02）

触发：lead 放行 `task-6`（S12-VERIFY2），代码最终状态为 FIX2（task-5 completed；num-fix 确认不再改产品文件/启动 app）。全程串行；每次启动前 `tasklist` 确认无 `QuotaTray.Avalonia.exe`。

| 步骤 | 命令/脚本 | exit | 墙钟耗时 | 结果 |
|---|---|---|---|---|
| 强制重建 | `dotnet build avalonia -t:Rebuild` | 0 | 4.0 s（MSBuild 3.55 s） | **0 warning / 0 error**；`QuotaTray.Avalonia.dll` mtime **19:18:00** 晚于全部最终源文件（Styles.axaml 19:09:00、KimiPane.axaml 19:09:04、KimiPane.axaml.cs 19:09:06、AppOptions/SampleData 19:01:27、SettingsWindow 18:03:19） |
| Core 测试 | `dotnet test avalonia/QuotaTray.Avalonia.Core.Tests` | 0 | 4.4 s | **249 passed** / 0 failed / 0 skipped |
| App 测试 | `dotnet test avalonia/QuotaTray.Avalonia.Tests` | 0 | 4.4 s | **46 passed** / 0 failed / 0 skipped（含 NumericTextStyleTests、KimiPaneLayoutTests、SampleDataTests、TestWorkspace helper） |
| S4 settings | `verify_settings.py` | 0 | 20.7 s | **一次 PASS**；`naturalCard=618.00 naturalWindow=675.00 height=675.00 maxWindow=676.80`（高度未变） |
| S4 skills | `verify_skills.py` | 0 | 9.2 s | PASS |
| S4 clamp | `verify_layout_clamp.py` | 0 | 4.9 s | PASS（`naturalCard=618.00 / clamped=True / height=300.00`） |
| S4 theme | `verify_theme.py` | 0 | 24.2 s | PASS；`AppsUseLightTheme` 原值 1 → 运行后读回 1 |
| S4 ime-automation | `verify_ime_automation.py` | 0 | 7.3 s | PASS |
| S4 login | `verify_login.py` | 0 | 13.5 s | PASS（probe + host；网络可用） |
| S4 windows | `verify_windows.py` | 0 | 12.7 s | PASS |
| s12 panel 捕获 | `capture_s12_panels.py` | 0 | 26.3 s | 6/6：managed 954×1255、all-three 954×1368、DeepSeek four 954×1352（浅/深） |
| s12 选中态捕获 | `capture_s12_settings_selected.py` | 0 | 11.7 s | 2/2：Light+1 min（浅）、Light+30 min（深），909×1519 |
| s12 最终验证 | `verify_s12_visual.py --manifest …/final.json --out …/final.json --crops …/final --expect pass` | 0 | 22.5 s | **verdict=PASS**（见 §3.1） |
| S2 回归 | `s2/tools/verify_tray.py` | 0 | 20.2 s | PASS（未触发既有 Shell_NotifyIconGetRect flake） |
| S2 回归 | `s2/tools/verify_motion.py` | 0 | 11.9 s | exit 0 |
| S3 回归 | `s3/tools/verify_live.py` | 0 | 34.5 s | exit 0（tooltip/refresh 失败语义保持） |

S4 重跑后 `evidence/s4` 全部 JSON `verdict=PASS`：`settings.json`、`skills.json`、`layout-clamp.json`、`theme.json`、`ime-automation.json`、`login.json`、`login-probe.json`、`windows.json`。S2/S3 回归产生的 20 个 tracked 证据修改已 `git restore -- spike/avalonia/evidence/s2 spike/avalonia/evidence/s3` 还原（还原后这两目录 `git status --short` 为空）；S1 未重跑。

**本轮 flake**：**无**。S4 七脚本首次全部 PASS，`verify_settings.py` 未复现上一轮（FIX1 阶段）第 4 步 ActiveTab 真实点击 5 s 超时的启动/输入时序 flake（上一轮原样重跑即 PASS，脚本从未改动）。`verify_tray.py` 也未复现 REPORT 记录的启动时序 flake。`verify_theme.py` 运行前后注册表均为 1。`verify_login.py` 需网络与桌面（真实账号登录仍为既有 UNVERIFIED）。`capture_*.py` 启动前 `tasklist` 无残留进程、捕获后无残留进程。

**耗时**：仪器化步骤合计约 **244 s ≈ 4.1 min**（构建+测试 12.8 s；S4 七脚本 92.5 s；s12 捕获 38.0 s；s12 最终验证 22.5 s；基线重生成 11.6 s；S2/S3 66.6 s）；加核对/文档端到端约 15 分钟。

### 3.1 S12 FIX2 最终结果（`final.json`）

```
profile=final expect=PASS verdict=PASS
panel glyph targets: 38 checks, 38 PASS, 0 FAIL
panel controls: mcost round digits 18/18 PASS; % units 24/24 PASS; small-text scan 102/102 PASS
font reference self-test: available=True roundDigits=17 allPass=True
seg labels: 42 checks, 42 PASS, 0 FAIL
seg reference self-test: allPass=True
seg selection coverage: required=True complete=True missing=[]
all-three: PASS images=2 checks=12 PASS=12 FAIL=0
annotated crops: 36 under spike/avalonia/evidence/s12/final
```

- 计数分解：30 DIP 目标 38 = `panel_kimi_{light,dark}`(S4) 12 + `panel_kimi_{light,dark}_s12` 12 + `panel_kimi_allthree_{light,dark}` 12 + `panel_deepseek_{light,dark}`(four) 2。`%` 单位 24 = 6 张 Kimi kind 图 ×4；小字扫描 102 = 6×17；mcost 18 = 2 张 DeepSeek ×9；FreeType 17 = 30 DIP 7 + 15 DIP 9 + 16 DIP ‘3’ 1；标签 42 = 6 张设置图 ×7；all-three 12 = 2 张 ×6。`nonTargetFlatGlyphs` 32；所有 errors 为空。
- 14 张 final 图的 sha256（前 12 位）：`panel_kimi_light`（S4）与 `panel_kimi_light_s12` 均为 `d673e036b694`；`panel_kimi_dark` 与 `panel_kimi_dark_s12` 均为 `59cd47819f28`；`panel_kimi_allthree_light` `d9e57728a140`、`_dark` `e1cf3ba1945f`；`panel_deepseek_light` `8b7b0a7f2ce9`、`_dark` `d6846d345520`；`settings_light` `b6b47a8574f7`、`settings_dark` `a03b05f23406`、`settings_selected` `66d8f9dded3b`、`settings_dark_restarted` `ec96205b835b`、`settings_light_selected_light_1min` `d5cddef07ec1`、`settings_dark_selected_light_30min` `70d8678a49ac`。managed/four 与四张原设置图的哈希与上一轮 FIX1 最终验证完全一致（FIX2 对这些状态 UI 零变化），all-three 与两张新选中态图为新增；两张独立进程的 Kimi managed 截图字节相同。
- 30 DIP 目标（38 项）：`bottomMassRatio` 0.278–0.504、`opaqueRunRatio` 0.060–0.204、`bottomSolidity` 0.250–0.625、ink 高 49–50 px；对照数值见 §1.1。
- 标签（42 项）：dx −0.94…+1.00 px、dy 相对对照 0.00…+0.50 px、topOffset −9.50/−8.50 px；ring 校验中心/尺寸最大偏差 ≤1.12 px；选中覆盖 7/7 标签（见 §1.2）。
- all-three：12/12 PASS，几何实测见 §1.3（行间 clear gap 32 px=14.222 DIP；16 DIP `73` ink→bar clear gap 21 px=9.333 DIP；bar 9 px=4.0 DIP、填充 0.7298；次卡 block 60.0 DIP→card 50.0 DIP；窗口 608.0 DIP）。

### 3.2 已知灵敏度 / 硬编码字体度量限制（L-3）

- **灵敏度与 1 px 级截断**：底缘判据针对“圆底被水平切掉至少约 2–3 px”的缺陷标定。修复前 14/14 目标三项指标全部超阈（ratio 0.712–0.917 vs 0.68、run 0.404–0.489 vs 0.32、solidity 0.864–0.958 vs 0.80）；FIX2 健康字形余量充足（ratio ≤0.504、run ≤0.204、solidity ≤0.625）。若截断只有约 **1 px**，最底行质量与不透明连续段只会小幅变化，**可能漏检**；本回归不声称能证明 1 px 级无截断。判据只对圆底数字 0/3/5/6/8/9 生效，平底/竖脚字形（1/2/4/7、¥）本就不适合作为裁切指标；16 DIP 次卡 `7` 的暗色天然 solidity=0.80 恰在阈值处，因此 ‘7’ 仅记录、不断言，只断言圆底 ‘3’。
- **字体/DPI 依赖**：字形判据与 FreeType 参考按 225% 下 Segoe UI Semibold（`seguisb.ttf`）标定（30 DIP→67.5 px，15 DIP→33.75 px，16 DIP→36 px）；FreeType 参考依赖 `WINDIR\Fonts` 字体存在，缺失时跳过并记 `available=false`。换字体/换 DPI 会改变天然底行的 AA 比例，阈值需重新标定；本证据只覆盖 225% 主屏。
- **布局常量/单测字体度量**：本脚本的格子/内容几何来自 XAML DIP 常量（seg: 43/318/3/2/30/8 DIP；panel: 43/338 DIP；all-three: content 97..856 px、QuotaHost 底 margin 10 DIP、Weekly bar 高 4 DIP、次卡 50.222 DIP、窗高 608.0 DIP、值盒→bar 7.111 DIP），不是字体无关的自动测量。num-fix 新增的样式/布局单测（`NumericTextStyleTests`、`KimiPaneLayoutTests`）同样以 Segoe UI 的度量常量（自然行盒 39.944 DIP、ascent 等）作断言，属于 Windows Segoe UI 前提下的守卫，不是跨字体通用证明。
- **all-three 阈值余量**：value ink→bar clear gap 阈值 6.0 DIP，而实测 9.333 DIP（−3.3 DIP 余量，允许 ~7 px 的 AA/取整波动）；行分离阈值 4.0 DIP，实测 14.222 DIP。旧 H-1 样式模拟实测：值盒 y 13.778..33.333 DIP、bar top 32.000 DIP、数字 ink 底约 30.667 DIP → ink→bar clear gap ≈ **0.889 DIP**（为正但低于 6.0 DIP 阈值，weeklyValueToBarGap 会 FAIL）；同一旧布局窗口高约 **603.1 DIP**（低于 608±1，windowHeight FAIL）与次卡高 **45.333 DIP**（低于 50.222±1，secondaryCardHeight FAIL）。H-2 旧 Grid 重叠时主卡行与次卡行行距 ≤0（primarySecondaryRowSeparation 会 FAIL）。这些负向对照来自评审探针/旧样式模拟实测，并非在旧二进制上重拍的 all-three 截图（该样例 FIX2 新增，旧构建无此状态）。
- **设置标签容差**：dx ±2.5 px、dy 相对同 descender 类对照 ±2.0 px、topOffset ±2.0 px；±1 px 级抖动可吸收；光学 side-bearing 差异若超过 2.5 px 需人审，不应盲目放宽。
- **覆盖范围**：本回归只覆盖 Kimi managed / all-three、DeepSeek four 的 30 DIP 圆底 `num`，mcost、`%` 单位、右侧小字对照与 6 张设置截图的 7 个标签。placeholder/empty、wallet/legacy、no-key/error 等整窗状态、多 DPI/多屏、真实账号登录不在本文件范围（前两者由 num-fix 的逐像素/高度探针覆盖；真实登录仍 UNVERIFIED）。
- **环境**：S4 的 theme/windows/login/IME 依赖交互桌面与焦点（不可锁屏）；`verify_login.py` 依赖网络；单实例互斥与构建锁 exe（捕获脚本已有 `tasklist` 预检）；S4 重写的 JSON 为 Windows 换行，git 提示 CRLF 将按仓库规则规范化（内容 diff 仅时间戳/耗时字段）。

### 3.3 最终工作树变化（本任务结束时）

`git status --short`：

```
 M avalonia/AppOptions.cs                                   (num-fix, FIX2 all-three CLI)
 M avalonia/Models/PanelData.cs                             (num-fix, FIX2 KimiSampleState.AllThree)
 M avalonia/Models/SampleData.cs                            (num-fix, FIX2 all-three sample)
 M avalonia/QuotaTray.Avalonia.Tests/AppOptionsTests.cs     (num-fix, FIX2 test)
 M avalonia/Themes/Styles.axaml                             (num-fix, FIX2 num/num-big split)
 M avalonia/Views/DeepSeekPane.axaml                        (num-fix, BalanceTotal num num-big)
 M avalonia/Views/KimiPane.axaml                            (num-fix, cache num-big + QuotaHost StackPanel)
 M avalonia/Views/KimiPane.axaml.cs                         (num-fix, primary num-big + secondary comment/placeholder)
 M avalonia/Views/SettingsWindow.axaml                      (seg-fix, 7 seg-item center)
 M spike/avalonia/evidence/s4/ime-after-delete.png
 M spike/avalonia/evidence/s4/ime-entered.png
 M spike/avalonia/evidence/s4/layout-clamp.json
 M spike/avalonia/evidence/s4/login-host.png
 M spike/avalonia/evidence/s4/login-probe.json
 M spike/avalonia/evidence/s4/login.json
 M spike/avalonia/evidence/s4/settings-clamped-top.png
 M spike/avalonia/evidence/s4/settings-light.png
 M spike/avalonia/evidence/s4/settings-restarted-dark.png
 M spike/avalonia/evidence/s4/settings-save-failed.png
 M spike/avalonia/evidence/s4/settings-selected.png
 M spike/avalonia/evidence/s4/settings.json
 M spike/avalonia/evidence/s4/theme-dark-panel.png
 M spike/avalonia/evidence/s4/theme-dark-settings.png
 M spike/avalonia/evidence/s4/theme-light-panel.png
 M spike/avalonia/evidence/s4/theme-light-settings.png
 M spike/avalonia/evidence/s4/theme.json
?? avalonia/QuotaTray.Avalonia.Tests/KimiPaneLayoutTests.cs (num-fix, new)
?? avalonia/QuotaTray.Avalonia.Tests/NumericTextStyleTests.cs (num-fix, new)
?? avalonia/QuotaTray.Avalonia.Tests/SampleDataTests.cs     (num-fix, new)
?? avalonia/QuotaTray.Avalonia.Tests/TestWorkspace.cs       (num-fix, new)
?? spike/avalonia/evidence/s12/                             (new, 74 files)
```

`git diff --stat`（已跟踪文件）：**26 files changed, 124 insertions(+), 38 deletions(-)** = 9 个产品/测试文件（`AppOptions.cs` +3/−2、`PanelData.cs` +7、`SampleData.cs` +12/−4、`AppOptionsTests.cs` +10、`Styles.axaml` +27/−2、`DeepSeekPane.axaml` +1/−1、`KimiPane.axaml` +8/−4、`KimiPane.axaml.cs` +27/−3、`SettingsWindow.axaml` +14/−7）+ 17 个 `spike/avalonia/evidence/s4` 文件（截图/JSON 重生成，内容 diff 仅时间戳/耗时等）。`evidence/s12` 为新增未跟踪（74 文件：tools 7、manifests 2、README、baseline.json、final.json、baseline/ 16、final/ 46）。`evidence/s1`、`evidence/s2`、`evidence/s3` 无改动；`.shots/` 被 gitignore；`evidence/s12` 各目录已确认无 `__pycache__`。未改产品代码、`REPORT.md`、`HANDOFF.md`；未 commit/push（最终提交由 lead 做）。

### 3.4 上一轮（FIX1，task-3）记录摘要

FIX1 阶段曾用同一脚本验证 30 DIP `num`（`LineHeight=40` + `-8.5` margin 直接放在 `.num` 上）与 7 个 `seg-item` 居中：当时 final（4 张 managed Kimi + 2 张 DeepSeek four、4 张设置图）为 26/26 数字目标、mcost 18、`%` 16、小字 68、标签 28 全 PASS；`verify_settings.py` 首次运行出现一次 ActiveTab 点击 5 s 超时，原样重跑 PASS；S4 其余六脚本、S2/S3 三脚本均通过。独立审查随后发现 H-1（`.num` 负 margin 泄漏到 16 DIP 次卡）与 H-2（QuotaHost Grid 多行重叠），num-fix 完成 FIX2 返工（`.num-big` opt-in、StackPanel、all-three 样例）；本文件的 final 证据已全部更新为 FIX2 构建（DLL 19:18:00），旧 FIX1 的 final.json/final 产物已被覆盖。baseline.json 与 baseline/ 仍为 HEAD `0411e77…` 修复前证据（仅按 L-1 修正了裁剪路径记录、补充 expectedSelected 断言与 16 DIP FreeType ‘3’ 参考，数值结果不变）。
