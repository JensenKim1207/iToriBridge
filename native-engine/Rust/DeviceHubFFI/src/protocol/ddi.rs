//! Automatic Personalized Developer Disk Image (DDI) download, local caching, and mount helpers.

use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::{Arc, Mutex as StdMutex, OnceLock},
    time::Duration,
};

use idevice::{http::HttpRequest, rsd::RsdHandshake};
use tokio::sync::Mutex as AsyncMutex;

use crate::session::PublicFailure;

const DDI_BASE_URL: &str =
    "https://raw.githubusercontent.com/doronz88/DeveloperDiskImage/main/PersonalizedImages/Xcode_iOS_DDI_Personalized";
const IMAGE_FILE_NAME: &str = "Image.dmg";
const TRUSTCACHE_FILE_NAME: &str = "Image.dmg.trustcache";
const MANIFEST_FILE_NAME: &str = "BuildManifest.plist";

const MIN_IMAGE_BYTES: u64 = 1_000_000;
const MIN_TRUSTCACHE_BYTES: u64 = 64;
const MIN_MANIFEST_BYTES: u64 = 1_024;

const DOWNLOAD_TIMEOUT: Duration = Duration::from_secs(120);
const DOWNLOAD_MAX_ATTEMPTS: usize = 3;

static DDI_DOWNLOAD_LOCK: OnceLock<AsyncMutex<()>> = OnceLock::new();
static DEVICE_MOUNT_LOCKS: OnceLock<StdMutex<HashMap<String, Arc<AsyncMutex<()>>>>> =
    OnceLock::new();

#[derive(Debug, Clone, PartialEq, Eq)]
pub(super) struct PersonalizedDdiBundle {
    pub image_path: PathBuf,
    pub trust_cache_path: PathBuf,
    pub build_manifest_path: PathBuf,
}

impl PersonalizedDdiBundle {
    pub(super) fn in_dir(dir: &Path) -> Self {
        Self {
            image_path: dir.join(IMAGE_FILE_NAME),
            trust_cache_path: dir.join(TRUSTCACHE_FILE_NAME),
            build_manifest_path: dir.join(MANIFEST_FILE_NAME),
        }
    }
}

pub(super) fn ddi_cache_dir() -> PathBuf {
    if let Some(custom) = std::env::var_os("ITORIBRIDGE_DDI_DIR") {
        if !custom.is_empty() {
            return PathBuf::from(custom);
        }
    }
    if let Some(local_app_data) = std::env::var_os("LOCALAPPDATA") {
        if !local_app_data.is_empty() {
            return PathBuf::from(local_app_data)
                .join("iToriBridge")
                .join("ddi");
        }
    }
    if let Some(xdg_cache) = std::env::var_os("XDG_CACHE_HOME") {
        if !xdg_cache.is_empty() {
            return PathBuf::from(xdg_cache).join("iToriBridge").join("ddi");
        }
    }
    if let Some(home) = std::env::var_os("HOME") {
        if !home.is_empty() {
            return PathBuf::from(home)
                .join(".cache")
                .join("iToriBridge")
                .join("ddi");
        }
    }
    std::env::temp_dir().join("iToriBridge-ddi")
}

pub(super) fn device_mount_lock(unique_device_id: &str) -> Arc<AsyncMutex<()>> {
    let table = DEVICE_MOUNT_LOCKS.get_or_init(|| StdMutex::new(HashMap::new()));
    let mut guard = table.lock().unwrap_or_else(|e| e.into_inner());
    Arc::clone(
        guard
            .entry(unique_device_id.to_owned())
            .or_insert_with(|| Arc::new(AsyncMutex::new(()))),
    )
}

pub(super) fn extract_unique_chip_id(handshake: &RsdHandshake) -> Option<u64> {
    extract_unique_chip_id_from_map(&handshake.properties)
}

pub(super) fn extract_unique_chip_id_from_dict(dict: &plist::Dictionary) -> Option<u64> {
    for key in ["UniqueChipID", "ApECID"] {
        if let Some(value) = dict.get(key) {
            if let Some(parsed) = parse_ecid_plist_value(value) {
                return Some(parsed);
            }
        }
    }
    None
}

