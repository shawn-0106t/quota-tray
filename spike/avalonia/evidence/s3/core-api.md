# S3 Core 类库 API 与证据（QuotaTray.Avalonia.Core）

> 状态：完成（2026-01-01）。验收命令 `dotnet test avalonia/QuotaTray.Avalonia.Core.Tests` → **196 passed, 0 failed, 0 skipped**（1 s）。
> 写范围：`avalonia/QuotaTray.Avalonia.Core/**`、`avalonia/QuotaTray.Avalonia.Core.Tests/**`、本文件。未改主 app 的 `avalonia/QuotaTray.Avalonia.csproj`、未改现有视图、未 commit/push。

## 1. 交付物

| 路径 | 内容 |
|---|---|
| `avalonia/QuotaTray.Avalonia.Core/QuotaTray.Avalonia.Core.csproj` | `net10.0` classlib，nullable + implicit usings + `TreatWarningsAsErrors`，**零运行时第三方依赖**，`packages.lock.json` 已生成 |
| `avalonia/QuotaTray.Avalonia.Core/Formats.cs` | 格式化/阈值（`format.ts` 的 C# 版 + Kimi 百分比取整） |
| `avalonia/QuotaTray.Avalonia.Core/JsNumber.cs` | `internal`：按 IEEE-754 二进制精确实现 JS `toFixed`、`Math.round`（`Formats` 的地基） |
| `avalonia/QuotaTray.Avalonia.Core/IsoTime.cs`、`JsonRead.cs` | `internal`：RFC3339 / chrono 本地时间解析；Rust 风格 number/string → f64/i64 与饱和加法 |
| `avalonia/QuotaTray.Avalonia.Core/QuotaModels.cs`、`DeepseekModels.cs` | Kimi / DeepSeek 数据模型 + last-good 规则 |
| `avalonia/QuotaTray.Avalonia.Core/QuotaLayouts.cs` | Kimi 卡片布局（`src/view.ts::quotaLayout` 的 1:1 移植） |
| `avalonia/QuotaTray.Avalonia.Core/StatusTexts.cs` | 表头 stamp、余额/用量/模型/钱包文案映射（`src/main.ts` 的决策分支） |
| `avalonia/QuotaTray.Avalonia.Core/TrayTooltip.cs` | 真实 tray tooltip 三行 + 失败后缀 + 可选第四行 |
| `avalonia/QuotaTray.Avalonia.Core/KimiQuotaParser.cs` | 原始 Kimi `/coding/v1/usages` 回包 → `QuotaResult` |
| `avalonia/QuotaTray.Avalonia.Core/DeepSeekParser.cs` | 原始 DeepSeek balance / 月 usage / today range / 漂移检测 / 显示名派生 |
| `avalonia/QuotaTray.Avalonia.Core/ProbeJson.cs` | `--test-fetch` / `--test-deepseek` stdout JSON → 结果模型 |
| `avalonia/QuotaTray.Avalonia.Core/Probe/*.cs` | 探针：路径解析、进程执行（超时/取消/杀进程树）、结果分类、stderr 丢弃 |
| `avalonia/QuotaTray.Avalonia.Core.Tests/` | xUnit 2.9.3 + Microsoft.NET.Test.Sdk 17.11.1，9 个测试类共 196 个用例 |
| `spike/avalonia/evidence/s3/core-api.md` | 本文件 |

测试工程通过 csproj 的 `<Content Include="..\..\src-tauri\tests\fixtures\*.json">` 把仓库现有 8 个 inert fixtures 原样复制到输出目录 `Fixtures/` 读取（不复制进 `avalonia/` 源码树、不改 fixture）。真实探针 stdout 未落库；测试仅使用仓库 fixture 与测试内手写、脱敏的 JSON。

主 app 集成注意：`avalonia/QuotaTray.Avalonia.csproj` 已由 lead 加上 `Compile/AvaloniaResource/EmbeddedResource/None Remove="QuotaTray.Avalonia.Core/**;QuotaTray.Avalonia.Core.Tests/**"`，所以这两个嵌套目录不会再被主 app 的 SDK 默认 glob 扫进去（已用 `dotnet msbuild avalonia/QuotaTray.Avalonia.csproj -getItem:Compile` 复核：编译项里没有 Core/Tests 文件）。**集成时给主 app 加一条 ProjectReference 即可**：

```xml
<ItemGroup>
  <ProjectReference Include="QuotaTray.Avalonia.Core\QuotaTray.Avalonia.Core.csproj" />
</ItemGroup>
```

（`avalonia/QuotaTray.Avalonia.Core` 的 `bin/`、`obj/` 已被根 `.gitignore` 的 `bin/`、`obj/` 忽略。）

命名空间统一为 `QuotaTray.Avalonia.Core`（一个 `using` 即可）。所有类型纯托管、无 UI 线程亲和性、无可变静态状态；`async` 路径全部 `ConfigureAwait(false)`，可直接在后台任务/线程池调用 `await`。

## 2. 探针 stdout JSON 契约（已核实）

结构来自序列化源码（`src-tauri/src/quota.rs`、`deepseek/mod.rs`、`src/common.ts` 的镜像）并用本机已有 **debug exe** 在隔离环境中实跑核实（见 §2.3）。

### 2.1 `quota-tray.exe --test-fetch`

```json
{
  "windows": [
    { "kind": "five_hour", "percent": 31.0, "resetAt": "2026-12-25T18:11:15.173024+08:00" },
    { "kind": "weekly",    "percent": 20.0, "resetAt": null },
    { "kind": "monthly",   "percent": 12.0, "resetAt": "2026-12-31T23:59:59+08:00" }
  ],
  "extra": {
    "state": "Ready",            // "NotActivated" | "NoData" | "Ready"（Rust 枚举变体名，原样）
    "balanceCents": 1000,        // 或 null
    "monthlyEnabled": true,
    "monthlyUsedCents": 1200,    // 或 null
    "monthlyLimitCents": 10000   // 或 null
  },
  "fetchedAt": "2026-12-25T18:11:15.123456789+08:00",  // chrono DateTime<Local>：本地偏移，最多 9 位小数秒
  "error": null                                          // null 或错误码字符串，如 "no-token" / "token-expired" / "HttpRequestException" / "parse-error"
}
```

- `windows` 按规范顺序 `five_hour → weekly → monthly`，但**解析器不依赖顺序**；前端布局与 tooltip 自行按 kind 处理。
- `extra` 在失败结果（如 `no-token`）里为 `null`；成功结果始终是对象（默认 `NotActivated`）。
- 没有旧字段 `fiveHour` / `week`。
- `error` 是数据而不是探针失败：`no-token` 是“未配置”（`IsFailure == false`），其余非空值都是真实失败。

### 2.2 `quota-tray.exe --test-deepseek`

