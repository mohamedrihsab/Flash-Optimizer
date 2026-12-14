use std::fs;
use std::path::{Path, PathBuf};

use crate::json::json_escape;
use crate::winapi::*;

const MAGIC: &[u8; 4] = b"FOV1";

pub fn default_vault_dir() -> PathBuf {
    let prog_data = std::env::var("ProgramData").unwrap_or_else(|_| "C:\\ProgramData".to_string());
    PathBuf::from(prog_data).join("FlashOptimizer").join("vault")
}

fn sha256(data: &[u8]) -> Result<[u8; 32], String> {
    unsafe {
        let mut alg: BCRYPT_ALG_HANDLE = std::ptr::null_mut();
        let status = BCryptOpenAlgorithmProvider(
            &mut alg,
            BCRYPT_SHA256_ALGORITHM.as_ptr(),
            std::ptr::null(),
            0,
        );
        if status < 0 {
            return Err(format!("BCryptOpenAlgorithmProvider failed: 0x{:08x}", status));
        }

        let mut hash: BCRYPT_HASH_HANDLE = std::ptr::null_mut();
        let status = BCryptCreateHash(
            alg,
            &mut hash,
            std::ptr::null_mut(),
            0,
            std::ptr::null(),
            0,
            0,
        );
        if status < 0 {
            BCryptCloseAlgorithmProvider(alg, 0);
            return Err(format!("BCryptCreateHash failed: 0x{:08x}", status));
        }

        let status = BCryptHashData(hash, data.as_ptr(), data.len() as DWORD, 0);
        if status < 0 {
            BCryptDestroyHash(hash);
            BCryptCloseAlgorithmProvider(alg, 0);
            return Err(format!("BCryptHashData failed: 0x{:08x}", status));
        }

        let mut out = [0u8; 32];
        let status = BCryptFinishHash(hash, out.as_mut_ptr(), 32, 0);
        BCryptDestroyHash(hash);
        BCryptCloseAlgorithmProvider(alg, 0);
        if status < 0 {
            return Err(format!("BCryptFinishHash failed: 0x{:08x}", status));
        }
        Ok(out)
    }
}

fn compress_bytes(input: &[u8]) -> Result<Vec<u8>, String> {
    unsafe {
        let mut compressor: COMPRESSOR_HANDLE = std::ptr::null_mut();
        if CreateCompressor(COMPRESS_ALGORITHM_XPRESS_HUFF, std::ptr::null(), &mut compressor) == 0 {
            return Err(format!("CreateCompressor failed: {}", GetLastError()));
        }

        let mut compressed_size: usize = 0;
        let _ = Compress(
            compressor,
            input.as_ptr() as *const std::ffi::c_void,
            input.len(),
            std::ptr::null_mut(),
            0,
            &mut compressed_size,
        );
        let mut out = vec![0u8; compressed_size.max(input.len() + 256)];
        let ok = Compress(
            compressor,
            input.as_ptr() as *const std::ffi::c_void,
            input.len(),
            out.as_mut_ptr() as *mut std::ffi::c_void,
            out.len(),
            &mut compressed_size,
        );
        let err = GetLastError();
        CloseCompressor(compressor);
        if ok == 0 {
            return Err(format!("Compress failed: {}", err));
        }
        out.truncate(compressed_size);
        Ok(out)
    }
}

fn decompress_bytes(compressed: &[u8], expected_len: usize) -> Result<Vec<u8>, String> {
    unsafe {
        let mut decompressor: COMPRESSOR_HANDLE = std::ptr::null_mut();
        if CreateDecompressor(COMPRESS_ALGORITHM_XPRESS_HUFF, std::ptr::null(), &mut decompressor) == 0 {
            return Err(format!("CreateDecompressor failed: {}", GetLastError()));
        }
        let mut out = vec![0u8; expected_len];
        let mut actual_len: usize = 0;
        let ok = Decompress(
            decompressor,
            compressed.as_ptr() as *const std::ffi::c_void,
            compressed.len(),
            out.as_mut_ptr() as *mut std::ffi::c_void,
            out.len(),
            &mut actual_len,
        );
        let err = GetLastError();
        CloseDecompressor(decompressor);
        if ok == 0 {
            return Err(format!("Decompress failed: {}", err));
        }
        out.truncate(actual_len);
        Ok(out)
    }
}

