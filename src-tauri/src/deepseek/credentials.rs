// DeepSeek credential chain (PLAN §5.2):
//   DEEPSEEK_API_KEY / DEEPSEEK_USER_TOKEN env
//   -> shared_dir()/deepseek-credentials.json (account-side, shared with the
//      other Quota Tray build; the pre-split config_dir() copy is read as a
//      fallback so an upgrade keeps the configured account)
//   -> one-time import of ~/.deepseek-planbar/credentials.json (never written back)
//   -> not configured.
// Values are DPAPI-protected behind a `dpapi:` prefix while key names stay
// readable; a bare value is accepted as plaintext (debug escape hatch).
// A decrypt failure means "not configured", never an error dialog (PLAN §7).

use crate::settings;
use base64::Engine;
use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::Mutex;

const CRED_FILE: &str = "deepseek-credentials.json";
/// Where the parent WPF app kept its plaintext credentials. Imported once,
/// then left alone so the parent app keeps working (PLAN §5.2).
const OLD_FILE_LABEL: &str = "~/.deepseek-planbar/credentials.json";

/// The account-side file both Quota Tray builds read and write.
fn shared_file() -> PathBuf {
    settings::shared_dir().join(CRED_FILE)
}

/// Where this app kept the file before the shared split (and where the other
/// build looked before it was mirrored). Read as a fallback; `clear` blanks it
/// too, because an app still on the old path would otherwise answer with the
/// values the user just removed.
fn private_file() -> PathBuf {
    settings::config_dir().join(CRED_FILE)
}

/// Is there a credential file at all (shared or pre-split)? Deliberately an
/// existence test, not a parse test: the one-time parent import is gated on
/// "we have written our file", so a corrupt or hand-edited file must not make
/// the import run again and resurrect credentials the user cleared (PLAN §5.2).
fn exists() -> bool {
    shared_file().exists() || private_file().exists()
}

/// Which link of the chain answered. `--test-deepseek --verbose` reports this
/// and never a value (PLAN §5.2 / AGENTS.md).
#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Source {
    Env,
    File,
    Imported,
    Undecryptable,
    None,
}

impl Source {
    pub fn as_str(self) -> &'static str {
        match self {
            Source::Env => "env",
            Source::File => "file",
            Source::Imported => "imported",
            Source::Undecryptable => "undecryptable",
            Source::None => "none",
        }
    }
}

#[derive(Clone)]
pub struct Credentials {
    pub api_key: Option<String>,
    pub user_token: Option<String>,
    pub source: Source,
    /// At least one value came from the environment, even when the other half
    /// completed the pair from the file (which keeps `source: file`). The sheet
    /// needs it to keep saying "Clear does not remove them" for a half-configured
    /// env, or a Clear looks like it did nothing (PLAN §5.2).
    pub env: bool,
    /// The field exists in the file but DPAPI refused it — a copied portable
    /// folder or another Windows account. Re-entry is the fix, so the sheet has
    /// to say so for *that field*: reporting one enum for the whole file read as
    /// "Not configured" whenever the other field opened.
    pub api_key_unreadable: bool,
    pub user_token_unreadable: bool,
}

