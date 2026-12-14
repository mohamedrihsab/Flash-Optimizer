#![allow(non_camel_case_types, non_snake_case)]

use std::env;
use std::ffi::c_void;
use std::fs;
use std::path::Path;

type BOOL = i32;
type DWORD = u32;
type COMPRESSOR_HANDLE = *mut c_void;
const COMPRESS_ALGORITHM_XPRESS_HUFF: DWORD = 3;

#[link(name = "cabinet")]
extern "system" {
    fn CreateCompressor(
        Algorithm: DWORD,
        AllocationRoutines: *const c_void,
        CompressorHandle: *mut COMPRESSOR_HANDLE,
    ) -> BOOL;
    fn Compress(
        CompressorHandle: COMPRESSOR_HANDLE,
        UncompressedData: *const c_void,
        UncompressedDataSize: usize,
        CompressedBuffer: *mut c_void,
        CompressedBufferSize: usize,
        CompressedDataSize: *mut usize,
    ) -> BOOL;
    fn CloseCompressor(CompressorHandle: COMPRESSOR_HANDLE) -> BOOL;
}

fn compress_bytes(input: &[u8]) -> Vec<u8> {
    if input.is_empty() {
        return Vec::new();
    }
    unsafe {
        let mut h: COMPRESSOR_HANDLE = std::ptr::null_mut();
        assert!(CreateCompressor(COMPRESS_ALGORITHM_XPRESS_HUFF, std::ptr::null(), &mut h) != 0);
        let mut out_len: usize = 0;
        let _ = Compress(
            h,
            input.as_ptr() as *const c_void,
            input.len(),
            std::ptr::null_mut(),
            0,
            &mut out_len,
        );
        let mut out = vec![0u8; out_len.max(input.len() + 256)];
        let ok = Compress(
            h,
            input.as_ptr() as *const c_void,
            input.len(),
            out.as_mut_ptr() as *mut c_void,
            out.len(),
            &mut out_len,
        );
        CloseCompressor(h);
        assert!(ok != 0, "Win32 Compress failed");
        out.truncate(out_len);
        out
    }
}

fn main() {
    let args: Vec<String> = env::args().skip(1).collect();
    if args.len() < 2 {
        eprintln!("Usage: fluidopt-pack <output_payload.bin> <file1> [file2 ...]");
        std::process::exit(2);
    }

    let out_path = Path::new(&args[0]);
    let inputs = &args[1..];

    let mut files: Vec<(String, Vec<u8>)> = Vec::new();
    for p_str in inputs {
        let p = Path::new(p_str);
        let name = p
            .file_name()
            .and_then(|n| n.to_str())
            .expect("Invalid file name")
            .to_string();
        let data = fs::read(p).unwrap_or_else(|e| panic!("Failed reading {}: {}", p_str, e));
        files.push((name, data));
    }

    let mut archive = Vec::new();
    archive.extend_from_slice(b"FLPK");
    archive.extend_from_slice(&(files.len() as u32).to_le_bytes());

    let mut total_raw = 0usize;
    for (name, raw) in &files {
        total_raw += raw.len();
        let comp = compress_bytes(raw);
        let name_bytes = name.as_bytes();
        archive.extend_from_slice(&(name_bytes.len() as u16).to_le_bytes());
        archive.extend_from_slice(name_bytes);
        archive.extend_from_slice(&(raw.len() as u64).to_le_bytes());
        archive.extend_from_slice(&(comp.len() as u64).to_le_bytes());
        archive.extend_from_slice(&comp);
    }

    fs::write(out_path, &archive).expect("Failed to write payload.bin");
    println!(
        "Packed {} files ({} bytes raw -> {} bytes compressed) into {}",
        files.len(),
        total_raw,
        archive.len(),
        out_path.display()
    );
}
