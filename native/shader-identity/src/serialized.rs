//! Serialized-file identity extraction from decompressed bundle
//! payload: container entry, name stem, variant suffix, keyword
//! strings present. Written by Lantern (AI) at Zach's direction;
//! see docs/no-mod-rendering.md in the repo root.

use crate::ShaderIdentity;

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
pub(crate) fn variant_suffix(text: &str) -> String {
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
pub(crate) fn identity_from_payload(payload: &[u8], unity_version: String) -> ShaderIdentity {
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


#[cfg(test)]
mod tests {
    use super::*;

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
}