/// Resolve both values. A credential is never logged, printed or persisted
/// outside `credential_file()`.
pub fn load() -> Credentials {
    migrate_to_shared();
    let env_key = env_value("DEEPSEEK_API_KEY");
    let env_token = env_value("DEEPSEEK_USER_TOKEN");
    if env_key.is_some() && env_token.is_some() {
        // Both present: env wins outright and no file is read (PLAN §5.2).
        return Credentials {
            api_key: env_key,
            user_token: env_token,
            source: Source::Env,
            env: true,
            api_key_unreadable: false,
            user_token_unreadable: false,
        };
    }

    let mut key_unreadable = false;
    let mut token_unreadable = false;
    let existing = read_raw();
    let (file_key, file_token) = match &existing {
        Some(file) => (
            open(&file.api_key, &mut key_unreadable),
            open(&file.user_token, &mut token_unreadable),
        ),
        None => (None, None),
    };
    let undecryptable = key_unreadable || token_unreadable;
    if file_key.is_some() || file_token.is_some() {
        // A half-configured env still gets its missing half from the file,
        // matching the parent app's LoadCredentials. Report `File`: a file was
        // read to complete the pair, and `--test-deepseek --verbose` must not
        // claim a value came from the environment when it did not.
        // An env value wins for its field, so a dead copy of that field is not
        // the sheet's problem.
        let key_from_env = env_key.is_some();
        let token_from_env = env_token.is_some();
        return Credentials {
            api_key: env_key.or(file_key),
            user_token: env_token.or(file_token),
            api_key_unreadable: key_unreadable && !key_from_env,
            user_token_unreadable: token_unreadable && !token_from_env,
            source: Source::File,
            env: key_from_env || token_from_env,
        };
    }

    // The legacy import is one-time (PLAN §5.2): the mere existence of our own
    // file — including one emptied by "Clear" — means it already ran. Reading
    // the old file again would resurrect credentials the user just removed.
    // A diagnostic instance (`QUOTA_TRAY_APP_DATA_DIR`) skips it entirely: its
    // config root is a temp directory, and reading the real
    // `~/.deepseek-planbar/credentials.json` would write a second DPAPI copy of
    // the user's credentials there. (`--test-ui` would do exactly that once per
    // run; `--test-login` already ran the import against the real config before
    // its override is installed.)
    if !exists() && crate::app_data_dir_override().is_none() {
        let (old_key, old_token) = read_legacy();
        if old_key.is_some() || old_token.is_some() {
            save(
                old_key.as_deref(),
                old_token.as_deref(),
                Some(OLD_FILE_LABEL),
            );
            let env_used = env_key.is_some() || env_token.is_some();
            return Credentials {
                api_key: env_key.or(old_key),
                user_token: env_token.or(old_token),
                source: Source::Imported,
                env: env_used,
                api_key_unreadable: false,
                user_token_unreadable: false,
            };
        }
    }

    // Half-configured env: the values come from the environment but no file was
    // read to complete them. Reporting `None` here made the sheet drop the "Clear
    // does not remove them" line and made `--test-deepseek --verbose` claim
    // `source: none` while using the env key.
    let env_used = env_key.is_some() || env_token.is_some();
    Credentials {
        api_key: env_key,
        user_token: env_token,
        source: if undecryptable {
            Source::Undecryptable
        } else if env_used {
            Source::Env
        } else {
            Source::None
        },
        env: env_used,
        api_key_unreadable: key_unreadable,
        user_token_unreadable: token_unreadable,
    }
}

/// Which values are configured, without ever handing a value to the caller.
/// The settings window renders this (PLAN §4).
pub struct Status {
    pub api_key: bool,
    pub user_token: bool,
    pub source: Source,
    /// Whether any value came from the environment (see `Credentials::env`).
    pub env: bool,
    pub api_key_unreadable: bool,
    pub user_token_unreadable: bool,
    /// The pre-split `config_dir()` copy still holds values the other build
    /// reads even though the shared copy is empty. `load()` stops at the shared
    /// file, so the sheet needs this to keep a failed Clear's explanation.
    pub private_copy_holds_values: bool,
}

pub fn status() -> Status {
    let creds = load();
    Status {
        api_key: creds.api_key.is_some(),
        user_token: creds.user_token.is_some(),
        source: creds.source,
        env: creds.env,
        api_key_unreadable: creds.api_key_unreadable,
        user_token_unreadable: creds.user_token_unreadable,
        private_copy_holds_values: file_holds_values(&private_file()),
    }
}