```json
{
  "balance": {                       // 或 null
    "isAvailable": true,
    "currency": "CNY",
    "total": 100.0, "granted": 50.0, "toppedUp": 50.0   // 单位：元（不是分）
  },
  "usage": {                         // 或 null
    "monthTokens": 2450000,
    "monthRequests": 4200,
    "monthCost": 3.0,
    "cacheHitRate": 66.66666666666667,   // 0–100，或 null
    "todayTokens": 27000,
    "todayCost": 0.43,
    "usageSuspect": false,
    "byModel": [                     // 后端 fetch 边界已过滤全零并取前 4（visible_models）；按原样渲染
      {
        "model": "deepseek-v4-pro",
        "displayName": "V4 Pro",     // 官方 /models 名 > 静态表 > 规则派生 > 原始 id，后端已解析
        "monthTokens": 1330000,
        "monthRequests": 1200,
        "monthCost": 2.5,
        "cacheHitRate": 80.0,        // 或 null
        "todayTokens": 17500,
        "todayCost": 0.35
      }
    ]
  },
  "balanceError": null,              // "no-api-key" | "key-invalid" | "rate-limited" | "server-error" | "http-N" | "network-error" | "parse-error" | ...
  "usageError": null,                // "no-user-token" | "token-expired" | "rate-limited" | "server-error" | "http-N" | "network-error" | "parse-error" | ...
  "fetchedAt": "2026-12-25T18:11:15+08:00"
}
```

- 两半独立失败：`balance`/`usage` 可以为 `null` 而另一半有值；`balanceError` / `usageError` 各自独立。
- 配置态：`no-api-key`（余额半边）、`no-user-token`（用量半边）不是 failure。其余（含 `token-expired`）是 failure。
- Rust 的 `#[serde(default)]` 意味着字段缺失是合法的；`ProbeJson` 对缺失的可选字段取默认值。

### 2.3 隔离环境实跑证据（不落库）

用本机主工作区已构建的 debug exe（`src-tauri/target/debug/quota-tray.exe`，不在本 worktree 内），在临时目录里隔离运行：`KIMI_CODE_HOME`、`QUOTA_TRAY_APP_DATA_DIR`、`APPDATA`、`LOCALAPPDATA` 全部指向临时目录，并移除 `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN`；未读写真实凭证、未落盘原始输出（下面的形状为无凭证状态，非敏感）。两次调用 exit code 均为 0：

- `--test-fetch` 输出：`{"windows": [], "extra": null, "fetchedAt": "2027-01-01T23:04:38.707726500+08:00", "error": "no-token"}`（`fetchedAt` 实际为本地偏移 + 9 位小数秒；`ProbeJson` 的 `IsoTime` 截断到 .NET tick 精度）。
- `--test-deepseek` 输出：`{"balance": null, "usage": null, "balanceError": "no-api-key", "usageError": "no-user-token", "fetchedAt": "2027-01-01T23:04:38.750344+08:00"}`。

顶层键名与 §2.1 / §2.2 完全一致。**未用真实登录凭证跑过“有数据”的探针**（避免把真实账号输出带入实验流程）；有数据形状由序列化源码 + `src/common.ts` DTO + 现有 fixtures 交叉验证，并由本库测试覆盖。

## 3. 公共 API 摘要

### 3.1 `Formats`（static，纯函数）

| 成员 | 行为 / 边界 |
|---|---|
| `LowBalanceYuan = 10.0`、`LowCacheHit = 60.0` | PLAN §5.2 阈值常量 |
| `FmtMoney(double yuan, string currency = "CNY")` | 元、永远两位小数；`currency == "USD"`（大小写敏感）用 `$`，其余 `¥`；负数符号在符号后（`¥-3.00`）；采用 JS `toFixed(2)` 的精确二进制舍入（非 .NET 默认银行家舍入）。`1.005 → ¥1.00`、`0.125 → ¥0.13`、`2.675 → ¥2.67`、`1.345 → ¥1.34`、`0.015 → ¥0.01` |
| `FmtYuan(long cents)` | Kimi 分 → `¥12.34`；负数符号在符号外 `-¥1.50`；`long.MinValue` 不溢出；两位小数恒有 |
| `FmtTokens(long tokens)` | `>= 999_950 → M`（两位，去尾零；`999_950 → 1M`、`999_949 → 999.9K`）；`>= 1_000 → K`（一位，去尾零；`100_000 → 100K`、`1_234_567 → 1.23M`）；其余原样整数 |
| `FmtPct(double?)` | 一位小数、去尾 `.0`；null → null（`80.55 → 80.5` 与 JS 一致） |
| `FmtHitRate(double?)` | `cache 80%` / `cache 80.5%` / null → `cache --` |
| `FmtCount(long)` | `3,097`（InvariantCulture `N0`） |
| `ClampPercent(double)` | `min(100, max(0, x))`（NaN → NaN，同 JS） |
| `PercentText(double)` | Kimi 卡片大数字 / tooltip 百分比：`String(Math.round(x))`，无 `%`（`31.6 → "32"`、`4.5 → "5"`、`-0.5 → "0"`） |
| `IsLowBalance(double total, bool isAvailable)` | `!isAvailable \|\| total < 10`（边界 10 不低；0 低；不可用一律红） |
| `IsLowCacheHit(double?)` | `rate != null && rate < 60`（60 不低；null/NaN 不红） |
| `FormatReset(DateTimeOffset at, DateTimeOffset now)` + `(DateTimeOffset?)` + `(string?, now)` | `Resets in 2d 18h` / `3h 33m` / `5m`；不足 1 分钟（含恰好 now）→ `Resets in 1m`；过去 → `Resets soon`；null/不可解析字符串 → `""` |
| `FmtUpdated(DateTimeOffset fetchedAt, DateTimeOffset now, TimeZoneInfo? tz = null)` + `(string?, now, tz)` | `Updated HH:MM`，本地日历日不同则 `Updated M/D HH:MM`；`tz` 默认 `TimeZoneInfo.Local`（可注入便于测试/跨时区）；坏输入 → `""` |

**关于舍入的上游细微差异（风险提示）**：`src/format.ts` 用 JS `toFixed`（精确二进制值、半值取较大候选），`tray.rs::money()` 用 `(amount * 100.0).round() / 100.0` 两步舍入；两者在 `0.015` 这类三位小数恰好落在半分附近的值上会差 1 分（JS 面板 `¥0.01`，Rust 两步法 `¥0.02`）。本库的 **tooltip 与面板共用 `Formats.FmtMoney`（JS 语义）**，保证“面板 ↔ tooltip”一致（任务要求 `fmtMoney` 参照 `src/format.ts`）；Tauri 旧 tray 在极端值上可能与 Tauri 面板不一致，属上游既有差异，本实验不复刻该差异。

### 3.2 数据模型（全部 `record` + `init`，可 `with` 拷贝）

