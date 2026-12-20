# DeepSeek 数据与端点 traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T16、T17、T18、T19、T20、T21、T22、T23；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

<a id="t16"></a>
## T16 — DeepSeek parsing

- **DeepSeek parsing**: `data.biz_data` is an object for `amount` and an array for `cost` — tolerate both; `REQUEST` counts requests, not tokens, and is excluded from money too; new token types fall through to the total; a model with an empty `usage[]` still gets an all-zero entry; all-zero placeholder models are filtered; top 4 by month cost. The **month** amount/cost pair shares one shape predicate (`has_month_usage_shape`), so unlike the range pair it cannot tell the two documents apart: both are `biz_data` + `total[]`, and the parser deliberately tolerates either container. A wrong month document answered on the other URL would read tokens as money — a known residual recorded in PLAN §5.2 (2026-12-06 full review M2), not something to "fix" by dropping the compatibility. The range pair keeps its per-document guard.

<a id="t17"></a>
## T17 — An all-zero month is checked against the raw body

- **An all-zero month is checked against the raw body**: `usage_looks_unparsed` sets `usageSuspect` when the month aggregates are zero (today is a different document and must not silence it) while a `total` row still carries a positive non-`REQUEST` value; `days[]` is never aggregated and is not evidence. The pane replaces the empty list with the format-drift hint and `webview.log` gets one line per process. It is not a failure — numbers are not changed and no 30 s retry is scheduled. A resync cannot fix a shape change, so the hint points at Settings' update check (PLAN §6.4 layer 4).

<a id="t18"></a>
## T18 — "Today" never comes from the month payload's `days[]`

- **"Today" never comes from the month payload's `days[]`** (fixed 2026-12-03): those rows are **UTC** dates, so once local time is ahead of UTC (UTC+8) the local day is split across two rows and the row named today is the pre-created empty one — the pane read `today ¥0.00` from 00:00 to 08:00 and the previous UTC day afterwards. Today is a second request pair, `{base}/by_api_key/{amount,cost}?start=<local midnight epoch>&end=<+86400>&tz=<offset seconds>`, exactly what the console's own "today" tab sends; its shapes differ from the month endpoint (`amount`: `biz_data.series[].buckets[].usage`; `cost`: `biz_data.data[0].series[].buckets[]{time,cost}`), both summed per `series[].model` so several API keys collapse into one row. `parse_today` + `apply_today` own that merge. The pre-remember check is **per document** — `has_amount_range_shape` demands `usage` in a bucket, `has_cost_range_shape` demands `cost` — because the two endpoints share the envelope and a single predicate would accept an amount document on the cost URL and print a fresh `today ¥0.00`; a zero-usage day answers `series: []` — or per-model rows whose `buckets` array is present but empty (the console enumerates models; the cost fixture's `deepseek-chat` row is one) — and passes either check, because there is nothing to read; a row without the `buckets` key (a renamed shape) or buckets that exist and speak the other endpoint's key fail the guard. A failed range pair fails the whole usage fetch (last-good + `Fetch failed` + 30 s retry, 4 requests per poll): today may be missing, never invented, and on a cold start the month half is withheld too — separating them needs a new field on `UsageInfo` and is a design change, not a bug fix. `verify_user_token` still probes only `/amount?month=`, so `--test-login`'s `verify=ok` no longer proves the pane can read usage. Month stays UTC-bucketed (the endpoint ignores `tz`), so on the 1st, 00:00–08:00 local, `This month ¥0.00` may sit above a non-zero `today` — known and accepted. Verified against the live console 2026-12-03: ¥2.84 / 295 calls / 68,711,520 tokens from the endpoint = the page's own numbers, digit for digit, while the month `days[]` rows said ¥0.00.

<a id="t19"></a>
## T19 — DeepSeek list is pre-filtered at the fetch boundary

- **DeepSeek list is pre-filtered at the fetch boundary**: `fetch_diag` applies `visible_models()` to the payload it returns, so the IPC result, the `deepseek-updated` event and `deepseek-cache.json` already carry only the rows the pane draws. Render `byModel` as-is — a second filter in the frontend is how the two copies start to disagree. The `--verbose` per-model lines are printed before that, so diagnostics still show every model.

<a id="t20"></a>
## T20 — DeepSeek money is yuan, not cents

- **DeepSeek money is yuan, not cents**: the payload's `total` / `monthCost` / `todayCost` are yuan snapped to a 1e-8 quantum, so format them with `fmtMoney` — `fmtYuan` takes cents and belongs to Kimi. Both print **two decimals always** (`¥3.00`, `¥0.00`; user decision 2026-11-14), so the WPF parent's whole-yuan omission is gone on purpose — do not "restore" it. `demo/panel-demo-e.html` follows that rule (`Granted ¥10.00`); the rejected A–D demos keep their historical strings and are not a format reference. A model's share bar is its **token** share (`monthTokens` over the group max), not its cost share.

<a id="t21"></a>
## T21 — DeepSeek money

- **DeepSeek money**: token counts round with `round_ties_even` (= .NET `Math.Round`), and money aggregates are snapped to 1e-8 yuan. Raw f64 sums drift in the last bits and print `24.279870719999998` where the console and the WPF version show `24.27987072`; touching this makes the two apps disagree digit for digit.

<a id="t22"></a>
## T22 — DeepSeek endpoints

- **DeepSeek endpoints**: constants + candidate fallback + learn-from-login-window (`PLAN.md` §6). Model names are data — never hardcode a model list.

<a id="t23"></a>
## T23 — Model names are metadata, not constants

- **Model names are metadata, not constants**: display name falls back official `GET https://api.deepseek.com/models` `name` → static table → derived → raw id. The official name **wins** (user decision 2026-11-14): a vendor rename must reach the panel without a new release, so never put the static table back in front. The `/models` fetch itself runs at most once per process (`MODELS_REFETCHED`), which is what `PLAN.md` §6.1 asks for: a stale or unknown cache is refreshed on the next launch, and the 24 h TTL decides whether that launch may reuse the cached names. A long-resident instance therefore shows the previous launch's names — do not "fix" that by refetching on a timer, the endpoint is not a quota source. Never drop a model's usage because its id is missing from `/models` — the usage endpoint aggregates the platform console, which also reports combined rows (`A & B`) and retired models. Derivation only rewrites `deepseek-*` ids; anything containing whitespace stays verbatim. Long official names must ellipsis inside the row, never push the cost out.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