/// Drop both stored values. The file stays behind, empty, so the one-time
/// legacy import cannot resurrect them on the next poll (see `load`).
pub fn clear() -> bool {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    let imported_from = read_raw()
        .and_then(|f| f.imported_from)
        .or_else(|| Some("cleared".to_string()));
    let file = CredFile {
        v: 1,
        api_key: String::new(),
        user_token: String::new(),
        imported_from,
    };
    // A pre-split copy — or the other build, before it is mirrored onto the
    // shared path — would otherwise still answer with the old values. When the
    // shared write itself fails (read-only directory, a file owned by another
    // account), the private copy is where the cleared state gets recorded: the
    // `.exists()` gate must keep seeing "we wrote our file", or the one-time
    // import would bring the credentials straight back on the next poll.
    let wrote = write(&file);
    let old = private_file();
    if old != shared_file() && (old.exists() || !wrote) {
        let _ = write_to(&old, &file);
    }
    // The empty file is the marker the one-time legacy import checks. "No
    // readable values" alone is not enough: if neither file exists and both
    // writes failed, the import would run again and resurrect the credentials.
    clear_landed(&shared_file(), &private_file())
}

/// Cleared means: a marker file exists (so the legacy import stays off) and
/// neither readable copy still holds a value.
fn clear_landed(shared: &Path, private: &Path) -> bool {
    (shared.exists() || private.exists()) && !copies_hold_values(shared, private)
}

/// Does either readable copy still hold a value? `read_raw` stops at the shared
/// file, so it cannot answer this on its own.
fn copies_hold_values(shared: &Path, private: &Path) -> bool {
    file_holds_values(shared) || file_holds_values(private)
}

/// Does one file (when it parses) still carry a credential?
fn file_holds_values(path: &Path) -> bool {
    read_file(path).is_some_and(|f| !f.api_key.is_empty() || !f.user_token.is_empty())
}

/// Write both values, DPAPI-sealed, preserving fields the caller left alone
/// (including a blob that failed to decrypt and the import provenance).
pub fn save(api_key: Option<&str>, user_token: Option<&str>, imported_from: Option<&str>) -> bool {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    let existing = read_raw().unwrap_or_default();
    // A field the caller wants stored but DPAPI refuses fails the whole write:
    // see `seal`.
    let sealed_key = match api_key {
        Some(v) if !v.is_empty() => seal(v),
        _ => Some(existing.api_key.clone()),
    };
    let sealed_token = match user_token {
        Some(v) if !v.is_empty() => seal(v),
        _ => Some(existing.user_token.clone()),
    };
    let (Some(api_key), Some(user_token)) = (sealed_key, sealed_token) else {
        return false;
    };
    let file = CredFile {
        v: 1,
        api_key,
        user_token,
        imported_from: imported_from.map(str::to_string).or(existing.imported_from),
    };
    let mut wrote = write(&file);
    if !wrote && private_file() != shared_file() {
        // Keep what the user just verified rather than losing it to a failed
        // shared write. Report success only if the read path will actually see
        // it: `read_raw` prefers the shared file, so a surviving shared copy
        // would shadow this one and every later read would return the old
        // token — the "verified, saved" lie this release is fixing.
        wrote = write_to(&private_file(), &file) && !shared_file().exists();
    }
    wrote
}

fn write(file: &CredFile) -> bool {
    write_to(&shared_file(), file)
}

fn write_to(path: &Path, file: &CredFile) -> bool {
    match serde_json::to_string_pretty(file) {
        Ok(json) => settings::write_atomic(path, &json),
        Err(_) => false,
    }
}

/// Serialises the credential file's read-modify-write cycles. `load()` migrates
/// on every call, so a Clear landing between the migration's read and its write
/// used to rename the cleared values straight back (the exact outcome "Clear"
/// exists to prevent).
static FILE_LOCK: Mutex<()> = Mutex::new(());

/// First run after the shared-directory split: copy a configured pre-split file
/// to the shared path so the other Quota Tray build sees the account too. The
/// old copy stays untouched — a build that has not been mirrored onto the shared
/// path yet keeps working. Byte copy: the blobs are already sealed, and
/// `importedFrom` must survive verbatim.
fn migrate_to_shared() {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    let (shared, old) = (shared_file(), private_file());
    if shared == old || shared.exists() || !old.exists() {
        return;
    }
    if let Ok(text) = fs::read_to_string(&old) {
        // The values were cleared while this copy was in flight: the emptied file
        // is the newer state, so do not resurrect the old bytes.
        if cleared_marker(&text) {
            return;
        }
        settings::write_atomic(&shared, &text);
    }
}

