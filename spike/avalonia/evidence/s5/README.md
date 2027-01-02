# S5 收尾验证记录

> 日期：2027-01-02。范围：S5 结论与交接（只改文档；前序最终代码提交 `7faefd8`）。实验分支 `spike/avalonia-demo`，未改 `main`、发布线、版本载体或 `../quota-tray-slint`。

## 1. 复跑结果

在 worktree 根（`../quota-tray-avalonia`）执行：

| 检查 | 命令 | 结果 |
|---|---|---|
| Avalonia 构建 | `dotnet build avalonia` | **0 warning / 0 error** |
| Core 单测 | `dotnet test avalonia/QuotaTray.Avalonia.Core.Tests` | **249 passed**, 0 failed, 0 skipped |
| App 单测 | `dotnet test avalonia/QuotaTray.Avalonia.Tests` | **46 passed**, 0 failed, 0 skipped |
| 可复现还原 | `dotnet restore <app|Core|Tests|Core.Tests> --locked-mode` | 四个项目全部通过 |
| S12 最终证据离线复验 | `verify_s12_visual.py --manifest .../manifests/final.json --out .shots/s5/s12-final-recheck.json --crops .shots/s5/s12-final-crops --expect pass` | **verdict=PASS**：数字 38/38、mcost 18/18、`%` 24/24、小字 102/102、标签 42/42、all-three 12/12、36 张标注图；exit 0 |
| S12 基线对照离线复验 | `verify_s12_visual.py --manifest .../manifests/baseline.json --out .shots/s5/s12-baseline-recheck.json --crops .shots/s5/s12-baseline-crops --expect fail` | **verdict=FAIL**（与 `--expect fail` 相符）：数字 0/14、标签 0/28；exit 0 |
| 范围边界 | `git diff --name-only a06147d..HEAD` | 除 S5 文档外，变更只在 `avalonia/**`、`spike/avalonia/**`、`.gitignore`；`main` 与 Tauri 产品文件未改 |
| 证据一致性 | 读取 `evidence/s3/resources.json`、`evidence/s4/publish-size.json`、`evidence/s12/final.json` 与各 JSON verdict | 与 `REPORT.md` S5 数字一致；S4 九个证据 JSON 的 verdict 为 PASS（`ime-manual.json` 明确标注 owner-confirmed/证据等级） |

> `.shots/s5/` 下的复验输出按仓库规则 gitignored，不提交；tracked 证据 `evidence/s12/final.json`、`baseline.json` 未被覆盖，S5 复跑后工作树仍只应有文档变更。S12 复验不启动应用、不联网。

## 2. 复验命令

```powershell
$env:PYTHONUTF8 = '1'
New-Item -ItemType Directory -Force -Path .shots/s5 | Out-Null
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/final.json --out .shots/s5/s12-final-recheck.json --crops .shots/s5/s12-final-crops --expect pass
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/baseline.json --out .shots/s5/s12-baseline-recheck.json --crops .shots/s5/s12-baseline-crops --expect fail
```

## 3. 环境

- Windows 11 家庭版 10.0.26300（64 位，中文）；主屏 2880×1800、工作区 2880×1692、225%；第二屏未参与本轮验收。
- .NET SDK 10.0.405；Avalonia 12.2.2；测试/构建为当前 worktree 的 Debug 配置。Release/发布体积数字沿用 S3/S4 的实测，不在 S5 重测（S5 未改运行时代码）。

## 4. 复核与文档

- **独立只读复核**：`s5-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，effort=max，加载 `code-review`，证伪导向；未修改任何文件）。
  - 首轮 **Request Changes**：1 High + 3 Medium + 5 Low + 1 Nit（High：Core 已有 C# raw parser 1,329 行/59 测试未接线，产品化计划误述后端现状；Medium：S3 MiB 与 S4 MB 混用、S3/S4 内存/启动口径、AOT 漏项）。
  - 全部 10 条已核对并修复；复审 **Approve**：全部 Closed，无新的阻塞性问题；唯一 Nit（fw 增量按显示值差 +1.74 MiB、按未舍入原始字节差约 1.745 MiB）已采纳并在 S4 单位说明中注明「按显示值计算」与原始字节数。
  - 逐条记录见 `spike/avalonia/REPORT.md` S5.8 与 `HANDOFF.md` §13.1。
- 交付文档：`REPORT.md`、`HANDOFF.md`、`PRODUCTIZATION.md`、本文件。