- `enum QuotaWindowKind { FiveHour, Weekly, Monthly }`；`QuotaWindowKinds`：`WireName`（`five_hour`…）、`TryParseWireName`、`CardLabel`（`5-hour` / `Weekly` / `Monthly`）、`TooltipLabel`（`5h` / `week` / `month`）、`TooltipOrder`。
- `QuotaWindow { Kind, Percent, DateTimeOffset? ResetAt }`。
- `enum ExtraState { NotActivated, NoData, Ready }`；`ExtraInfo { State, BalanceCents?, MonthlyEnabled, MonthlyUsedCents?, MonthlyLimitCents? }`。
- `QuotaResult { IReadOnlyList<QuotaWindow> Windows, ExtraInfo? Extra, DateTimeOffset FetchedAt, string? Error }`：
  - `static Failure(string error, DateTimeOffset? fetchedAt = null)`；
  - `bool IsFailure`：`Error != null && Error != "no-token"`；
  - `FillMissingFrom(QuotaResult? last)`：仅真实失败时整体复制 `last` 的 `Windows/Extra/FetchedAt` 并保留自己的 `Error`；成功与 `no-token` 不合并；`last == null` 原样返回。
- `BalanceInfo { IsAvailable, Currency = "CNY", Total, Granted, ToppedUp }`。
- `ModelUsage { Model, DisplayName, MonthTokens, MonthRequests, MonthCost, CacheHitRate?, TodayTokens, TodayCost }`。
- `UsageInfo { MonthTokens, MonthRequests, MonthCost, CacheHitRate?, TodayTokens, TodayCost, UsageSuspect, IReadOnlyList<ModelUsage> ByModel }`：
  - `VisibleModels()`：过滤全零占位（token/request/cost/today 任一 > 0 才保留）、按 `MonthCost` 降序（稳定）、取前 4。探测 JSON 的 `byModel` 已被后端过滤，UI 直接画 `ByModel`；此方法供原始解析/缓存路径使用。
- `readonly record struct Refilled(bool Balance, bool Usage)`。
- `DeepseekResult { Balance, Usage, BalanceError, UsageError, FetchedAt }`：
  - `static Failure(string error, ...)`：两半同为失败码（用于 probe 级失败）；
  - `HasError`：任一半错误非空；
  - `IsFailure`：`BalanceError != null && != "no-api-key"` 或 `UsageError != null && != "no-user-token"`；
  - `(DeepseekResult Result, Refilled Refilled) FillMissingFrom(DeepseekResult? last)`：仅真实失败时执行（配置态/成功原样返回）；配置态半边不回填；两半都无新数据时保留 `last.FetchedAt`；返回哪半被回填，供缓存规则使用（`refilled.Usage == false` 才可写缓存）。不可变，原对象不变。

### 3.3 `QuotaLayouts`（`src/view.ts::quotaLayout` 的 1:1 移植）

- `QuotaLayouts.Build(IEnumerable<QuotaWindow>? windows)` → `QuotaLayout { IReadOnlyList<IReadOnlyList<QuotaCard>> Rows, bool Placeholder, bool HasSecondaryRow }`；`QuotaCard(Kind, Label)`。
- 规则：无窗口 → `Rows=[]`、`Placeholder=true`；有 Monthly → 顶行 `[FiveHour?, Monthly]`，Weekly 存在时作为第二行整行副卡；无 Monthly → 单行 `[Weekly?, FiveHour?]`（Weekly 在左，旧版式）；缺席 kind 不占位；重复 kind 去重；输入顺序无关；`Rows[1..]` 即副卡（行索引 > 0）。标签由 `QuotaWindowKinds.CardLabel` 给出。

### 3.4 `StatusTexts`、`HeaderStamp`、`TrayTooltip`

- `readonly record struct HeaderStamp(string Text, bool IsFailure)`（`IsFailure` 对应 UI 的红色/`bad`）。
- `StatusTexts.KimiHeader(QuotaResult? quota, DateTimeOffset now)`（另有无 `now` 重载）：
  - `null` → `("", false)`；`error == "no-token"` → `("Not configured", false)`；其它非空 error → `("Fetch failed", true)`；否则 `("Updated …", false)`。
- `StatusTexts.DeepSeekHeader(DeepseekResult? deepseek, DateTimeOffset now)`：
  - 任一半错误不是 `null / no-api-key / no-user-token` → `("Fetch failed", true)`（真故障优先）；
  - 恰好 `balanceError == "no-api-key" && usageError == "no-user-token"` → `("Not configured", false)`；
  - 其余（至少一半实时/已配置）→ `("Updated …", false)`；`null` → `("", false)`。
- `StatusTexts.IsConfiguredError(string?)`（null / no-api-key / no-user-token）、`BalanceStatus(string?)`（`""` / Not configured / Key invalid / Rate limited / Fetch failed）、`BalanceErrorIsFailure(string?)`（`no-api-key` / `no-user-token` / `no-token` 与 null 不算失败）、`BalanceLineStatus(DeepseekResult?)`（Available / Insufficient balance / 错误文案；last-good 余额 + 错误时显示错误文案）、`BalanceLineIsBad`、`BalanceLineDetail`（`Granted ¥50.00 · Topped up ¥50.00`；无余额 + no-api-key → `API key not set`；否则 `""`）。
- `UsageHint(string?)`：`""` / `Usage token not configured` / `Usage token expired — sign in again to sync` / `Usage was rate limited — retrying in 30s` / `Usage fetch failed — retrying in 30s`。
- `ExtraBalance(ExtraInfo?)`：`--` / `¥12.00` / `No data` / `Not activated`；`ExtraMonthlyText(ExtraInfo?)`（`Used ¥12.00 this month / ¥100.00 limit`，需 enabled 且 limit > 0 且 used 非空，否则 null）；`ExtraMonthlyPercent(ExtraInfo?)`（夹取后的百分比，隐藏时 null）。
- `ModelName(ModelUsage)`（displayName 为空回退 model）、`ModelTokensMeta(ModelUsage)`（`1.33M tok · cache 80%`）、`ModelToday(ModelUsage, currency)`、`SummaryText(UsageInfo, currency)`（`This month ¥3.00 · 2.45M tok`）、`SummaryTodayText`。
- 常量：`NotConfigured`、`FetchFailed`、`ApiKeyNotSet`、`UsageDriftHint`（`Usage may be incomplete — the response format may have changed. Check for updates in Settings.`）、`NoUsageData`（`No usage data this month`）。
- `TrayTooltip.Compose(QuotaResult? kimi, DeepseekResult? deepseek, string? updateVersion = null)`：
  - 三行 `Quota Tray` / `Kimi …` / `DeepSeek …`；Kimi 行只拼实际存在的窗口（固定顺序 `5h → week → month`），全空 `Kimi --`，`IsFailure` 追加 ` (fetch failed)`；DeepSeek 行只放余额（`Formats.FmtMoney`，USD → `$`），无余额 `DeepSeek --`，`IsFailure` 追加后缀；
  - `updateVersion != null` 时第四行 `Update <version> available`；调用方仅在“已知更新且 latest 非空”时传参（`TrayTooltip.UpdateLine(bool updateAvailable, string? latestVersion)` 可直接用；失败检查不产生该行）。
  - 另有 `ComposeLines(kimiLine, deepseekLine, updateVersion?)`、`KimiLine(QuotaResult?)`、`DeepSeekLine(DeepseekResult?)`。

