// Entry point. Self-check args (--test-fetch / --test-update / --test-app-update
// --test-deepseek / --test-ui / --test-login / --test-usage) run BEFORE any GUI
// or single-instance logic, mirroring App.OnStartup (SPEC 19).

#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

// Named mutex (PLAN 7): a second Quota Tray launch exits silently. Deliberately
// a new name, so the merged app can run alongside the two parent apps it was
// built from during the migration. The tauri-plugin-single-instance mutex
// alone uses a different name and would not cover this case.
fn acquire_single_instance_mutex() -> bool {
    use windows::core::w;
    use windows::Win32::Foundation::{
        GetLastError, SetLastError, ERROR_ALREADY_EXISTS, ERROR_SUCCESS,
    };
    use windows::Win32::System::Threading::CreateMutexW;
    unsafe {
        // CreateMutexW reports "already existed" through GetLastError, which is
        // only meaningful when it was cleared first: a stale 183 left by an
        // earlier call would make a brand-new mutex look taken.
        SetLastError(ERROR_SUCCESS);
        match CreateMutexW(None, true, w!("QuotaTray.SingleInstance")) {
            Ok(h) => {
                if GetLastError() == ERROR_ALREADY_EXISTS {
                    return false;
                }
                // Leak the handle on purpose: it must stay open until process
                // exit, or the mutex would be released early. (HANDLE is Copy
                // with no Drop, so this is about expressing intent.)
                let _keep_alive: &'static _ = Box::leak(Box::new(h));
                true
            }
            Err(_) => true, // mutex creation failure must not block startup
        }
    }
}

fn dotnet_bool(b: bool) -> &'static str {
    // C# string interpolation prints True/False
    if b {
        "True"
    } else {
        "False"
    }
}

fn block_on<F: std::future::Future>(fut: F) -> F::Output {
    let rt = tokio::runtime::Builder::new_multi_thread()
        .enable_all()
        .build()
        .expect("failed to build tokio runtime");
    rt.block_on(fut)
}

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();

    // Cleanup helper ("Clear data and exit"): a separate process of this same
    // exe. Dispatched BEFORE the normal panic log and single-instance check:
    // the helper waits for the main process to release QuotaTray.SingleInstance
    // and takes the mutex over itself, and its panic log must not recreate the
    // app-data directory it is about to delete (PLAN §5.5).
    if args.iter().any(|a| a == "--cleanup-helper") {
        let wait_pid = arg_value(&args, "--wait-pid").and_then(|v| v.parse::<u32>().ok());
        let theme = arg_value(&args, "--theme").map(str::to_string);
        let ready_file = arg_value(&args, "--ready-file").map(std::path::PathBuf::from);
        quota_tray_lib::cleanup::run_helper(wait_pid, theme, ready_file);
        return;
    }

    quota_tray_lib::install_panic_log();

    // Headless quota self-check: fetch once, print indented JSON, exit
    if args.iter().any(|a| a == "--test-fetch") {
        let r = block_on(quota_tray_lib::quota::fetch());
        match serde_json::to_string_pretty(&r) {
            Ok(j) => println!("{j}"),
            Err(e) => println!("serialize error: {e}"),
        }
        return;
    }

    // Headless DeepSeek self-check: one fetch, JSON to stdout. `--verbose`
    // adds the PLAN §6.1 diagnostics (credential source, endpoints, response
    // shape, per-model aggregation, /models hits) on stderr so stdout stays
    // pipeable. Neither stream ever carries a token or an API key.
    if args.iter().any(|a| a == "--test-deepseek") {
        let verbose = args.iter().any(|a| a == "--verbose");
        let (r, diag) = block_on(quota_tray_lib::deepseek::fetch_diag(verbose));
        for line in diag {
            eprintln!("{line}");
        }
        match serde_json::to_string_pretty(&r) {
            Ok(j) => println!("{j}"),
            Err(e) => println!("serialize error: {e}"),
        }
        return;
    }

    // Headless update-check self-check: single-line summary, exit
    if args.iter().any(|a| a == "--test-update") {
        let st = block_on(quota_tray_lib::update::check());
        println!(
            "local={} latest={} updateAvailable={} checkFailed={}",
            st.local_version.as_deref().unwrap_or(""),
            st.latest_version.as_deref().unwrap_or(""),
            dotnet_bool(st.update_available),
            dotnet_bool(st.check_failed),
        );
        return;
    }

    // Headless self-update check: Quota Tray's own version against the latest
    // published release. Check only — it never downloads or replaces anything
    // (PLAN §5.4), so it is safe to run next to a live instance.
    if args.iter().any(|a| a == "--test-app-update") {
        let st = block_on(quota_tray_lib::selfupdate::check());
        println!(
            "current={} latest={} updateAvailable={} checkFailed={}",
            st.current,
            st.latest.as_deref().unwrap_or(""),
            dotnet_bool(st.update_available),
            dotnet_bool(st.check_failed),
        );
        return;
    }

    // Headless Kimi cache/usage self-check: scan the local session logs twice
    if args.iter().any(|a| a == "--test-usage") {
        quota_tray_lib::run_usage_test();
        return;
    }

    // Headless UI self-check: construct the four windows, print OK lines, exit
    if args.iter().any(|a| a == "--test-ui") {
        quota_tray_lib::run_ui_test();
        return;
    }

    // Headless local-data cleanup self-check: removes only an isolated fixture
    // (QUOTA_TRAY_APP_DATA_DIR or a copied exe beside portable.dat), never the
    // real registry or the real profile. Prints JSON.
    if args.iter().any(|a| a == "--test-cleanup") {
        quota_tray_lib::cleanup::run_test();
        return;
    }

    // Headless DeepSeek sign-in self-check (PLAN §8): verify the configured
    // token, then build the sign-in window and prove its capture channel
    if args.iter().any(|a| a == "--test-login") {
        quota_tray_lib::run_login_test(args.iter().any(|a| a == "--verbose"));
        return;
    }

    if !acquire_single_instance_mutex() {
        return; // another Quota Tray instance is already running
    }

    quota_tray_lib::run();
}

/// `--flag value` from the argument list (the cleanup helper's own parser).
fn arg_value<'a>(args: &'a [String], flag: &str) -> Option<&'a str> {
    let position = args.iter().position(|arg| arg == flag)?;
    args.get(position + 1).map(String::as_str)
}