fn extract_unique_chip_id_from_map(map: &HashMap<String, plist::Value>) -> Option<u64> {
    for key in ["UniqueChipID", "ApECID"] {
        if let Some(value) = map.get(key) {
            if let Some(parsed) = parse_ecid_plist_value(value) {
                return Some(parsed);
            }
        }
    }
    None
}

fn parse_ecid_plist_value(value: &plist::Value) -> Option<u64> {
    if let Some(u) = value.as_unsigned_integer() {
        return Some(u);
    }
    if let Some(i) = value.as_signed_integer() {
        return u64::try_from(i).ok();
    }
    if let Some(s) = value.as_string() {
        let trimmed = s.trim();
        if let Some(hex) = trimmed
            .strip_prefix("0x")
            .or_else(|| trimmed.strip_prefix("0X"))
        {
            return u64::from_str_radix(hex, 16).ok();
        }
        if let Ok(dec) = trimmed.parse::<u64>() {
            return Some(dec);
        }
    }
    None
}

pub(super) fn is_valid_cached_bundle(bundle: &PersonalizedDdiBundle) -> bool {
    let image_ok = std::fs::metadata(&bundle.image_path)
        .map(|m| m.is_file() && m.len() >= MIN_IMAGE_BYTES)
        .unwrap_or(false);
    if !image_ok {
        return false;
    }

    let trust_ok = std::fs::metadata(&bundle.trust_cache_path)
        .map(|m| m.is_file() && m.len() >= MIN_TRUSTCACHE_BYTES)
        .unwrap_or(false);
    if !trust_ok {
        return false;
    }

    let manifest_bytes = match std::fs::read(&bundle.build_manifest_path) {
        Ok(bytes) if (bytes.len() as u64) >= MIN_MANIFEST_BYTES => bytes,
        _ => return false,
    };
    validate_build_manifest_bytes(&manifest_bytes)
}

fn validate_build_manifest_bytes(bytes: &[u8]) -> bool {
    let Ok(dict) = plist::from_bytes::<plist::Dictionary>(bytes) else {
        return false;
    };
    dict.get("BuildIdentities")
        .and_then(plist::Value::as_array)
        .is_some_and(|arr| !arr.is_empty())
}

pub(super) async fn ensure_personalized_ddi_bundle() -> Result<PersonalizedDdiBundle, PublicFailure> {
    let dir = ddi_cache_dir();
    let bundle = PersonalizedDdiBundle::in_dir(&dir);

    // Fast path: already cached and valid.
    if is_valid_cached_bundle(&bundle) {
        return Ok(bundle);
    }

    let lock = DDI_DOWNLOAD_LOCK.get_or_init(|| AsyncMutex::new(()));
    let _guard = lock.lock().await;

    // Re-check after acquiring lock in case another phone finished downloading.
    if is_valid_cached_bundle(&bundle) {
        return Ok(bundle);
    }

    std::fs::create_dir_all(&dir).map_err(|_| ddi_cache_write_failed())?;

    if !std::fs::read(&bundle.build_manifest_path)
        .map(|b| (b.len() as u64) >= MIN_MANIFEST_BYTES && validate_build_manifest_bytes(&b))
        .unwrap_or(false)
    {
        let bytes = download_ddi_file(MANIFEST_FILE_NAME, MIN_MANIFEST_BYTES).await?;
        if !validate_build_manifest_bytes(&bytes) {
            return Err(ddi_download_failed());
        }
        atomic_write_file(&bundle.build_manifest_path, &bytes)?;
    }

    if !std::fs::metadata(&bundle.trust_cache_path)
        .map(|m| m.is_file() && m.len() >= MIN_TRUSTCACHE_BYTES)
        .unwrap_or(false)
    {
        let bytes = download_ddi_file(TRUSTCACHE_FILE_NAME, MIN_TRUSTCACHE_BYTES).await?;
        atomic_write_file(&bundle.trust_cache_path, &bytes)?;
    }

    if !std::fs::metadata(&bundle.image_path)
        .map(|m| m.is_file() && m.len() >= MIN_IMAGE_BYTES)
        .unwrap_or(false)
    {
        let bytes = download_ddi_file(IMAGE_FILE_NAME, MIN_IMAGE_BYTES).await?;
        atomic_write_file(&bundle.image_path, &bytes)?;
    }

    if !is_valid_cached_bundle(&bundle) {
        return Err(ddi_download_failed());
    }

    Ok(bundle)
}