/// A credential file that holds no values (what `clear` writes, and what the
/// legacy import's "already ran" marker looks like).
fn cleared_marker(text: &str) -> bool {
    let Ok(file) = serde_json::from_str::<CredFile>(text) else {
        return false;
    };
    file.api_key.is_empty() && file.user_token.is_empty()
}

fn env_value(name: &str) -> Option<String> {
    std::env::var(name).ok().filter(|v| !v.is_empty())
}

/// `{"v":1,"apiKey":"dpapi:<base64>","userToken":"dpapi:<base64>","importedFrom":"..."}`
#[derive(Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
struct CredFile {
    v: u32,
    api_key: String,
    user_token: String,
    imported_from: Option<String>,
}

fn read_raw() -> Option<CredFile> {
    read_file(&shared_file()).or_else(|| read_file(&private_file()))
}

fn read_file(path: &Path) -> Option<CredFile> {
    let text = fs::read_to_string(path).ok()?;
    serde_json::from_str(&text).ok()
}

/// Decrypt both fields. `failed` is set when a `dpapi:` blob could not be
/// opened, which only matters for the diagnostic source string.
fn open(value: &str, failed: &mut bool) -> Option<String> {
    if value.is_empty() {
        return None;
    }
    let Some(encoded) = value.strip_prefix("dpapi:") else {
        return Some(value.to_string());
    };
    let Ok(blob) = base64::engine::general_purpose::STANDARD.decode(encoded.trim()) else {
        *failed = true;
        return None;
    };
    match dpapi::unprotect(&blob) {
        Some(text) => Some(text),
        None => {
            *failed = true;
            None
        }
    }
}

/// Seal one value. `None` means DPAPI refused, and the caller must fail the save
/// rather than fall back to plaintext: writing an API key in the clear and
/// reporting success contradicts what SECURITY.md promises, and nothing in the
/// UI would ever say so. A *pre-existing* bare field is still read back as
/// plaintext by `open` (the documented debug escape hatch) — that is a different
/// direction.
fn seal(value: &str) -> Option<String> {
    if value.is_empty() {
        return Some(String::new());
    }
    dpapi::protect(value.as_bytes()).map(|blob| {
        format!(
            "dpapi:{}",
            base64::engine::general_purpose::STANDARD.encode(blob)
        )
    })
}

/// The parent app's plaintext file: {"api_key": "...", "user_token": "..."}.
fn read_legacy() -> (Option<String>, Option<String>) {
    let Some(path) = legacy_path() else {
        return (None, None);
    };
    let Ok(text) = fs::read_to_string(path) else {
        return (None, None);
    };
    let Ok(v) = serde_json::from_str::<serde_json::Value>(&text) else {
        return (None, None);
    };
    let field = |name: &str| {
        v.get(name)
            .and_then(|x| x.as_str())
            .filter(|s| !s.is_empty())
            .map(str::to_string)
    };
    (field("api_key"), field("user_token"))
}

fn legacy_path() -> Option<PathBuf> {
    let home = crate::credentials::home_dir()?;
    Some(home.join(".deepseek-planbar").join("credentials.json"))
}

/// User-scoped DPAPI (CryptProtectData). The blob is bound to the current
/// Windows account: a portable copy to another account will not decrypt, and
/// re-entry is the expected fix (PLAN §5.2).
/// `CRYPTPROTECT_UI_FORBIDDEN` keeps a failure silent — the app never shows a
/// prompt or a dialog (PLAN §7).
mod dpapi {
    use windows::core::PCWSTR;
    use windows::Win32::Foundation::{LocalFree, HLOCAL};
    use windows::Win32::Security::Cryptography::{
        CryptProtectData, CryptUnprotectData, CRYPTPROTECT_UI_FORBIDDEN, CRYPT_INTEGER_BLOB,
    };

