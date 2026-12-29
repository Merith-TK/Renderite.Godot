//! shader-identity: recover shader identity from a UnityFS bundle.
//!
//! AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
//! direction, 2026-12-28, brute-force experiment. See SHADER_IDENTITY.md
//! in the repo root.
//!
//! What this file owns:
//!   Parsing a UnityFS AssetBundle (the file an unpatched Resonite host
//!   points at in `ShaderUpload.file`), decompressing its blocks, and
//!   extracting shader identity from the serialized file inside:
//!   container entry (`.../<name>.shader`), shader name stem, variant
//!   suffix, and keyword strings present in the serialized Shader.
//!
//! Where inputs come from:
//!   Raw bundle bytes. The C# renderer reads the cache path Resonite
//!   sent and passes the path through the C ABI in `ffi.rs`; the CLI in
//!   `main.rs` passes a file path for receipts.
//!
//! Where outputs go:
//!   `ShaderIdentity` here; tab-separated text across the C ABI;
//!   `ShaderIdentityResolver.cs` maps the name onto
//!   `Resources/Shaders/<name>.gdshader` or the magenta fallback.
//!
//! Honest limits (verified against a real Resonite cache bundle,
//! 2026-12-28, see SHADER_IDENTITY.md):
//!   - Name/container/variant: recoverable exactly.
//!   - Enabled keywords: NOT recoverable from the bundle alone. The
//!     serialized Shader lists keywords it uses, not which variant
//!     keywords are enabled; the variant suffix (e.g. `_00000040`) is
//!     an index into the shader metadata's UniqueKeywords list, which
//!     lives host-side. So keywords here are "present", never applied
//!     as #defines by default.

pub mod ffi;

use std::io::Read;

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

/// Keyword universe for the present-keywords scan. Seeded from the
/// PBSMetallic metadata example in WRITING_SHADERS.md plus common
/// Unity/Resonite keywords. Reporting only.
const KNOWN_KEYWORDS: &[&str] = &[
    "_NORMALMAP",
    "_ALPHATEST_ON",
    "_ALPHABLEND_ON",
    "_ALPHAPREMULTIPLY_ON",
    "_EMISSION",
    "_METALLICGLOSSMAP",
    "_DETAIL_MULX2",
    "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A",
    "_SPECULARHIGHLIGHTS_OFF",
    "_GLOSSYREFLECTIONS_OFF",
    "_PARALLAXMAP",
    "_SPECULAR_SETUP",
    "_GLOSSINESS_FROM_METALLIC",
    "_DETAIL_SCALED",
    "_RECTCLIP",
    "_CLIPPING",
    "_ZWRITE_ON",
    "INSTANCING_ON",
    "UNITY_SINGLE_PASS_STEREO",
];

const MAX_BUNDLE_BYTES: usize = 64 * 1024 * 1024;
const MAX_DECOMPRESSED_BYTES: usize = 256 * 1024 * 1024;

struct Reader<'a> {
    data: &'a [u8],
    pos: usize,
}

impl<'a> Reader<'a> {
    fn new(data: &'a [u8]) -> Self {
        Self { data, pos: 0 }
    }
    fn take(&mut self, n: usize) -> Result<&'a [u8], String> {
        let end = self.pos.checked_add(n).ok_or("overflow")?;
        let slice = self.data.get(self.pos..end).ok_or("unexpected end of data")?;
        self.pos = end;
        Ok(slice)
    }
    fn u32_be(&mut self) -> Result<u32, String> {
        Ok(u32::from_be_bytes(self.take(4)?.try_into().unwrap()))
    }
    fn i64_be(&mut self) -> Result<i64, String> {
        Ok(i64::from_be_bytes(self.take(8)?.try_into().unwrap()))
    }
    fn u16_be(&mut self) -> Result<u16, String> {
        Ok(u16::from_be_bytes(self.take(2)?.try_into().unwrap()))
    }
    fn cstr(&mut self) -> Result<String, String> {
        let start = self.pos;
        while *self.data.get(self.pos).ok_or("unterminated string")? != 0 {
            self.pos += 1;
        }
        let s = String::from_utf8_lossy(&self.data[start..self.pos]).into_owned();
        self.pos += 1; // NUL
        Ok(s)
    }
    fn align16(&mut self) {
        self.pos = (self.pos + 15) & !15;
    }
}