async fn download_ddi_file(file_name: &str, min_bytes: u64) -> Result<Vec<u8>, PublicFailure> {
    let url = format!("{DDI_BASE_URL}/{file_name}");
    for attempt in 0..DOWNLOAD_MAX_ATTEMPTS {
        let req = HttpRequest::get(&url)
            .https_only()
            .header("User-Agent", "iToriBridge/2.0");
        let outcome = tokio::time::timeout(DOWNLOAD_TIMEOUT, req.send()).await;
        if let Ok(Ok(resp)) = outcome {
            if resp.status == 200 && (resp.body.len() as u64) >= min_bytes {
                return Ok(resp.body);
            }
        }
        if attempt + 1 < DOWNLOAD_MAX_ATTEMPTS {
            let delay_secs = match attempt {
                0 => 1,
                _ => 3,
            };
            tokio::time::sleep(Duration::from_secs(delay_secs)).await;
        }
    }
    Err(ddi_download_failed())
}

fn atomic_write_file(dest: &Path, bytes: &[u8]) -> Result<(), PublicFailure> {
    let parent = dest.parent().ok_or_else(ddi_cache_write_failed)?;
    std::fs::create_dir_all(parent).map_err(|_| ddi_cache_write_failed())?;

    let tmp_name = format!(
        ".{}.{}.{}.tmp",
        dest.file_name()
            .and_then(|n| n.to_str())
            .unwrap_or("ddi"),
        std::process::id(),
        uuid::Uuid::new_v4()
    );
    let tmp_path = parent.join(tmp_name);

    {
        use std::io::Write;
        let mut file = std::fs::File::create(&tmp_path).map_err(|_| ddi_cache_write_failed())?;
        if file.write_all(bytes).is_err() || file.sync_all().is_err() {
            let _ = std::fs::remove_file(&tmp_path);
            return Err(ddi_cache_write_failed());
        }
    }

    // On Windows, std::fs::rename fails if the destination already exists.
    if dest.exists() {
        let _ = std::fs::remove_file(dest);
    }
    if std::fs::rename(&tmp_path, dest).is_err() {
        let _ = std::fs::remove_file(&tmp_path);
        return Err(ddi_cache_write_failed());
    }
    Ok(())
}

pub(super) const fn ddi_download_failed() -> PublicFailure {
    PublicFailure::new(
        "developer_image_download_failed",
        "developer_readiness",
        true,
        "Unable to download the personalized developer image bundle.",
    )
}

const fn ddi_cache_write_failed() -> PublicFailure {
    PublicFailure::new(
        "developer_image_cache_failed",
        "developer_readiness",
        true,
        "Unable to store the personalized developer image bundle in local cache.",
    )
}


static DDI_LOG_LOCK: OnceLock<StdMutex<()>> = OnceLock::new();

pub(super) fn ddi_log_path() -> PathBuf {
    if let Some(local_app_data) = std::env::var_os("LOCALAPPDATA") {
        if !local_app_data.is_empty() {
            return PathBuf::from(local_app_data)
                .join("iToriBridge")
                .join("ddi_mount.log");
        }
    }
    ddi_cache_dir()
        .parent()
        .map(|p| p.join("ddi_mount.log"))
        .unwrap_or_else(|| std::env::temp_dir().join("iToriBridge-ddi_mount.log"))
}

