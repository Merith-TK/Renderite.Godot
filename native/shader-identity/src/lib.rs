//! shader-identity: recover shader identity from a UnityFS bundle
//! (the file an unpatched Resonite host points at in
//! `ShaderUpload.file`). Name/container/variant recover exactly;
//! enabled keywords do not (the bundle lists keywords used, not
//! enabled, and the variant suffix indexes a host-side list).
//! Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

pub mod ffi;
mod serialized;
mod unityfs;

/// Identity recovered from one bundle. Empty fields mean "not found",
/// never an error: the renderer must fall back, not crash.
#[derive(Debug, Default, Clone, PartialEq, Eq)]
pub struct ShaderIdentity {
    /// Shader name stem from the container entry, e.g. "fresnel".
    pub name: String,
    /// Full container entry, e.g.
    /// "assets/staging/2/standalonewindows64/<hash>_00000040/fresnel.shader".
    pub container: String,
    /// Variant suffix if present, e.g. "00000040" (hex variant index).
    pub variant: String,
    /// Keyword strings present in the serialized Shader. Present, not
    /// necessarily enabled; see the module docs.
    pub keywords_present: Vec<String>,
    /// Unity version string from the UnityFS header, e.g. "2019.4.19f1".
    pub unity_version: String,
    /// Human-readable note for the renderer log line.
    pub detail: String,
}

/// Parse bundle bytes into shader identity. Err only for "not a bundle
/// we can read"; a readable bundle with no shader inside is Ok with an
/// empty name, so the caller falls back instead of crashing.
pub fn parse_bundle(data: &[u8]) -> Result<ShaderIdentity, String> {
    let (payload, unity_version) = unityfs::decompress_bundle(data)?;
    Ok(serialized::identity_from_payload(&payload, unity_version))
}

/// Read and parse a bundle file by path.
pub fn parse_bundle_file(path: &std::path::Path) -> Result<ShaderIdentity, String> {
    let data = std::fs::read(path).map_err(|e| format!("read {}: {e}", path.display()))?;
    parse_bundle(&data)
}


#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rejects_non_unityfs() {
        assert!(parse_bundle(b"not a bundle at all").is_err());
        assert!(parse_bundle(b"").is_err());
        assert!(parse_bundle(b"UnityFS\0garbage").is_err());
    }

    #[test]
    fn corrupt_truncated_bundle_fails_gracefully() {
        // Real header shape, truncated before blocks info completes.
        let mut data = b"UnityFS\0".to_vec();
        data.extend_from_slice(&7u32.to_be_bytes());
        data.extend_from_slice(b"5.x.x\0");
        data.extend_from_slice(b"2019.4.19f1\0");
        data.extend_from_slice(&7459i64.to_be_bytes());
        data.extend_from_slice(&65u32.to_be_bytes());
        data.extend_from_slice(&91u32.to_be_bytes());
        data.extend_from_slice(&0x43u32.to_be_bytes());
        assert!(parse_bundle(&data).is_err());
    }
}