/// Unity compression type, low 6 bits of the flags fields.
/// 0 = none, 1 = LZMA, 2 = LZ4, 3 = LZ4HC (same block format as LZ4).
fn decompress(kind: u32, src: &[u8], uncompressed_size: usize) -> Result<Vec<u8>, String> {
    if uncompressed_size > MAX_DECOMPRESSED_BYTES {
        return Err(format!("decompressed size {uncompressed_size} over cap"));
    }
    match kind {
        0 => {
            if src.len() != uncompressed_size {
                return Err("uncompressed block size mismatch".into());
            }
            Ok(src.to_vec())
        }
        1 => {
            // Unity LZMA block: 5-byte props+dict header, then a raw
            // LZMA1 stream with no uncompressed-size field (the size
            // comes from the block table).
            if src.len() < 5 {
                return Err("LZMA block too short".into());
            }
            let props = src[0];
            let dict_size = u32::from_le_bytes(src[1..5].try_into().unwrap());
            let mut reader = lzma_rust2::LzmaReader::new_with_props(
                &src[5..],
                uncompressed_size as u64,
                props,
                dict_size,
                None,
            )
            .map_err(|e| format!("LZMA init: {e:?}"))?;
            let mut out = Vec::with_capacity(uncompressed_size);
            reader
                .by_ref()
                .take(uncompressed_size as u64 + 1)
                .read_to_end(&mut out)
                .map_err(|e| format!("LZMA decode: {e:?}"))?;
            if out.len() != uncompressed_size {
                return Err(format!(
                    "LZMA decoded {} bytes, expected {uncompressed_size}",
                    out.len()
                ));
            }
            Ok(out)
        }
        2 | 3 => lz4_flex::block::decompress(src, uncompressed_size)
            .map_err(|e| format!("LZ4 decode: {e:?}")),
        other => Err(format!("unknown Unity compression type {other}")),
    }
}

struct Block {
    uncompressed: usize,
    compressed: usize,
    flags: u16,
}

/// Parse a UnityFS bundle and return the concatenated decompressed
/// node data (the serialized file) plus the header Unity version.
///
/// Format (verified against a real Resonite cache bundle):
///   "UnityFS\0" u32be version, cstr unityVersion, cstr unityRevision,
///   i64be totalSize, u32be compressedBlocksInfoSize,
///   u32be uncompressedBlocksInfoSize, u32be flags.
///   Header is padded to a 16-byte boundary (version 7).
///   Blocks info (compressed per flags & 0x3f; flag 0x40 = blocks and
///   directory info combined, 0x80 = blocks info at end of file):
///   16-byte hash, i32be blockCount, per block u32be uncompressed,
///   u32be compressed, u16be flags; i32be nodeCount, per node i64be
///   offset, i64be size, u32be flags, cstr path.
///   Then the data blocks back to back.
fn decompress_bundle(data: &[u8]) -> Result<(Vec<u8>, String), String> {
    if data.len() > MAX_BUNDLE_BYTES {
        return Err("bundle over size cap".into());
    }
    let mut r = Reader::new(data);
    let signature = r.cstr()?;
    if signature != "UnityFS" {
        return Err(format!("not a UnityFS bundle (signature {signature:?})"));
    }
    let version = r.u32_be()?;
    let _unity_version_short = r.cstr()?;
    let unity_version = r.cstr()?;
    let _total_size = r.i64_be()?;
    let blocks_info_compressed = r.u32_be()? as usize;
    let blocks_info_uncompressed = r.u32_be()? as usize;
    let flags = r.u32_be()?;
    if version >= 7 {
        r.align16();
    }
    let blocks_info_at_end = flags & 0x80 != 0;
    let blocks_info_src = if blocks_info_at_end {
        let start = data
            .len()
            .checked_sub(blocks_info_compressed)
            .ok_or("blocks info past end of file")?;
        &data[start..]
    } else {
        r.take(blocks_info_compressed)?
    };
    let blocks_info = decompress(flags & 0x3f, blocks_info_src, blocks_info_uncompressed)?;
    let data_start = r.pos;

    let mut br = Reader::new(&blocks_info);
    br.take(16)?; // uncompressed-data hash, not verified (brute force)
    let block_count = br.u32_be()? as usize;
    if block_count > 4096 {
        return Err("implausible block count".into());
    }
    let mut blocks = Vec::with_capacity(block_count);
    for _ in 0..block_count {
        blocks.push(Block {
            uncompressed: br.u32_be()? as usize,
            compressed: br.u32_be()? as usize,
            flags: br.u16_be()?,
        });
    }
    // Node table is parsed for validation; identity extraction scans
    // the whole decompressed payload, so node offsets are not needed.
    let node_count = br.u32_be()? as usize;
    if node_count > 4096 {
        return Err("implausible node count".into());
    }
    for _ in 0..node_count {
        let _offset = br.i64_be()?;
        let _size = br.i64_be()?;
        let _node_flags = br.u32_be()?;
        let _path = br.cstr()?;
    }

    let mut out = Vec::new();
    let mut pos = data_start;
    for block in &blocks {
        let end = pos
            .checked_add(block.compressed)
            .ok_or("block past end of file")?;
        let src = data.get(pos..end).ok_or("block past end of file")?;
        let chunk = decompress((block.flags & 0x3f) as u32, src, block.uncompressed)?;
        out.extend_from_slice(&chunk);
        if out.len() > MAX_DECOMPRESSED_BYTES {
            return Err("decompressed payload over cap".into());
        }
        pos = end;
    }
    Ok((out, unity_version))
}