fn format_kst_timestamp() -> String {
    use std::time::{SystemTime, UNIX_EPOCH};
    let secs = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0)
        + 9 * 3600; // UTC+9 (KST)
    let days = (secs / 86_400) as i64;
    let rem = secs % 86_400;
    let hour = rem / 3_600;
    let min = (rem % 3_600) / 60;
    let sec = rem % 60;
    // Howard Hinnant civil_from_days algorithm
    let z = days + 719_468;
    let era = if z >= 0 { z } else { z - 146_096 } / 146_097;
    let doe = (z - era * 146_097) as u64;
    let yoe = (doe - doe / 1_460 + doe / 36_524 - doe / 146_096) / 365;
    let y = yoe as i64 + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = doy - (153 * mp + 2) / 5 + 1;
    let m = if mp < 10 { mp + 3 } else { mp - 9 };
    let y = if m <= 2 { y + 1 } else { y };
    format!("{y:04}-{m:02}-{d:02} {hour:02}:{min:02}:{sec:02} KST")
}

pub(super) fn log_ddi(udid: &str, message: &str) {
    let prefix: String = udid.chars().take(8).collect();
    let line = format!("[{}] [{}] {}\n", format_kst_timestamp(), prefix, message);
    let lock = DDI_LOG_LOCK.get_or_init(|| StdMutex::new(()));
    let _guard = lock.lock().unwrap_or_else(|e| e.into_inner());
    let path = ddi_log_path();
    if let Some(parent) = path.parent() {
        let _ = std::fs::create_dir_all(parent);
    }
    if let Ok(mut f) = std::fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(&path)
    {
        use std::io::Write;
        let _ = f.write_all(line.as_bytes());
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn extracts_ecid_from_multiple_plist_formats() {
        let mut dict = plist::Dictionary::new();
        dict.insert("UniqueChipID".into(), plist::Value::Integer(123456789u64.into()));
        assert_eq!(extract_unique_chip_id_from_dict(&dict), Some(123456789));

        dict.clear();
        dict.insert("UniqueChipID".into(), plist::Value::String("0x1A2B3C".into()));
        assert_eq!(extract_unique_chip_id_from_dict(&dict), Some(0x1A2B3C));

        dict.clear();
        dict.insert("ApECID".into(), plist::Value::String("987654321".into()));
        assert_eq!(extract_unique_chip_id_from_dict(&dict), Some(987654321));

        dict.clear();
        dict.insert("UniqueChipID".into(), plist::Value::String("not-a-number".into()));
        assert_eq!(extract_unique_chip_id_from_dict(&dict), None);
    }

    #[test]
    fn validates_and_atomically_writes_cached_bundle() {
        let dir = std::env::temp_dir().join(format!("itb-ddi-test-{}", uuid::Uuid::new_v4()));
        std::fs::create_dir_all(&dir).unwrap();
        let bundle = PersonalizedDdiBundle::in_dir(&dir);
        assert!(!is_valid_cached_bundle(&bundle));

        let mut manifest = plist::Dictionary::new();
        manifest.insert(
            "BuildIdentities".into(),
            plist::Value::Array(vec![plist::Value::Dictionary(plist::Dictionary::new())]),
        );
        // Pad with extra key so size >= MIN_MANIFEST_BYTES
        manifest.insert("Padding".into(), plist::Value::String("x".repeat(1200)));
        let mut manifest_bytes = Vec::new();
        plist::to_writer_xml(&mut manifest_bytes, &manifest).unwrap();

        atomic_write_file(&bundle.build_manifest_path, &manifest_bytes).unwrap();
        atomic_write_file(&bundle.trust_cache_path, &[0xAB; 128]).unwrap();
        atomic_write_file(&bundle.image_path, &vec![0xCD; MIN_IMAGE_BYTES as usize]).unwrap();

        assert!(is_valid_cached_bundle(&bundle));

        // Overwrite atomically and verify still valid
        atomic_write_file(&bundle.trust_cache_path, &[0xEF; 256]).unwrap();
        assert_eq!(std::fs::read(&bundle.trust_cache_path).unwrap().len(), 256);
        assert!(is_valid_cached_bundle(&bundle));

        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn per_device_mount_lock_shares_same_device_and_separates_others() {
        let a1 = device_mount_lock("udid-device-a");
        let a2 = device_mount_lock("udid-device-a");
        let b1 = device_mount_lock("udid-device-b");
        assert!(Arc::ptr_eq(&a1, &a2));
        assert!(!Arc::ptr_eq(&a1, &b1));
    }
}