    pub fn protect(data: &[u8]) -> Option<Vec<u8>> {
        unsafe {
            let input = CRYPT_INTEGER_BLOB {
                cbData: data.len() as u32,
                pbData: data.as_ptr() as *mut u8,
            };
            let mut out = CRYPT_INTEGER_BLOB::default();
            CryptProtectData(
                &input,
                None::<&PCWSTR>,
                None,
                None,
                None,
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
            .ok()?;
            Some(take(&mut out))
        }
    }

    pub fn unprotect(blob: &[u8]) -> Option<String> {
        unsafe {
            let input = CRYPT_INTEGER_BLOB {
                cbData: blob.len() as u32,
                pbData: blob.as_ptr() as *mut u8,
            };
            let mut out = CRYPT_INTEGER_BLOB::default();
            CryptUnprotectData(
                &input,
                None,
                None,
                None,
                None,
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
            .ok()?;
            String::from_utf8(take(&mut out)).ok()
        }
    }

    /// Copy the LocalAlloc'd buffer out, then release it.
    fn take(out: &mut CRYPT_INTEGER_BLOB) -> Vec<u8> {
        if out.pbData.is_null() || out.cbData == 0 {
            return Vec::new();
        }
        let bytes = unsafe { std::slice::from_raw_parts(out.pbData, out.cbData as usize) }.to_vec();
        unsafe {
            LocalFree(Some(HLOCAL(out.pbData as _)));
        }
        bytes
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn plaintext_value_survives_the_open_path() {
        // The escape hatch: a field without the prefix reads back verbatim.
        let mut failed = false;
        assert_eq!(open("sk-plain", &mut failed).as_deref(), Some("sk-plain"));
        assert!(!failed);
    }

    #[test]
    fn broken_blob_is_not_configured_not_an_error() {
        let mut failed = false;
        assert_eq!(open("dpapi:not-base64!!", &mut failed), None);
        assert!(failed, "the diagnostic source must distinguish this case");
    }

    #[test]
    fn empty_field_is_absent() {
        let mut failed = false;
        assert_eq!(open("", &mut failed), None);
        assert!(!failed);
    }

    #[test]
    fn dpapi_round_trips() {
        let blob = dpapi::protect(b"secret-token").expect("DPAPI available in this session");
        assert_ne!(
            blob, b"secret-token",
            "the blob must not contain the plaintext"
        );
        assert_eq!(dpapi::unprotect(&blob).as_deref(), Some("secret-token"));
    }

    /// `Clear` must verify both copies the app reads: `read_raw` stops at the
    /// shared file, so a successful shared write used to hide a pre-split
    /// private copy the other build still reads.
    #[test]
    fn a_private_copy_that_still_holds_values_is_not_cleared() {
        let dir = std::env::temp_dir().join(format!("quota-tray-creds-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("temp dir");
        let shared = dir.join("shared.json");
        let private = dir.join("private.json");
        fs::write(&shared, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("shared");
        fs::write(&private, r#"{"v":1,"apiKey":"sk-old","userToken":""}"#).expect("private");
        assert!(
            copies_hold_values(&shared, &private),
            "the private copy the other build reads still has the key"
        );
        fs::write(&private, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("private");
        assert!(!copies_hold_values(&shared, &private));
        let _ = fs::remove_dir_all(&dir);
    }

    /// "No readable values" is not enough: without a marker file the one-time
    /// legacy import would run again and resurrect the credentials.
    #[test]
    fn a_clear_needs_the_marker_on_disk() {
        let dir = std::env::temp_dir().join(format!("quota-tray-marker-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("temp dir");
        let shared = dir.join("shared.json");
        let private = dir.join("private.json");
        assert!(!clear_landed(&shared, &private), "no marker, no clear");
        fs::write(&shared, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("marker");
        assert!(clear_landed(&shared, &private));
        fs::write(&private, r#"{"v":1,"apiKey":"sk-old","userToken":""}"#).expect("private");
        assert!(!clear_landed(&shared, &private), "a value survives");
        // The private marker alone is enough: the shared write failed, the
        // private one landed.
        fs::remove_file(&shared).expect("remove shared");
        fs::write(&private, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("private marker");
        assert!(clear_landed(&shared, &private));
        fs::write(&private, r#"{"v":1,"apiKey":"sk-old","userToken":""}"#).expect("private values");
        assert!(
            !clear_landed(&shared, &private),
            "private values still block"
        );
        let _ = fs::remove_dir_all(&dir);
    }
}