### 3.5 解析器

- **`ProbeJson`**（探针 stdout）：
  - `TryParseQuota(string?, out QuotaResult?)` / `ParseQuota(string)`（失败抛 `FormatException`，消息不含负载内容）；
  - `TryParseDeepSeek(string?, out DeepseekResult?)` / `ParseDeepSeek(string)`。
  - 结构严格（非对象、缺/坏 `fetchedAt`、`windows` 非数组、未知 kind、`percent` 非有限数、字段类型错误、尾随垃圾 → 解析失败 → 探针 `InvalidJson`）；缺失的可选字段取默认值；`fetchedAt` 支持 0–9 位小数秒与本地偏移；`error` 字段的非空字符串是合法的 provider 错误。
- **`KimiQuotaParser`**（原始 `/usages` 响应，`quota.rs::quota_from_root` 的移植）：
  - `Parse(string json, DateTimeOffset? fetchedAt = null)`：坏 JSON → 错误码 `JsonException` 的结果；合法 JSON 但形状不可识别 → `parse-error`；不抛异常。
  - `Parse(JsonElement root, ...)`。
  - 覆盖 managed 模式（`usages.limit_5h` / `limit_month_total` 触发；`limit_7d` 可选；`limit_month_code` 永不作为卡片；比例须为有限 0..=1，否则整包 `parse-error`；`limit_5h` 缺项时只回退到带合法 5h 描述符的 `limits[]`；`reset_time` 缺失/坏只丢倒计时）、legacy 模式（`limits[]` 位置/描述符规则、`UNIT_*`/`TIME_UNIT_*` 300 分钟或 18,000 秒、`usages.limit_7d.used_ratio → usage.used/limit → limit - remaining`、显式出现的坏 `usages.limit_7d` 整包失败、`usage` 与 `usages` 可识别性规则）、Extra 钱包（`booster_wallet` 优先且遮蔽 `boosterWallet`；snake 新键无门控 fail-closed；`isEnabled` 布尔真 / `status` 不区分大小写 `STATUS_ACTIVE`；`amountLeft` 1e-8 元 → 分 `(raw + 500000) / 1000000`；`monthlyChargeLimitEnabled` 门控与 `priceInCents`）。
- **`DeepSeekParser`**（原始 DeepSeek 文档，`deepseek/parse.rs` 的移植）：
  - `TryParseBalance(string, out BalanceInfo?)` / `ParseBalance(string)`：无 `is_available` 且无 `balance_infos` → 拒绝（200 错误信封不当 ¥0.00）；取 `balance_infos[0]`；数字/字符串金额兼容。
  - `TryParseUsage(string amountJson, string costJson, out UsageInfo?)` / `ParseUsage(...)`：要求两份文档都带 `data.biz_data`（对象或数组）且不是 range 文档；`total[]` 按模型聚合；`REQUEST` 不计 token/金额；`PROMPT_CACHE_HIT/MISS_TOKEN` 计命中率（行内 hit/miss、总命中率按求和后相除）；其它未知 token 类型计入 token，未知模型保留（缺失 model → `unknown`；`days[]` 一律忽略）；token `round_ties_even` + 负数夹 0 + i64 饱和；金额按 1e-8 元量子归整后再汇总；坏/负数金额夹 0；模型显示名走 `BaseDisplayName`。
  - `TryParseToday(string amountJson, string costJson, out TodayUsage?)` / `ParseToday(...)`：逐文档形状守卫（amount 桶需 `usage` 对象、cost 桶需 `cost` 键；空 `series` / 空 `buckets` 数组合法；改名/另一个接口的键判不匹配）；按模型合并多 API Key / 多小时桶；`REQUEST` 不计 token；每模型金额同样按量子归整。
  - `ApplyToday(UsageInfo usage, TodayUsage today)`：把 today 折进月结果（today 独有模型新增一行；月字段不动；today 合计为各行归整后之和）；返回新对象。
  - `UsageLooksUnparsed(string amountJson, string costJson, UsageInfo usage)`：月合计全 0 但原始月 body（跳过 `days[]`）仍含正的非 REQUEST 数值 → true；占位全零 / 仅 REQUEST → false；只读月 body。
  - `BaseDisplayName(string model)`：静态显示名表（`deepseek-v4-pro→V4 Pro`、`deepseek-v4-flash→V4 Flash`、`deepseek-chat→Chat`、`deepseek-reasoner→Reasoner`）→ 规则派生（去 `deepseek-` 前缀、去 `-0` / `-YYYYMMDD` / `-YYYY-MM-DD` 后缀、首字母大写、连字符转空格）→ 原始 id；含空格的聚合行与外部 id 原样；**从不丢弃或过滤模型**。
- 辅助公开类型：`ModelToday { Model, Tokens, Cost }`、`TodayUsage { IReadOnlyList<ModelToday> ByModel }`。

### 3.6 探针（Probe）

