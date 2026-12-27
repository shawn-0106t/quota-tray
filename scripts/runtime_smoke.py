#!/usr/bin/env python3
"""Runtime smoke for Quota Tray's no-credential self-checks.

CI runs this after `cargo build`. It proves that the exe starts, parses its
arguments, and answers the states every new install begins in:

  --test-fetch     -> no-token (the Kimi credential chain finds nothing)
  --test-deepseek  -> no-api-key + no-user-token (no network request is made)
  --test-usage     -> scans a generated session tree twice; the walk and the
                      incremental pass must agree
  --test-cleanup   -> removes an isolated normal-mode fixture (override root)
                      and an isolated portable-mode fixture (copied exe beside
                      portable.dat, fake LOCALAPPDATA); never touches the real
                      registry, the real %APPDATA% or the real WebView2 profile

The session tree is generated here on purpose: a checked-in `wire.jsonl` would
carry a fixed `time` and silently fall out of the 7-day window, turning the
smoke into a time bomb. It is written under a temp `KIMI_CODE_HOME`, and
`QUOTA_TRAY_APP_DATA_DIR` points into the same temp root, so the run never
touches the user's settings, credentials or scan index.

What this deliberately does not cover: `--test-ui` / `--test-login` need a
window and (for login) the real console, and the credential-bearing paths need
a real account. Those stay local gates (CONTRIBUTING.md).

Usage:
    python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import NoReturn

SCAN1 = re.compile(r"scan1: files=(\d+) requests\(7d\)=(\d+) requests\(today\)=(\d+)")
SCAN2 = re.compile(r"scan2: requests\(7d\)=(\d+) requests\(today\)=(\d+)")


def fail(message: str) -> NoReturn:
    raise SystemExit(f"FAIL: {message}")


def run(exe: Path, env: dict, *args: str, timeout: int = 60) -> subprocess.CompletedProcess:
    try:
        return subprocess.run(
            [str(exe), *args],
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            env=env,
            timeout=timeout,
        )
    except subprocess.TimeoutExpired:
        fail(f"{' '.join(args)} did not finish within {timeout}s")


def expect_json(proc: subprocess.CompletedProcess, label: str) -> dict:
    if proc.returncode != 0:
        fail(f"{label} exited {proc.returncode}\nstdout:\n{proc.stdout}\nstderr:\n{proc.stderr}")
    try:
        return json.loads(proc.stdout)
    except json.JSONDecodeError as error:
        fail(f"{label} did not print JSON: {error}\nstdout:\n{proc.stdout}")


def write_session_tree(kimi_home: Path) -> None:
    wire = kimi_home / "sessions" / "ws" / "session" / "agents" / "agent" / "wire.jsonl"
    wire.parent.mkdir(parents=True, exist_ok=True)
    now = int(time.time() * 1000)
    # Two turn-scoped records (the only kind that counts) and one timed event
    # for the decode figures. Their `time` is "now", so the 7-day window holds.
    lines = [
        '{"type":"usage.record","usageScope":"turn","time":%d,"model":"k2",'
        '"usage":{"inputCacheRead":90,"inputCacheCreation":0,"inputOther":10,"output":7}}' % now,
        '{"type":"usage.record","usageScope":"turn","time":%d,"model":"k2",'
        '"usage":{"inputCacheRead":900,"inputCacheCreation":0,"inputOther":100,"output":5}}' % now,
        '{"time":%d,"event":{"usage":{"output":50},'
        '"llmServerDecodeMs":1000.0,"llmServerFirstTokenMs":100.0}}' % now,
    ]
    wire.write_text("\n".join(lines) + "\n", encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--exe", required=True, help="path to quota-tray.exe (debug or release)")
    parser.add_argument(
        "--workdir",
        help="parent for the temp tree (default: the system temp dir). "
        "Pass a writable build directory when a sandbox denies the system temp area.",
    )
    parser.add_argument("--keep", action="store_true", help="keep the temp tree for inspection")
    args = parser.parse_args()

    exe = Path(args.exe).resolve()
    if not exe.is_file():
        fail(f"exe not found: {exe} (run `cargo build --locked` first)")

    if args.workdir:
        parent = Path(args.workdir).resolve()
        parent.mkdir(parents=True, exist_ok=True)
        root = Path(tempfile.mkdtemp(prefix="quota-tray-smoke-", dir=parent))
    else:
        root = Path(tempfile.mkdtemp(prefix="quota-tray-smoke-"))
    kimi_home = root / "kimi"
    home = root / "home"
    app_data = root / "appdata"

    try:
        # `app_data` is deliberately not created here: the exe creates its own
        # config root (`create_dir_all`), and proving that is part of the smoke.
        try:
            home.mkdir(parents=True, exist_ok=True)
            write_session_tree(kimi_home)
        except OSError as error:
            fail(
                f"cannot build the temp tree under {root}: {error}. "
                "If a sandbox denies that area, pass --workdir <a writable build directory>."
            )

        env = os.environ.copy()
        # Remove the real values before pointing the overrides at the temp root:
        # an inherited key would turn this into a live network check.
        for name in ("DEEPSEEK_API_KEY", "DEEPSEEK_USER_TOKEN"):
            env.pop(name, None)
        # Keep the profile at the temp root so a developer machine's real files
        # cannot turn this smoke into a live request.
        env["USERPROFILE"] = str(home)
        env.pop("HOMEDRIVE", None)
        env.pop("HOMEPATH", None)
        env["KIMI_CODE_HOME"] = str(kimi_home)
        env["QUOTA_TRAY_APP_DATA_DIR"] = str(app_data)

        # 1. Kimi: an empty credential chain reports the configuration state,
        #    not a failure, and never sends a request.
        quota = expect_json(run(exe, env, "--test-fetch"), "--test-fetch")
        if quota.get("error") != "no-token":
            fail(f"--test-fetch: expected error=no-token, got {quota.get('error')!r}")
        if quota.get("windows") != []:
            fail(
                "--test-fetch: an unconfigured provider must report windows=[], "
                f"got {quota.get('windows')!r}"
            )
        if "fiveHour" in quota or "week" in quota:
            fail("--test-fetch: the removed fiveHour/week fields are still in the JSON")
        if not quota.get("fetchedAt"):
            fail("--test-fetch: fetchedAt is missing")
        print("PASS --test-fetch: no-token, no cards")

        # 2. DeepSeek: both halves report their own configuration state, and
        #    neither half reaches the network.
        deepseek = expect_json(run(exe, env, "--test-deepseek"), "--test-deepseek")
        if deepseek.get("balanceError") != "no-api-key":
            fail(f"--test-deepseek: balanceError={deepseek.get('balanceError')!r}, want no-api-key")
        if deepseek.get("usageError") != "no-user-token":
            fail(f"--test-deepseek: usageError={deepseek.get('usageError')!r}, want no-user-token")
        if deepseek.get("balance") is not None or deepseek.get("usage") is not None:
            fail("--test-deepseek: an unconfigured account must not report data")
        print("PASS --test-deepseek: no-api-key + no-user-token")

        # 2b. A legacy DeepSeek Planbar credential file under the user profile
        #     must be ignored on a first run. Run without the app-data override
        #     so the normal credential chain executes; APPDATA still points into
        #     the temp root, so nothing real is read or written.
        legacy_dir = home / ".deepseek-planbar"
        legacy_dir.mkdir(parents=True, exist_ok=True)
        (legacy_dir / "credentials.json").write_text(
            '{"api_key":"legacy-key","user_token":"legacy-token"}',
            encoding="utf-8",
        )
        legacy_appdata = root / "legacy-appdata"
        legacy_env = env.copy()
        legacy_env.pop("QUOTA_TRAY_APP_DATA_DIR", None)
        legacy_env["APPDATA"] = str(legacy_appdata)
        legacy = run(exe, legacy_env, "--test-deepseek", "--verbose")
        legacy = expect_json(legacy, "--test-deepseek (with legacy Planbar file)")
        if legacy.get("balanceError") != "no-api-key" or legacy.get("usageError") != "no-user-token":
            fail(
                "--test-deepseek: a legacy Planbar credentials file was imported: "
                f"balanceError={legacy.get('balanceError')!r}, usageError={legacy.get('usageError')!r}"
            )
        if legacy.get("balance") is not None or legacy.get("usage") is not None:
            fail("--test-deepseek: legacy Planbar file produced account data")
        imported = legacy_appdata / "QuotaTray" / "shared" / "deepseek-credentials.json"
        if imported.exists():
            fail("--test-deepseek: legacy Planbar file was copied into the credential store")
        print("PASS --test-deepseek: legacy Planbar credentials ignored")

        # 3. Local usage: one generated file, two turn-scoped records today.
        proc = run(exe, env, "--test-usage")
        if proc.returncode != 0:
            fail(f"--test-usage exited {proc.returncode}\nstderr:\n{proc.stderr}")
        # The index is checked first: when the app cannot write its config root,
        # the walk/incremental mismatch is a symptom and the environment message
        # is the actionable one.
        if not (app_data / "kimi-usage.json").is_file():
            fail(
                "--test-usage: the scan index did not land under QUOTA_TRAY_APP_DATA_DIR. "
                "If a sandbox denies the temp area, re-run with --workdir <writable build dir>."
            )
        first = SCAN1.search(proc.stdout)
        second = SCAN2.search(proc.stdout)
        if not first or not second:
            fail(f"--test-usage: could not parse its counters\nstdout:\n{proc.stdout}")
        files, walk_7d, walk_today = (int(value) for value in first.groups())
        known_7d, known_today = (int(value) for value in second.groups())
        if files != 1:
            fail(f"--test-usage: expected 1 wire file, got {files}")
        if (walk_7d, walk_today) != (2, 2):
            fail(f"--test-usage: walk counted {walk_7d}/{walk_today}, want 2/2")
        if (known_7d, known_today) != (walk_7d, walk_today):
            fail(
                "--test-usage: the incremental pass disagrees with the walk "
                f"({known_7d}/{known_today} vs {walk_7d}/{walk_today})"
            )
        print(f"PASS --test-usage: files={files} requests={walk_7d} (walk == incremental)")

        # 4. Local-data cleanup guard: --test-cleanup may delete only inside the
        #    fixture root named by QUOTA_TRAY_CLEANUP_TEST_ROOT. Against a
        #    populated would-be victim with the variable missing it must refuse
        #    with isolation-required and remove nothing.
        victim = root / "cleanup-no-fixture"
        (victim / "shared").mkdir(parents=True, exist_ok=True)
        (victim / "settings.json").write_text('{"Theme":"dark"}', encoding="utf-8")
        (victim / "shared" / "deepseek-credentials.json").write_text("{}", encoding="utf-8")
        unisolated_env = env.copy()
        unisolated_env.pop("QUOTA_TRAY_CLEANUP_TEST_ROOT", None)
        unisolated_env["QUOTA_TRAY_APP_DATA_DIR"] = str(victim)
        refused = run(exe, unisolated_env, "--test-cleanup")
        if refused.returncode == 0:
            fail(f"--test-cleanup without a fixture root must fail; stdout: {refused.stdout}")
        try:
            verdict = json.loads(refused.stdout)
        except json.JSONDecodeError:
            fail(f"--test-cleanup refusal did not print JSON: {refused.stdout!r}")
        if verdict.get("ok") is not False or verdict.get("error") != "isolation-required":
            fail(f"--test-cleanup refusal reported {verdict!r}")
        if not (victim / "settings.json").is_file() or not (
            victim / "shared" / "deepseek-credentials.json"
        ).is_file():
            fail("--test-cleanup deleted a target without a declared fixture root")
        print("PASS --test-cleanup: refused without an isolated fixture root, deleted nothing")

        # 4b. The guard is not merely "the variable is set": an existing but
        #     unrelated fixture root must also refuse, deleting neither the
        #     override target nor the unrelated directory. This is the code
        #     path a too-narrow root (covering some targets but not all) hits.
        unrelated = root / "cleanup-unrelated-fixture"
        unrelated.mkdir(parents=True, exist_ok=True)
        (unrelated / "keep.txt").write_text("unrelated", encoding="utf-8")
        narrow_env = env.copy()
        narrow_env["QUOTA_TRAY_APP_DATA_DIR"] = str(victim)
        narrow_env["QUOTA_TRAY_CLEANUP_TEST_ROOT"] = str(unrelated)
        narrow = run(exe, narrow_env, "--test-cleanup")
        if narrow.returncode == 0:
            fail(
                "--test-cleanup with an existing but non-covering fixture root "
                f"must fail; stdout: {narrow.stdout}"
            )
        try:
            verdict = json.loads(narrow.stdout)
        except json.JSONDecodeError:
            fail(f"--test-cleanup non-covering-root refusal did not print JSON: {narrow.stdout!r}")
        if verdict.get("ok") is not False or verdict.get("error") != "isolation-required":
            fail(f"--test-cleanup non-covering-root refusal reported {verdict!r}")
        if not (victim / "settings.json").is_file() or not (
            victim / "shared" / "deepseek-credentials.json"
        ).is_file():
            fail("--test-cleanup deleted a target outside the declared fixture root")
        if not (unrelated / "keep.txt").is_file():
            fail("--test-cleanup touched the unrelated fixture root")
        print(
            "PASS --test-cleanup: refused an existing non-covering fixture root, "
            "deleted nothing"
        )

        # 5. Local-data cleanup, normal mode: under QUOTA_TRAY_APP_DATA_DIR the
        #    config dir and the app-local dir both collapse to the override
        #    root, which is also the declared fixture root. Everything in that
        #    throwaway root goes, nothing outside it is touched, and the
        #    registry step is disabled.
        cleanup_root = root / "cleanup-normal"
        cleanup_env = env.copy()
        cleanup_env["QUOTA_TRAY_APP_DATA_DIR"] = str(cleanup_root)
        cleanup_env["QUOTA_TRAY_CLEANUP_TEST_ROOT"] = str(cleanup_root)
        for rel, text in [
            ("settings.json", '{"Theme":"dark"}'),
            ("shared/deepseek-credentials.json", '{"v":1,"apiKey":"","userToken":""}'),
            ("shared/deepseek-endpoints.json", "{}"),
            ("kimi-usage.json", "{}"),
            ("deepseek-cache.json", "{}"),
            ("webview.log", "log\n"),
            ("settings.json.tmp-1234", "half written"),
            ("EBWebView/Default/Network/Cookies", "cache"),
            ("login-profile-cleanup.v1", "cleared\n"),
        ]:
            target = cleanup_root / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(text, encoding="utf-8")
        normal = run(exe, cleanup_env, "--test-cleanup")
        report = expect_json(normal, "--test-cleanup (normal)")
        if report.get("ok") is not True or report.get("mode") != "normal":
            fail(f"--test-cleanup (normal): unexpected verdict {report!r}")
        outcomes = [item.get("outcome") for item in report.get("items", [])]
        if "failed" in outcomes:
            fail(f"--test-cleanup (normal): reported a failure {report!r}")
        if cleanup_root.exists():
            fail(f"--test-cleanup (normal): {cleanup_root} survived the cleanup")
        print("PASS --test-cleanup: normal mode removed the isolated fixture root")

        # 6. Local-data cleanup, portable mode: a copied exe beside portable.dat
        #    inside a fixture root that also holds the fake LOCALAPPDATA (with
        #    the WebView2 profile) and fake APPDATA (normal-mode data). The
        #    whitelist removes only the seven app files and their atomic-write
        #    leftovers; the exe, portable.dat, unrelated files, profile siblings
        #    and %APPDATA%\QuotaTray stay. --test-cleanup never touches HKCU.
        portable_root = root / "cleanup-portable-root"
        portable_dir = portable_root / "app"
        portable_dir.mkdir(parents=True, exist_ok=True)
        portable_exe = portable_dir / "QuotaTray.exe"
        shutil.copy2(exe, portable_exe)
        (portable_dir / "portable.dat").write_text("", encoding="utf-8")
        portable_files = [
            "settings.json",
            "deepseek-credentials.json",
            "deepseek-endpoints.json",
            "deepseek-models.json",
            "kimi-usage.json",
            "deepseek-cache.json",
            "webview.log",
            "settings.json.tmp-4242",
        ]
        for name in portable_files:
            (portable_dir / name).write_text("portable app file", encoding="utf-8")
        (portable_dir / "notes.tmp-1").write_text("not ours", encoding="utf-8")
        (portable_dir / "unrelated.txt").write_text("not ours", encoding="utf-8")
        fake_local = portable_root / "localappdata"
        fake_profile = fake_local / "com.shawnqi.quotatray"
        (fake_profile / "EBWebView" / "Default").mkdir(parents=True, exist_ok=True)
        (fake_profile / "EBWebView" / "Default" / "Cookies").write_text("cache", encoding="utf-8")
        (fake_profile / "login-profile-cleanup.v1").write_text("cleared\n", encoding="utf-8")
        (fake_local / "unrelated-sibling").mkdir(parents=True, exist_ok=True)
        (fake_local / "unrelated-sibling" / "keep.txt").write_text("keep", encoding="utf-8")
        fake_roaming = portable_root / "roaming"
        normal_shared = fake_roaming / "QuotaTray" / "shared" / "deepseek-credentials.json"
        normal_shared.parent.mkdir(parents=True, exist_ok=True)
        normal_shared.write_text('{"v":1,"apiKey":"","userToken":""}', encoding="utf-8")
        portable_env = env.copy()
        portable_env.pop("QUOTA_TRAY_APP_DATA_DIR", None)
        portable_env["QUOTA_TRAY_CLEANUP_TEST_ROOT"] = str(portable_root)
        portable_env["LOCALAPPDATA"] = str(fake_local)
        portable_env["APPDATA"] = str(fake_roaming)
        portable = run(portable_exe, portable_env, "--test-cleanup")
        report = expect_json(portable, "--test-cleanup (portable)")
        if report.get("ok") is not True or report.get("mode") != "portable":
            fail(f"--test-cleanup (portable): unexpected verdict {report!r}")
        if "failed" in [item.get("outcome") for item in report.get("items", [])]:
            fail(f"--test-cleanup (portable): reported a failure {report!r}")
        portable_app_files = [
            item.get("name")
            for item in report.get("items", [])
            if item.get("kind") == "app-file" and item.get("outcome") == "removed"
        ]
        if sorted(portable_app_files) != sorted(portable_files):
            fail(
                "--test-cleanup (portable): removed the wrong app files "
                f"{sorted(portable_app_files)!r}, wanted {sorted(portable_files)!r}"
            )
        leftover = sorted(path.name for path in portable_dir.iterdir())
        if leftover != ["QuotaTray.exe", "notes.tmp-1", "portable.dat", "unrelated.txt"]:
            fail(
                "--test-cleanup (portable): the exe folder kept the wrong files "
                f"{leftover!r}"
            )
        if fake_profile.exists():
            fail("--test-cleanup (portable): the fake WebView2 profile was not removed")
        if not (fake_local / "unrelated-sibling" / "keep.txt").is_file():
            fail("--test-cleanup (portable): a sibling of the profile was removed")
        if not normal_shared.is_file():
            fail("--test-cleanup (portable): portable mode touched %APPDATA%\\QuotaTray")
        print(
            f"PASS --test-cleanup: portable whitelist removed {len(portable_app_files)} files, "
            "kept the exe, portable.dat and unrelated files"
        )

        print("runtime smoke passed")
        return 0
    finally:
        if args.keep:
            print(f"kept: {root}")
        else:
            shutil.rmtree(root, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
