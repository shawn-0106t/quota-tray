# Kimi 配额与本地用量 traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T01、T02、T03、T35；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

<a id="t01"></a>
## T01 — Extra Usage units

- **Extra Usage units**: `booster_wallet.balance.amountLeft` is 1e-8 yuan → cents via `(raw + 500000) / 1000000`. The live payload (2026-11-19) keys the wallet `booster_wallet` — proto snake_case at the top level while the wallet's own fields are camelCase; `boosterWallet` is still accepted so an older payload parses. The not-activated trap has two faces: `isEnabled: false`, and (the live shape, which has no `isEnabled` at all) a `status` other than `STATUS_ACTIVE`. `priceInCents` is already cents. All API numbers are modelled as strings, numeric fallback tolerated.

<a id="t02"></a>
## T02 — `isEnabled=false`

- **`isEnabled=false`** (and the live `status != STATUS_ACTIVE`): the wallet balance is an estimate, not real — the whole card shows `Not activated`.

<a id="t03"></a>
## T03 — Credential chain

- **Credential chain**: `~/.kimi-code/credentials/kimi-code.json` `access_token` (only if `expires_at` > now + 30 s) → `api_key` in `~/.kimi-code/config.toml` whose provider `base_url` contains `api.kimi.com/coding`. `KIMI_CODE_HOME` overrides the home dir.

<a id="t35"></a>
## T35 — Kimi cache numbers are local, not account-wide

- **Kimi cache numbers are local, not account-wide**: they are aggregated from `~/.kimi-code/sessions/**/agents/*/wire.jsonl` (`PLAN.md` §5.1), so the pane labels them `local`. The quota API has no token data at all — do not "find" it there. Only `usage.record` rows with `usageScope=turn` count; `usageScope=session` rows are totals and `message.meta.usage` is a copy of the same numbers, so counting either double-counts. Hit rate and decode speed are **ratios of sums**, never the mean of per-call ratios. The scan reads only those counters: it must never retain message content, and the index (`config_dir()/kimi-usage.json`, deliberately **not** the shared dir — see the two-builds trap) stores per-file byte offsets, a digest of the last few bytes and per-day totals only. That index's write goes through `settings::write_atomic` — the one atomic writer every JSON file here uses — which derives its temp from the target's own directory, so the rename can never cross one. It used to be created in `shared_dir()` and renamed into `config_dir()`: one volume in a default install, so it normally worked, but with `%APPDATA%` unset the two can land on different volumes (the exe's folder vs `%USERPROFILE%`) and a rename that crosses them cannot land — its error swallowed. **The visible cost was the pane, not the walk**: `scan_inner` reloads the index on every pass, so without a landed file the odd `scan_known` tick starts from an empty index, emits an all-zero window, and the next tick's full walk restores the real numbers — 0 and the truth alternating every two minutes while the scan still called itself incremental. The per-process temp name means an orphan from a hard kill is never reused; only `deepseek::clear_cache` sweeps its own file's siblings. The timing rows (`event`) carry **no `usageScope`** and their `usage.event.output` is one call's output (measured 2026-11-19: 108–761 tokens, n=38), which is what makes decode speed a ratio of sums; if a cumulative value ever appears there the ratio inflates by the session length, so re-measure before trusting the speed block. The tree walk costs ~0.1 s on this machine's 6.5 k files, so the loop walks only every other minute and merely stats in between; `--test-usage` prints both timings.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