| 类型 | 成员 / 语义 |
|---|---|
| `ProbeKind { DeepSeek, Kimi }` | `ProbeKinds.Argument(kind)` → `--test-deepseek` / `--test-fetch`；`ProbeKinds.DefaultTimeout(kind)` → DeepSeek **120 s** / Kimi **30 s** |
| `ProbeStatus` | `Success, NotConfigured, ExecutableNotFound, StartFailed, TimedOut, Canceled, NonZeroExit, InvalidJson` |
| `ProbeLocator` | `EnvironmentVariable = "QUOTA_TRAY_PROBE_EXE"`；`Resolve(string? explicitPath = null, Func<string,string?>? getEnvironmentVariable = null)`：显式非空白优先，否则环境变量，空白视为未设置；两端 trim；不做 shell/`%VAR%` 展开 |
| `ProbeOptions` | `ExecutablePath?`（显式覆盖）、`Timeout?`（统一覆盖；null 或 `<= 0` 回落按 provider 默认） |
| `ProbeInvocation` | `ExecutablePath`（required）、`Arguments`、`Timeout` |
| `ProbeProcessResult` | `Started=true, ExitCode?, Stdout="", TimedOut, Canceled, HadStderr, StartError?`；**没有 stderr 文本字段**；`StartError` 仅为短类别（`file-not-found` / `access-denied` / `invalid-image` / `start-failed` / `invalid-path`） |
| `ProbeOutcome<T>` | `Status, Value?, ExitCode?, HadStderr, IsSuccess, FailureCode?`（`FailureCode` 为 `probe-*` 或 null） |
| `ProbeFailures` | 常量 `probe-not-configured` / `probe-not-found` / `probe-start-failed` / `probe-timeout` / `probe-canceled` / `probe-exit-error` / `probe-invalid-json` / `probe-failed`；`FailureCode(ProbeStatus)` |
| `ErrorCodes` | 后端错误码常量：`no-token` / `token-expired` / `no-api-key` / `no-user-token` / `key-invalid` / `rate-limited` / `server-error` / `network-error` / `parse-error` / `HttpRequestException` / `TaskCanceledException` / `JsonException`；`Http(int)` → `http-N` |
| `IProbeRunner` | `Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken ct = default)`；测试/自定义注入点 |
| `ProcessProbeRunner` | 默认实现：`ProcessStartInfo` + `ArgumentList`（无 shell）、stdout/stderr 重定向并并发排空、`CreateNoWindow`、UTF-8、`CancelAfter(timeout)`、超时/取消时 `Kill(entireProcessTree: true)` 并等待退出（宽限 2 s，遇异常吞掉）；正常退出后最多等待 5 s 排空 stdout；stdout 用 UTF-8 解码；超时/取消时**不解析部分 stdout**；stderr 只用来计算 `HadStderr`，内容不保存、不写日志 |
| `ProbeClient` | 构造 `(IProbeRunner runner, ProbeOptions? options = null, Func<string,string?>? getEnvironmentVariable = null)`；`ResolveExecutablePath()`；`FetchKimiAsync(ct) → Task<ProbeOutcome<QuotaResult>>`、`FetchDeepSeekAsync(ct) → Task<ProbeOutcome<DeepseekResult>>`；便捷领域结果 `FetchKimiResultAsync(ct) → Task<QuotaResult>`、`FetchDeepSeekResultAsync(ct) → Task<DeepseekResult>`（失败时错误码为 `probe-*`） |

分类规则（`ProbeClient.Classify`，测试直接覆盖）：
1. 路径未配置 → `NotConfigured`；路径不存在 → `ExecutableNotFound`（都不启动进程）。
2. 启动失败（`Started=false`）：`file-not-found` → `ExecutableNotFound`，`canceled` → `Canceled`，其余 → `StartFailed`。
3. `TimedOut` → `TimedOut`；`Canceled` 或调用方 token 已取消 → `Canceled`。
4. 非零 exit code → `NonZeroExit`（不解析 stdout）。
5. exit 0 但 stdout 不是合法 JSON / 形状不符 → `InvalidJson`。
6. exit 0 + 合法形状 → `Success`（即使 JSON 内带 `error: "no-token"` 或 `balanceError: "no-api-key"` 等 provider 错误）。
7. runner 抛异常：`OperationCanceledException` → 调用方 token 已取消则 `Canceled` 否则 `TimedOut`；其余异常 → `StartFailed`。

所有失败分类映射成 `probe-*` 错误码后，都是 `QuotaResult.IsFailure == true` / `DeepseekResult.IsFailure == true`（不是配置态）：表头 `Fetch failed`、tooltip 追加 ` (fetch failed)`，`FillMissingFrom` 保留 last-good。

安全约束：固定参数只有 `--test-fetch` 或 `--test-deepseek`（**永不传 `--verbose`**）；stdout 是唯一解析通道；stderr 文本不进入任何结果/日志/异常消息；`ProbeJson`/`DeepSeekParser`/`KimiQuotaParser` 的异常消息是固定短句，不含负载内容；不读取凭证文件、不持有/打印任何 token（凭证由现有 `QuotaTray.exe` 自己处理）。

## 4. 给 lead 的集成示例（S3 ViewModel）

```csharp
using QuotaTray.Avalonia.Core;

// 纯托管；构造一次复用即可。默认读 QUOTA_TRAY_PROBE_EXE；显式路径优先。
var probes = new ProbeClient(
    new ProcessProbeRunner(),
    new ProbeOptions
    {
        ExecutablePath = explicitDevPathOrNull,          // 例如 dev 配置覆盖；null → 读环境变量
        // Timeout = TimeSpan.FromSeconds(45),            // 可选：统一覆盖 30s/120s 默认值
    });

QuotaResult? lastKimi = null;          // 当前显示/可回放的快照（含上次失败叠加的状态）
DeepseekResult? lastDeepSeek = null;

// —— 在后台任务里调用（async 按钮/定时器/启动任务均可）；完成后按现有方式 marshal 到 UI 线程赋值 ——
async Task RefreshKimiAsync(CancellationToken ct)
{
    ProbeOutcome<QuotaResult> outcome = await probes.FetchKimiAsync(ct).ConfigureAwait(false);
    if (outcome.Status == ProbeStatus.Canceled) return;                 // 例如窗口关闭

    QuotaResult fresh = outcome.IsSuccess
        ? outcome.Value!
        : QuotaResult.Failure(outcome.FailureCode ?? ProbeFailures.Failed);   // probe-timeout / probe-invalid-json / …
    QuotaResult shown = fresh.IsFailure ? fresh.FillMissingFrom(lastKimi) : fresh;
    lastKimi = shown;                                                   // 与 polling.rs 相同：存合并后的结果

    // 下面是纯数据计算，可在同一后台线程完成后再一次性更新 VM：
    HeaderStamp header = StatusTexts.KimiHeader(shown, DateTimeOffset.Now); // header.Text；header.IsFailure 决定红色
    QuotaLayout layout = QuotaLayouts.Build(shown.Windows);                 // layout.Rows / Placeholder / HasSecondaryRow
    string extraBalance = StatusTexts.ExtraBalance(shown.Extra);           // "Not activated" / "No data" / "¥x.xx"
    string? extraMonthly = StatusTexts.ExtraMonthlyText(shown.Extra);      // null → 隐藏月度行
    double? extraMonthlyPct = StatusTexts.ExtraMonthlyPercent(shown.Extra); // 绑定进度条（0–100）
    string tooltip = TrayTooltip.Compose(lastKimi, lastDeepSeek, updateVersionOrNull); // null = 无第四行
    // 逐卡：label = card.Label；num = Formats.PercentText(w.Percent)（单位 % 单独放）；fill = Formats.ClampPercent(w.Percent)；
    // reset = Formats.FormatReset(w.ResetAt, DateTimeOffset.Now)（null → ""）；无窗口时 Placeholder → 一个 "--"。
}

async Task RefreshDeepSeekAsync(CancellationToken ct)
{
    ProbeOutcome<DeepseekResult> outcome = await probes.FetchDeepSeekAsync(ct).ConfigureAwait(false);
    if (outcome.Status == ProbeStatus.Canceled) return;

    DeepseekResult fresh = outcome.IsSuccess
        ? outcome.Value!
        : DeepseekResult.Failure(outcome.FailureCode ?? ProbeFailures.Failed); // 两半同为 probe-*（真实失败）
    // 只有真实失败才回填 last-good；配置态/成功原样（FillMissingFrom 内部也做了同样的守卫）。
    (DeepseekResult shown, Refilled refilled) = fresh.FillMissingFrom(lastDeepSeek);
    lastDeepSeek = shown;                                               // 存合并后的结果

    // 若 ViewModel 还要写缓存（PLAN §5.2）：仅当 !refilled.Usage 且有任一半数据时才写 shown；
    // 被回填的 usage 带着旧的 today，不能盖上新时间戳。
    if (!refilled.Usage && (shown.Balance is not null || shown.Usage is not null))
    {
        // SaveCache(shown);  // 本库不负责文件缓存
    }

    string currency = shown.Balance?.Currency ?? previousCurrency ?? "CNY"; // UsageInfo 自身不带币种，沿用 main.ts 的 lastCurrency
    HeaderStamp header = StatusTexts.DeepSeekHeader(shown, DateTimeOffset.Now);
    string balanceStatus = StatusTexts.BalanceLineStatus(shown);
    bool balanceBad = StatusTexts.BalanceLineIsBad(shown);
    string balanceDetail = StatusTexts.BalanceLineDetail(shown);
    string tooltip = TrayTooltip.Compose(lastKimi, lastDeepSeek, updateVersionOrNull);

    if (shown.UsageError is { } usageError)
    {
        string hint = StatusTexts.UsageHint(usageError);               // 整块用量换成这一行（错误优先于 last-good 月数据）
    }
    else if (shown.Usage is { } usage)
    {
        bool suspect = usage.UsageSuspect;                             // true → 显示 StatusTexts.UsageDriftHint，隐藏空列表
        // 行：StatusTexts.ModelName(m)；行右：Formats.FmtMoney(m.MonthCost, currency)；
        // 份额条：Formats.ClampPercent(maxTokens <= 0 ? 0 : m.MonthTokens * 100.0 / maxTokens)（token 份额，不是金额份额）；
        // meta：StatusTexts.ModelTokensMeta(m)；today：StatusTexts.ModelToday(m, currency)；
        // 缓存命中低：Formats.IsLowCacheHit(m.CacheHitRate)；余额低：Formats.IsLowBalance(b.Total, b.IsAvailable)。
        // 合计：StatusTexts.SummaryText(usage, currency) / StatusTexts.SummaryTodayText(usage, currency)。
        // usage.ByModel 已由后端过滤，直接渲染，不要二次过滤。
    }
}

// 更新提示（可选第四行）：仅当“已知更新且版本非空”时传版本号，否则传 null：
// string? updateVersionOrNull = (appUpdate.UpdateAvailable && appUpdate.Latest is { } v) ? v : null;
```

