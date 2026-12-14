fn main() {
    let target = std::env::var("CARGO_BIN_NAME").unwrap_or_default();
    let manifest_dir = std::env::var("CARGO_MANIFEST_DIR").unwrap();
    println!("cargo:rerun-if-changed=payload.bin");
    println!("cargo:rerun-if-changed=build.rs");

    // Embed UAC requireAdministrator manifest directly via MSVC link.exe
    // Works for FluidOptSetup binary cleanly
    let _ = target;
    let payload_path = std::path::Path::new(&manifest_dir).join("payload.bin");
    if !payload_path.exists() {
        // Ensure initial placeholder exists for fluidopt-pack bootstrap build
        let mut init = Vec::from(*b"FLPK");
        init.extend_from_slice(&0u32.to_le_bytes());
        let _ = std::fs::write(&payload_path, init);
    }

    println!("cargo:rustc-link-arg-bin=FlashOptimizerSetup=/MANIFEST:EMBED");
    println!("cargo:rustc-link-arg-bin=FlashOptimizerSetup=/MANIFESTUAC:level='requireAdministrator' uiAccess='false'");
    println!("cargo:rustc-link-arg-bin=FlashOptimizerSetup=/SUBSYSTEM:WINDOWS");
    println!("cargo:rustc-link-arg-bin=FlashOptimizerSetup=/ENTRY:mainCRTStartup");
}
