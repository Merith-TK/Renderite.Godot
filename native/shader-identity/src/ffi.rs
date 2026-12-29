//! C ABI for the C# renderer (P/Invoke). AI-written by Lantern at
//! Zach's direction, 2026-12-28. See docs/no-mod-rendering.md.
//!
//! Contract: `renderite_shader_identity_resolve(path, out, out_len)`
//! writes a NUL-terminated, tab-separated line:
//!   name \t container \t variant \t kw1,kw2 \t unity_version \t detail
//! and returns the number of bytes written excluding the NUL, or the
//! number of bytes needed (excluding NUL) when `out` is null or too
//! small, or -1 on any failure. Failure is normal: the caller falls
//! back to the magenta shader. This function never panics across the
//! boundary and never writes past `out_len`. The keywords field is
//! keywords present in the bundle, not enabled; C# ignores it.

use std::ffi::CStr;
use std::os::raw::{c_char, c_int};

#[no_mangle]
pub extern "C" fn renderite_shader_identity_resolve(
    path: *const c_char,
    out: *mut u8,
    out_len: usize,
) -> c_int {
    let result = std::panic::catch_unwind(|| {
        if path.is_null() {
            return -1;
        }
        let path = match unsafe { CStr::from_ptr(path) }.to_str() {
            Ok(p) => p,
            Err(_) => return -1,
        };
        let identity = match crate::parse_bundle_file(std::path::Path::new(path)) {
            Ok(id) => id,
            Err(_) => return -1,
        };
        let line = format!(
            "{}\t{}\t{}\t{}\t{}\t{}",
            identity.name,
            identity.container,
            identity.variant,
            identity.keywords_present.join(","),
            identity.unity_version,
            identity.detail
        );
        let bytes = line.as_bytes();
        if out.is_null() || out_len <= bytes.len() {
            return bytes.len() as c_int;
        }
        unsafe {
            std::ptr::copy_nonoverlapping(bytes.as_ptr(), out, bytes.len());
            *out.add(bytes.len()) = 0;
        }
        bytes.len() as c_int
    });
    result.unwrap_or(-1)
}