fn hex_encode(bytes: &[u8]) -> String {
    let mut s = String::with_capacity(bytes.len() * 2);
    for b in bytes {
        use std::fmt::Write;
        let _ = write!(s, "{:02x}", b);
    }
    s
}

pub fn save_snapshot(vault_dir: &Path, snapshot_id: &str, payload: &[u8]) -> Result<String, String> {
    if snapshot_id.is_empty()
        || !snapshot_id
            .chars()
            .all(|c| c.is_ascii_alphanumeric() || c == '-' || c == '_')
    {
        return Err("Invalid snapshot_id".to_string());
    }

    fs::create_dir_all(vault_dir).map_err(|e| format!("create_dir_all: {}", e))?;
    let digest = sha256(payload)?;
    let compressed = compress_bytes(payload)?;

    let mut blob = Vec::with_capacity(4 + 8 + 32 + compressed.len());
    blob.extend_from_slice(MAGIC);
    blob.extend_from_slice(&(payload.len() as u64).to_le_bytes());
    blob.extend_from_slice(&digest);
    blob.extend_from_slice(&compressed);

    let file_path = vault_dir.join(format!("{}.fovault", snapshot_id));
    fs::write(&file_path, &blob).map_err(|e| format!("write failed: {}", e))?;

    Ok(format!(
        "{{\"ok\":true,\"snapshotId\":{},\"path\":{},\"uncompressedBytes\":{},\"compressedBytes\":{},\"sha256\":{}}}",
        json_escape(snapshot_id),
        json_escape(&file_path.to_string_lossy()),
        payload.len(),
        blob.len(),
        json_escape(&hex_encode(&digest))
    ))
}

pub fn load_snapshot(vault_dir: &Path, snapshot_id: &str) -> Result<String, String> {
    if snapshot_id.is_empty()
        || !snapshot_id
            .chars()
            .all(|c| c.is_ascii_alphanumeric() || c == '-' || c == '_')
    {
        return Err("Invalid snapshot_id".to_string());
    }
    let file_path = vault_dir.join(format!("{}.fovault", snapshot_id));
    let blob = fs::read(&file_path).map_err(|e| format!("read failed: {}", e))?;
    if blob.len() < 44 || &blob[0..4] != MAGIC {
        return Err("Corrupt vault file: invalid header".to_string());
    }

    let expected_len = u64::from_le_bytes(blob[4..12].try_into().unwrap()) as usize;
    let expected_hash = &blob[12..44];
    let compressed = &blob[44..];

    let uncompressed = decompress_bytes(compressed, expected_len)?;
    let actual_hash = sha256(&uncompressed)?;
    if actual_hash != expected_hash {
        return Err("Vault integrity check failed: SHA-256 mismatch".to_string());
    }

    String::from_utf8(uncompressed).map_err(|e| format!("UTF-8 decode error: {}", e))
}

pub fn list_snapshots_json(vault_dir: &Path) -> String {
    let entries = match fs::read_dir(vault_dir) {
        Ok(e) => e,
        Err(_) => return "[]".to_string(),
    };
    let mut items = Vec::new();
    for entry in entries.flatten() {
        let path = entry.path();
        if path.extension().and_then(|s| s.to_str()) != Some("fovault") {
            continue;
        }
        let id = path
            .file_stem()
            .and_then(|s| s.to_str())
            .unwrap_or("")
            .to_string();
        let size = entry.metadata().map(|m| m.len()).unwrap_or(0);
        let modified_secs = entry
            .metadata()
            .and_then(|m| m.modified())
            .ok()
            .and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok())
            .map(|d| d.as_secs())
            .unwrap_or(0);
        items.push((
            modified_secs,
            format!(
                "{{\"snapshotId\":{},\"compressedBytes\":{},\"modifiedEpoch\":{}}}",
                json_escape(&id),
                size,
                modified_secs
            ),
        ));
    }
    items.sort_by(|a, b| b.0.cmp(&a.0));
    let out: Vec<String> = items.into_iter().map(|(_, s)| s).collect();
    format!("[{}]", out.join(","))
}
