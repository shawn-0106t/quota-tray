// DeepSeek credential chain (PLAN §5.2):
//   DEEPSEEK_API_KEY / DEEPSEEK_USER_TOKEN env
//   -> shared_dir()/deepseek-credentials.json (account-side, shared with the
//      other Quota Tray build; the pre-split config_dir() copy is read as a
//      fallback so an upgrade keeps the configured account)
//   -> not configured.
//
// Deliberately never reads the legacy DeepSeek Planbar credential file: a
// first run starts unconfigured unless the user supplies credentials here.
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

/// Which link of the chain answered. `--test-deepseek --verbose` reports this
/// and never a value (PLAN §5.2 / AGENTS.md).
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Source {
    Env,
    File,
    Undecryptable,
    None,
}

impl Source {
    pub fn as_str(self) -> &'static str {
        match self {
            Source::Env => "env",
            Source::File => "file",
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

/// Both halves from the environment: env wins outright — no file is read and
/// no migration is attempted (PLAN §5.2 "命中即用，不读也不写文件").
fn env_credentials(env_key: Option<String>, env_token: Option<String>) -> Credentials {
    Credentials {
        api_key: env_key,
        user_token: env_token,
        source: Source::Env,
        env: true,
        api_key_unreadable: false,
        user_token_unreadable: false,
    }
}

/// Resolve the credentials plus whether the pre-split copy still holds values
/// (the flag `status()` reports). A complete environment pair returns before
/// any file access — no migration, no read, no write. Only a half-configured
/// env falls through to the files, which may complete its missing half.
fn resolve_with(
    shared: &Path,
    private: &Path,
    env_key: Option<String>,
    env_token: Option<String>,
) -> (Credentials, bool) {
    if env_key.is_some() && env_token.is_some() {
        return (env_credentials(env_key, env_token), false);
    }
    migrate_with_lock(shared, private);
    let creds = load_from(shared, private, env_key, env_token);
    let private_copy = file_holds_values(private);
    (creds, private_copy)
}

/// Resolve both values. A credential is never logged, printed or persisted
/// outside `credential_file()`.
pub fn load() -> Credentials {
    resolve_with(
        &shared_file(),
        &private_file(),
        env_value("DEEPSEEK_API_KEY"),
        env_value("DEEPSEEK_USER_TOKEN"),
    )
    .0
}

fn load_from(
    shared: &Path,
    private: &Path,
    env_key: Option<String>,
    env_token: Option<String>,
) -> Credentials {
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
    let existing = read_raw_at(shared, private);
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
    let (creds, private_copy) = resolve_with(
        &shared_file(),
        &private_file(),
        env_value("DEEPSEEK_API_KEY"),
        env_value("DEEPSEEK_USER_TOKEN"),
    );
    Status {
        api_key: creds.api_key.is_some(),
        user_token: creds.user_token.is_some(),
        source: creds.source,
        env: creds.env,
        api_key_unreadable: creds.api_key_unreadable,
        user_token_unreadable: creds.user_token_unreadable,
        private_copy_holds_values: private_copy,
    }
}

/// Drop both stored values. The files stay behind, empty, so a pre-split copy
/// or another build still reading the old path cannot keep the removed account.
pub fn clear() -> bool {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    clear_at(&shared_file(), &private_file())
}

fn clear_at(shared: &Path, private: &Path) -> bool {
    let file = CredFile {
        v: 1,
        api_key: String::new(),
        user_token: String::new(),
    };
    // A pre-split copy — or the other build, before it is mirrored onto the
    // shared path — would otherwise still answer with the old values. When the
    // shared write itself fails (read-only directory, a file owned by another
    // account), the private copy is where the cleared state gets recorded.
    let wrote = write_to(shared, &file);
    if private != shared && (private.exists() || !wrote) {
        let _ = write_to(private, &file);
    }
    // "No readable values" alone is not enough: if neither an empty file landed
    // nor the old values were wiped, Clear must report failure, not success.
    clear_landed(shared, private)
}

/// Cleared means: at least one readable, valid empty credential file is on disk
/// and every other existing copy is absent or also a valid empty record. A
/// corrupt, truncated or wrong-shape file blocks success until overwritten.
fn clear_landed(shared: &Path, private: &Path) -> bool {
    (readable_empty(shared) || readable_empty(private))
        && !blocks_clear(shared)
        && !blocks_clear(private)
}

/// Does one file exist as a valid empty credential record? Validate the raw
/// JSON shape: `#[serde(default)]` would otherwise accept `{}` or wrong-version
/// / wrong-key files as an empty `CredFile`.
fn readable_empty(path: &Path) -> bool {
    let Ok(text) = fs::read_to_string(path) else {
        return false;
    };
    let Ok(value) = serde_json::from_str::<serde_json::Value>(&text) else {
        return false;
    };
    let Some(obj) = value.as_object() else {
        return false;
    };
    obj.get("v").and_then(serde_json::Value::as_u64) == Some(1)
        && obj.get("apiKey").and_then(serde_json::Value::as_str) == Some("")
        && obj.get("userToken").and_then(serde_json::Value::as_str) == Some("")
}

/// An existing copy that is not a valid empty record blocks Clear's success;
/// an absent path does not. An unknown existence answer counts as blocking.
fn blocks_clear(path: &Path) -> bool {
    !readable_empty(path) && path.try_exists().unwrap_or(true)
}

/// Does one file (when it parses) still carry a credential?
fn file_holds_values(path: &Path) -> bool {
    read_file(path).is_some_and(|f| !f.api_key.is_empty() || !f.user_token.is_empty())
}

/// Write both values, DPAPI-sealed, preserving a side the caller left alone
/// (including a blob that failed to decrypt).
pub fn save(api_key: Option<&str>, user_token: Option<&str>) -> bool {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    save_at(&shared_file(), &private_file(), api_key, user_token)
}

fn save_at(shared: &Path, private: &Path, api_key: Option<&str>, user_token: Option<&str>) -> bool {
    let existing = read_raw_at(shared, private).unwrap_or_default();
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
    };
    let mut wrote = write_to(shared, &file);
    if !wrote && private != shared {
        // Keep what the user just verified rather than losing it to a failed
        // shared write. Report success only if the read path will actually see
        // it: `read_raw_at` prefers the shared file, so a surviving shared
        // copy would shadow this one and every later read would return the old
        // token — the "verified, saved" lie this release is fixing.
        wrote = write_to(private, &file) && !shared.exists();
    }
    wrote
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
/// old copy stays untouched — a build that has not been mirrored onto the
/// shared path yet keeps working. Re-serialise through today's shape so retired
/// fields (`importedFrom`) are dropped while the sealed blobs stay verbatim.
fn migrate_with_lock(shared: &Path, private: &Path) {
    let _guard = FILE_LOCK.lock().unwrap_or_else(|e| e.into_inner());
    migrate_between(shared, private);
}

fn migrate_between(shared: &Path, private: &Path) {
    if shared == private || shared.exists() || !private.exists() {
        return;
    }
    if let Ok(text) = fs::read_to_string(private) {
        // A cleared pre-split file is the newer state: do not copy it to shared.
        if let Some(clean) = migration_text(&text) {
            settings::write_atomic(shared, &clean);
        }
    }
}

/// Serialise a pre-split credential file for the shared location. Unknown fields
/// (such as the retired `importedFrom`) are dropped; a cleared or unparseable
/// file yields `None` and is not copied.
fn migration_text(text: &str) -> Option<String> {
    let file: CredFile = serde_json::from_str(text).ok()?;
    if file.api_key.is_empty() && file.user_token.is_empty() {
        return None;
    }
    serde_json::to_string_pretty(&file).ok()
}

fn env_value(name: &str) -> Option<String> {
    std::env::var(name).ok().filter(|v| !v.is_empty())
}

/// `{"v":1,"apiKey":"dpapi:<base64>","userToken":"dpapi:<base64>"}`
#[derive(Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
struct CredFile {
    v: u32,
    api_key: String,
    user_token: String,
}

fn read_raw_at(shared: &Path, private: &Path) -> Option<CredFile> {
    read_file(shared).or_else(|| read_file(private))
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

    /// Both env halves present: env wins without reading, migrating or writing
    /// any file, and `status()` does not inspect the private copy either. Half
    /// an env pair still falls through to the files and migrates them.
    #[test]
    fn complete_env_skips_files_and_migration() {
        let dir = std::env::temp_dir().join(format!("quota-tray-env-first-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("temp dir");
        let shared = dir.join("shared.json");
        let private = dir.join("private.json");
        let legacy = r#"{"v":1,"apiKey":"file-key","userToken":"file-token"}"#;
        fs::write(&private, legacy).expect("private");

        let (creds, private_copy) = resolve_with(
            &shared,
            &private,
            Some("env-key".to_string()),
            Some("env-token".to_string()),
        );
        assert_eq!(creds.source, Source::Env);
        assert_eq!(creds.api_key.as_deref(), Some("env-key"));
        assert_eq!(creds.user_token.as_deref(), Some("env-token"));
        assert!(creds.env);
        assert!(
            !private_copy,
            "status must not read the private copy either"
        );
        assert!(
            !shared.exists(),
            "a complete env pair must not migrate the pre-split file"
        );
        assert_eq!(
            fs::read_to_string(&private).expect("private stays"),
            legacy,
            "the pre-split copy is left untouched"
        );

        // Half an env pair still completes from the files and migrates them.
        let (creds, private_copy) =
            resolve_with(&shared, &private, Some("env-key".to_string()), None);
        assert_eq!(creds.api_key.as_deref(), Some("env-key"));
        assert_eq!(creds.user_token.as_deref(), Some("file-token"));
        assert_eq!(creds.source, Source::File);
        assert!(creds.env);
        assert!(private_copy);
        assert!(shared.exists(), "a half env pair still migrates the file");
        let _ = fs::remove_dir_all(&dir);
    }

    /// Exercises the real path-based credential operations end to end in a temp
    /// dir: migrate a pre-split file, load its values, save a new value without
    /// old metadata, then Clear both copies and verify the result.
    #[test]
    fn credentials_migrate_load_save_and_clear_without_legacy_field() {
        let dir = std::env::temp_dir().join(format!("quota-tray-creds-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("temp dir");
        let shared = dir.join("shared.json");
        let private = dir.join("private.json");

        // Migrating a pre-split file drops retired metadata but keeps values.
        let legacy = r#"{"v":1,"apiKey":"old-key","userToken":"old-token","importedFrom":"~/.deepseek-planbar/credentials.json"}"#;
        fs::write(&private, legacy).expect("private");
        migrate_between(&shared, &private);
        let migrated = fs::read_to_string(&shared).expect("migrated shared file");
        assert!(!migrated.contains("importedFrom"));
        let loaded = load_from(&shared, &private, None, None);
        assert_eq!(loaded.api_key.as_deref(), Some("old-key"));
        assert_eq!(loaded.user_token.as_deref(), Some("old-token"));
        assert_eq!(loaded.source, Source::File);
        assert_eq!(
            fs::read_to_string(&private).expect("private stays"),
            legacy,
            "the pre-split copy is left untouched"
        );

        // Saving over an old-format shared file keeps the untouched half and
        // drops `importedFrom` from the rewritten file.
        fs::write(&shared, legacy).expect("old-format shared");
        assert!(save_at(&shared, &private, Some("new-key"), None));
        let saved = fs::read_to_string(&shared).expect("saved shared file");
        assert!(!saved.contains("importedFrom"));
        let loaded = load_from(&shared, &private, None, None);
        assert_eq!(loaded.api_key.as_deref(), Some("new-key"));
        assert_eq!(loaded.user_token.as_deref(), Some("old-token"));
        assert_eq!(loaded.source, Source::File);

        // Clear writes canonical empty records without legacy metadata to both
        // copies, and the account reads back as unconfigured.
        assert!(clear_at(&shared, &private));
        for path in [&shared, &private] {
            let text = fs::read_to_string(path).expect("cleared file");
            assert!(!text.contains("importedFrom"));
            assert!(readable_empty(path), "Clear writes a valid empty record");
        }
        let loaded = load_from(&shared, &private, None, None);
        assert!(loaded.api_key.is_none());
        assert!(loaded.user_token.is_none());
        assert_eq!(loaded.source, Source::None);

        // A cleared pre-split record must not overwrite the shared state.
        assert!(migration_text(r#"{"v":1,"apiKey":"","userToken":""}"#).is_none());
        let _ = fs::remove_dir_all(&dir);
    }

    /// "No readable values" is not enough: without a valid empty file actually
    /// landing, Clear must report failure rather than claim the wipe succeeded.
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
        fs::write(&shared, "{truncated").expect("corrupt shared");
        fs::write(&private, "{truncated").expect("corrupt private");
        assert!(
            !clear_landed(&shared, &private),
            "corrupt files are not a landed empty marker"
        );
        fs::write(&shared, "{}").expect("empty object");
        fs::write(&private, "{}").expect("empty object");
        assert!(
            !clear_landed(&shared, &private),
            "an empty JSON object is not a valid empty credential record"
        );
        fs::remove_file(&private).expect("remove private");
        fs::write(&shared, r#"{"v":999,"apiKey":"","userToken":""}"#).expect("wrong version");
        assert!(
            !clear_landed(&shared, &private),
            "a wrong schema version is not a valid empty credential record"
        );
        fs::write(
            &shared,
            r#"{"v":1,"api_key":"sk-old","user_token":"sk-old"}"#,
        )
        .expect("wrong keys");
        assert!(
            !clear_landed(&shared, &private),
            "wrong key names are not a valid empty credential record"
        );
        // A valid empty shared copy does not compensate for a corrupt sibling:
        // the sibling still has to be overwritten or absent.
        fs::write(&shared, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("valid empty shared");
        fs::write(&private, "{truncated").expect("corrupt private");
        assert!(
            !clear_landed(&shared, &private),
            "a corrupt sibling copy still blocks Clear success"
        );
        fs::write(&private, r#"{"v":1,"apiKey":"","userToken":""}"#).expect("valid empty private");
        assert!(clear_landed(&shared, &private));
        let _ = fs::remove_dir_all(&dir);
    }
}