失败到 UI 的映射速查（Core 已封装）：

| 情形 | `shown.Error` / 错误字段 | `StatusTexts.*Header` | tooltip |
|---|---|---|---|
| Kimi 正常 | null | `Updated HH:MM`（跨天 `M/D HH:MM`）中性 | `Kimi 5h x% · month y%` |
| Kimi 未配置 | `no-token`（不算 failure） | `Not configured` 中性 | `Kimi --`（无后缀） |
| Kimi token 过期 / HTTP / parse / 探针失败 | 非空且非 no-token；last-good 保留在 `shown` | `Fetch failed` 红 | 旧窗口 + ` (fetch failed)` |
| DeepSeek 两半均配置缺失 | `no-api-key` + `no-user-token` | `Not configured` 中性 | `DeepSeek --`（无后缀） |
| DeepSeek 一半配置缺失、另一半天活 | 各自错误 | `Updated …` 中性；区块各自带 hint | 有余额则 `DeepSeek ¥…` |
| DeepSeek 任一真实失败（含 `token-expired`、`probe-*`） | 非空；未配置半边不会回填 | `Fetch failed` 红 | 余额（若有）或 `--` + ` (fetch failed)` |

> 注意：`DeepseekResult.FillMissingFrom` 与 Rust `polling.rs` 的有效语义一致——**只对 `IsFailure` 的结果做合并**；`no-api-key`/`no-user-token` 配置态和成功结果原样返回。`QuotaResult.FillMissingFrom` 内部同样只在 `IsFailure` 时合并。
> UI 线程：Core 不引用 Avalonia，也不捕获 `SynchronizationContext`；`await probes.FetchKimiAsync(ct)` 可在 UI 线程直接 await，也可放进后台任务；更新绑定属性前按应用现有方式切回 UI 线程。

## 5. 测试覆盖与边界（196 个用例）

`dotnet test avalonia/QuotaTray.Avalonia.Core.Tests`（worktree 根执行）：