/// Printable-ASCII runs, newline-joined. Serialized Unity data stores
/// container paths and names as plain strings once decompressed.
fn ascii_strings(data: &[u8]) -> Vec<String> {
    let mut strings = Vec::new();
    let mut run: Vec<u8> = Vec::new();
    for &b in data.iter().chain(std::iter::once(&0)) {
        if (0x20..0x7f).contains(&b) {
            run.push(b);
        } else {
            if run.len() >= 4 {
                strings.push(String::from_utf8_lossy(&run).into_owned());
            }
            run.clear();
        }
    }
    strings
}

/// Variant suffix from a container path segment or asset name like
/// "..._00000040" (8 hex digits). Empty when absent.
fn variant_suffix(text: &str) -> String {
    for segment in text.split(['/', '\\']) {
        if let Some((_, suffix)) = segment.rsplit_once('_') {
            let suffix = suffix.trim_end_matches(".shader");
            if suffix.len() == 8 && suffix.chars().all(|c| c.is_ascii_hexdigit()) {
                return suffix.to_ascii_lowercase();
            }
        }
    }
    String::new()
}

/// Extract identity from decompressed serialized-file bytes.
fn identity_from_payload(payload: &[u8], unity_version: String) -> ShaderIdentity {
    let strings = ascii_strings(payload);
    let mut identity = ShaderIdentity {
        unity_version,
        ..Default::default()
    };

    // Container entry: a string ending in .shader, preferring one that
    // looks like an asset path. This is the m_Container filename the
    // Unity renderer and Renderide route on.
    let mut container = String::new();
    for s in &strings {
        let lower = s.to_ascii_lowercase();
        if lower.ends_with(".shader") && s.len() > ".shader".len() {
            if s.contains('/') || container.is_empty() {
                container = s.clone();
            }
            if s.contains('/') {
                break;
            }
        }
    }
    if !container.is_empty() {
        let leaf = container.rsplit(['/', '\\']).next().unwrap_or(&container);
        identity.name = leaf
            .trim_end_matches(".shader")
            .trim_end_matches(".Shader")
            .to_string();
        identity.variant = variant_suffix(&container);
        identity.container = container;
        identity.detail = "container entry in decompressed UnityFS payload".into();
    } else {
        // Fallback: ShaderLab declaration, Shader "<name>".
        for s in &strings {
            if let Some(rest) = s.strip_prefix("Shader \"") {
                if let Some(end) = rest.find('"') {
                    let full = &rest[..end];
                    identity.name = full.rsplit('/').next().unwrap_or(full).to_string();
                    identity.detail = "ShaderLab name in decompressed UnityFS payload".into();
                    break;
                }
            }
        }
        if identity.name.is_empty() {
            identity.detail = "no .shader container entry in decompressed payload".into();
        }
    }
    if identity.variant.is_empty() {
        // Asset name string like "Fresnel_00000040" also carries it.
        for s in &strings {
            let v = variant_suffix(s);
            if !v.is_empty() && s.to_ascii_lowercase().contains(&identity.name.to_ascii_lowercase())
            {
                identity.variant = v;
                break;
            }
        }
    }

    let joined = strings.join("\n");
    identity.keywords_present = KNOWN_KEYWORDS
        .iter()
        .filter(|kw| {
            joined.match_indices(**kw).any(|(i, _)| {
                let before_ok = i == 0
                    || !joined.as_bytes()[i - 1].is_ascii_alphanumeric()
                        && joined.as_bytes()[i - 1] != b'_';
                let after = i + kw.len();
                let after_ok = after >= joined.len()
                    || !joined.as_bytes()[after].is_ascii_alphanumeric()
                        && joined.as_bytes()[after] != b'_';
                before_ok && after_ok
            })
        })
        .map(|kw| kw.to_string())
        .collect();
    identity
}

/// Parse bundle bytes into shader identity. Err only for "not a bundle
/// we can read"; a readable bundle with no shader inside is Ok with an
/// empty name, so the caller falls back instead of crashing.
pub fn parse_bundle(data: &[u8]) -> Result<ShaderIdentity, String> {
    let (payload, unity_version) = decompress_bundle(data)?;
    Ok(identity_from_payload(&payload, unity_version))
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
    fn variant_suffix_extraction() {
        assert_eq!(
            variant_suffix("assets/staging/2/standalonewindows64/abc_00000040/fresnel.shader"),
            "00000040"
        );
        assert_eq!(variant_suffix("Fresnel_00000040"), "00000040");
        assert_eq!(variant_suffix("ui_unlit.shader"), "");
    }

    #[test]
    fn identity_from_synthetic_payload() {
        let payload = b"\x00\x01assets/x/ui_unlit.shader\x00Shader \"UI/Unlit\"\x00_NORMALMAP\x00";
        let id = identity_from_payload(payload, "2019.4.19f1".into());
        assert_eq!(id.name, "ui_unlit");
        assert_eq!(id.keywords_present, vec!["_NORMALMAP".to_string()]);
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