| 测试类 | 用例数 | 覆盖要点 |
|---|---:|---|
| `FormatsTests` | 16 | `FmtTokens` 999,949 / 999,950 / 1M 边界与 K/M 去尾零；`FmtMoney` 两位小数、USD、`1.005→¥1.00`、`0.125→¥0.13`、`2.675→¥2.67`、`1.345→¥1.34`、`0.015→¥0.01`、负数 `¥-3.00`；`FmtYuan` 分/负数/long.MinValue；`FmtHitRate`（含 80.55→80.5 与 59.95→60% 的 JS 舍入）；`FmtPct`；`FmtCount`；`ClampPercent`（含 NaN）；`PercentText`（Math.round 半值方向、0.49999999999999994）；阈值 `<10`/`<60` 及边界 10/60 非低、不可用余额一律低、NaN 不高亮；`FormatReset`（2d18h / 3h33m / 5m / 亚分钟→1m / now→1m / 过去→Resets soon / 字符串 / null / 非法）；`FmtUpdated`（同日/跨天/前月/跨年、UTC 字段陷阱、+08 自定义时区、UTC 时区、默认 Local、非法字符串） |
| `QuotaLayoutTests` | 8 | 无窗口 placeholder；managed 5h+Monthly；legacy Weekly+5h；三窗口 → 顶行 `[5h, Monthly]` + 副卡 `[Weekly]`；Monthly+Weekly（无 5h）；单窗口不占空列；重复 kind 去重与输入顺序无关；`HasSecondaryRow`；标签与 wire 名/解析失败 |
| `TrayTooltipTests` | 10 | 第四行更新（仅 known latest）；三行组装；Kimi 只列实际窗口、固定 `5h→week→month`、`Kimi --`、`no-token` 无后缀、真实失败/过期带后缀、百分比取整、重复 kind 取首个；DeepSeek 两位小数/USD/`0.125→¥0.13`、配置态无后缀、真实失败（含只有 usageError、probe 失败）后缀；last-good 余额 + 失败两行互不覆盖 |
| `ResultSemanticsTests` | 15 | DeepSeek：总失败回填两半并保留旧时间戳；部分成功仅回填缺的半边且保留自己时间戳；fresh usage + 缺余额；unconfigured 半边不回填；配置态不与 last-good 合并；成功不合并；无 last 为 no-op；`IsFailure` 各错误码组合（含“错配”配置码算 failure）；Kimi：`no-token` 非失败、其余为失败；失败整体复制 Windows/Extra/FetchedAt 并保留 error；成功不借旧列表、之后失败只回放最近 good（无 stale Weekly）；no-token 不合并；token-expired 回放 + 表头/tooltip 联动；无 last 为 no-op |
| `StatusTextsTests` | 14 | Kimi/DeepSeek 表头状态机（未配置中性、真故障优先、仅一半实时保持 Updated、跨天/非法）；余额文案表、失败判定表（no-token 不算余额失败）、余额块三行（Available / Insufficient / 错误覆盖 stale / 无余额 hint）、Granted/Topped up 文案；usage hints；模型/汇总文案；Extra 三态、月度文案与百分比的条件与夹取；常量文本 |
| `DeepSeekParserTests` | 28 | 8 个真实 fixtures：balance_ok；amount_ok+cost_ok（两模型 token/请求/成本/命中率、总量、today 0）；amount_sparse+cost_ok（缺 usage 无命中率、无 type 条目仍计 token 42）；today range（多 Key 多小时聚合 pro 17,500/0.35、flash 9,500/0.08、空桶行）；apply_today（最近 good 行/汇总/月不动/不二次筛选/不变性）；仅 today 出现的新模型获得行；形状守卫（缺/改名 biz_data、range 文档进月接口、月文档进 range、amount/cost 互换、renamed/missing buckets、空 series/空 buckets 数组合法、错误信封）；零值/REQUEST/占位不入金额与 token；REQUEST 不计 token/金额；未知 token 类型计 token/金额、未知模型保留；模型缺失→`unknown`；1e-8 元量子归整（24.27987071+0.00000001→24.27987072，总量等于各行之和）；ties-to-even 2.5→2/3.5→4；负数 token/成本/今日量夹 0；NaN/1e999 hostile；饱和计数命中率仍有限且 0–100；object/array 容器互换；显示名静态/派生/外部/聚合/退化；`VisibleModels` 过滤/排序/截断 4/稳定顺序/today-only/requests-only；漂移检测（正反例、改名载体仍可见、days 跳过、非零不报、坏 JSON 不报）；Parse 异常消息不回显负载 |
| `KimiQuotaParserTests` | 31 | `kimi_usages_managed_mixed.json` live 形状（仅 5h+Monthly、31/12、limit_month_code 93% 不成卡、Extra Ready/1000 分/月 1200 分/10000 分、Weekly 不复活）；纯 managed 字符串比例与 Extra 默认；三窗口乱序输入规范输出；`limit_month_code` 不冒充月度；坏 managed 比例全失败（10 个坏值 × 3 键、坏 entry 形状、windows 为空/extra 为空/IsFailure）；边界 0 与 1；reset_time 缺失/坏字符串/数字只丢倒计时 + 合法 Z 时间；宽松时间格式（空格分隔/无冒号偏移/无偏移/小数/nanosecond 截断/非法日期）；managed 忽略 legacy 覆盖与旧 resetTime；managed 5h 仅回退带描述符项（无名 limits[0] 不用；跳过不可用描述符）；描述符两种单位拼写（300 分钟/18,000 秒/无 timeUnit）与 7 种未知单位；legacy 5h+Weekly（5%/25% + resetAt）；Week 权威顺序 ratio→used/limit→limit-remaining、`used:null` 回落、仅 ratio 也成卡（无 resetAt）、空 usage 时 ratio 仍成卡；显式出现的坏 legacy `usages.limit_7d` 整包失败（10 坏值+3 坏 entry）与合法 ratio 胜出；legacy limits[0] 位置规则、命名描述符优先、字符串 duration、5h 描述符 detail 不可用不借 limits[0]（全命名/混合）、重定义窗口集不出 5h、`window:{}` 不算描述符、空 detail；numberless usage 不出周卡；hostile `1e999` 不出非有限数；`{"unexpected":true}`/错类型 limits/12 种不可用 body → parse-error；空 `limits:[]` 合法空成功；钱包独撑识别；旧 usage-only 周卡；坏 JSON→`JsonException`、非对象 root→`parse-error`；Extra：snake 活钱包 15 分、camel 无门控 Ready、paused/disabled/gateless/null gate not activated、snake null 遮蔽 camel、大小写 status、isEnabled 优先、无钱包 NotActivated、无 amountLeft/1e300/NaN→NoData、decimal string 四舍五入、`monthlyChargeLimitEnabled` 门控与 priceInCents；`JsonRead.TryI64` 12/12.0/12.4/"12.0"/"12.6"/NaN/null/1e300/-1e300/1e18；`SatAdd` 与 `TryRoundToI64` 饱和/半值远离零 |
| `ProbeJsonTests` | 48 | Kimi probe JSON 全字段（含 9 位小数 fetchedAt→ticks 截断、resetAt、Extra、布局/tooltip 联动）；no-token 配置态；带 last-good 窗口/钱包的失败载荷；最小文档与坏 resetAt 容错；未知 Extra state 回落；20 种坏形状（空/非 JSON/数组/缺 windows/坏 fetchedAt/未知 kind/缺 percent/字符串 percent/1e999 溢出/非对象窗口/坏 extra/坏 error/尾随垃圾）；异常消息不泄露负载；DeepSeek 全字段与两模型；未配置两半中性；token-expired 部分失败（表头红/tooltip 后缀/余额仍 Available/usage hint）；usage-only 与 balance-only；未知模型保留与默认字段/`VisibleModels`；usageSuspect；19 种坏形状（含错类型、byModel 形状、字符串数字、fractional i64 容错在单独用例验证）；fractional i64 半值远离零 |
| `ProbeTests` | 26 | 显式路径覆盖 env、`--test-fetch`/`--test-deepseek` 参数精确、默认 30s/120s、显式 Timeout 覆盖、<=0 回落、空白回落、trim、`ProbeLocator` 各分支；未配置/空白 → NotConfigured 不启动；不存在路径 → ExecutableNotFound 不启动 + 领域失败映射（表头红、错误码 `probe-not-found`）；非零退出不解析 stdout（exit 3/2/7）；BAD JSON/错形状 → InvalidJson（Kimi 7 种、DeepSeek 2 种）；TimedOut/Canceled 分类与错误码、预取消短路；runner 抛 `OperationCanceledException`/其它异常归一化；Started=false 分类（file-not-found/access-denied/canceled）、Started 但无 exit code → StartFailed；HadStderr 仅布尔且类型无 stderr 文本属性；领域结果助手 + last-good 回放（Kimi/DeepSeek 表头/tooltip）；**真实进程**（`ProcessProbeRunner` 经 `cmd.exe /d /c` 或 `/bin/sh` 运行无害脚本）：成功（Kimi 与 DeepSeek 两次调用）、非零（7）、坏 JSON、stderr 隔离（内容不出现在结果/序列化输出，仅 `HadStderr=true`）、超时 700ms 杀进程树（`ping`/`sleep 30`，实测 < 10 s 且分类 TimedOut）、调用方取消 250ms（分类 Canceled）、空路径/不存在路径/预取消 token 的 runner 直接行为；另有计数与工作目录无依赖 |

测试未覆盖（有意/范围外）：
- 真实登录凭证下的探针输出（不把真实账号数据带进实验；形状由源码 + fixtures + 无凭证实跑三方核对）；
- 网络请求本身（本库不联网，只解析现有 exe 的 stdout 与原始报文 text）；
- 凭证文件读取/DPAPI、缓存文件读写、轮询调度、WebView2 登录（属其它 S3/后续任务）；
- 单文件/AOT、UI 绑定与渲染（lead 的 ViewModel/XAML 范围）。

## 6. 与 src 的偏差 / 风险 / 注意点

1. **JS 舍入的精确实现**：`Formats.FmtMoney`/`FmtTokens`/`FmtHitRate`/`FmtPct` 使用 `BigInteger` 按 IEEE-754 精确值做 `toFixed`（半值取较大候选），不是 .NET `Math.Round` 默认的 ties-to-even；实测与 Node 输出一致。`0.015` 等值上 Tauri tray 的两步法会差 1 分（见 §3.1），Core 的 tooltip 与面板统一为 JS 语义，不复刻旧 tray 的偏差。
2. **探针默认超时是 Core 新增策略**：Kimi 30 s（其 HTTP 客户端 10 s 超时）、DeepSeek 120 s（PLAN §5.3 称最坏 ~90 s）。`ProbeOptions.Timeout` 可覆盖；超时/取消会杀整棵进程树。真实 exe 若升级后需要更久，调 `Timeout` 或 `ProbeKinds.DefaultTimeout` 即可（后者不在实验范围改）。
3. **`probe-*` 错误码是新增的探针层码**（后端没有）：它们一律按真实失败处理；`probe-canceled` 也映射为 failure 码，ViewModel 若把用户取消视作“无需更新 UI”可在调用层对 `ProbeStatus.Canceled` 提前返回（示例即如此）。
4. **无凭证/无数据/失败状态**：`ProbeJson` 把合法 JSON 里的 provider 错误当数据；只有结构不合法/非零退出/超时等才成为 `InvalidJson`/`NonZeroExit`/`TimedOut` 等探针失败。若未来后端在 `windows` 里加入新 kind，本解析器会按 `InvalidJson` 处理（严格校验），需要同步 Core；这是有意的 fail-closed。
5. **原始解析器与 Rust 的细微差异**：C# 的浮点 `TryParse` 与 Rust 的 `FromStr` 对 `inf`/`nan` 拼写不完全相同，`JsonRead.TryParseRustF64` 已额外接受 `inf`/`infinity`/`nan` 各大小写与符号；Rust 的 f64 溢出解析为 inf、.NET Core 3+ 同样返回 Infinity 并被 `TryFiniteNumber` 过滤。宽松时间字符串的兜底由 `DateTimeOffset.TryParse` 完成，覆盖 chrono 的所有格式（已测 8 种），极端带时区缩写的输入未验证。`parse_reset_time` 的本地无偏移时间在 DST 歧义时刻的行为未在本机（无 DST）验证。
6. **`DeepseekResult.FillMissingFrom` 的守卫**：Rust 的方法本身不检查 `is_failure`（由 `polling.rs` 的 `if r.is_failure()` 守卫）；本库把同一有效语义内置（非失败/配置态直接原样返回）。Kimi 的 `FillMissingFrom` 与 Rust 一样内置 `is_failure` 守卫。调用方无需再包 `if`，也不会把旧数字回填到“Not configured”下。
7. **静态显示名表**：`DeepSeekParser.BaseDisplayName` 保留了 parse.rs 里的 4 个离线显示名映射（仅显示名兜底，不是模型白名单）；未知模型一律保留并走规则派生/原始 id。探针 JSON 的 `displayName` 由后端用官方 `/models` 解析，Core 原样使用。
8. **`UsageInfo.ByModel` 不二次过滤**：探测 JSON 已在后端 fetch 边界过滤并截断 4 行；原始解析（`ParseUsage`）保留全部模型，`ApplyToday` 追加 today 行；只有缓存/原始路径需要显式调用 `VisibleModels()`。
9. **`JsonRead`/`IsoTime` 为 internal**（通过 `InternalsVisibleTo` 供测试直接验证；外部集成只用公开 API）。
10. **主 app 的排除块**：已由 lead 在 `avalonia/QuotaTray.Avalonia.csproj` 加好，若后续有人删掉该 ItemGroup，嵌套目录会被主 app 的 SDK 默认 glob 重新纳入；同时本测试工程从 `../../src-tauri/tests/fixtures` 读取 fixture，移动测试工程位置时需保留该相对路径。
11. **`ProbeClient` 不是单飞/调度器**：并发调用方各自起进程（实验阶段一次刷新各调一次即可）；`QuotaResult`/`DeepseekResult` 的 last-good 由 ViewModel 持有并调用 `FillMissingFrom`。缓存写盘策略（`!refilled.Usage`）由 lead 的缓存层决定，本库只给出 `Refilled` 信号。

## 7. 复现命令

```powershell
# 在 worktree 根执行（dotnet SDK 10.0.405，Windows）
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests
# → 已通过! - 失败: 0，通过: 196，已跳过: 0，总计: 196

dotnet build avalonia/QuotaTray.Avalonia.Core     # 0 warning / 0 error（TreatWarningsAsErrors=true）
dotnet build avalonia/QuotaTray.Avalonia.Core.Tests --nologo   # 0 warning / 0 error
```

测试产物位置：`avalonia/QuotaTray.Avalonia.Core.Tests/bin/Debug/net10.0/Fixtures/`（由 csproj 从 `src-tauri/tests/fixtures/` 复制；`bin/`、`obj/` 已被 `.gitignore` 忽略）。

## 8. 备注

- 本文件为 S3 的 Core 侧证据；REPORT/HANDOFF 由 lead 统一汇总，未在本任务中修改。
- fixtures 全部是仓库已有脱敏样例（`src-tauri/tests/fixtures/`，含 `kimi_usages_managed_mixed.json`）；测试内其余 JSON 均为手写、无真实账号数据/凭据/本机绝对路径。
- 代码、注释、XML doc 为英文；本文档为中文。
