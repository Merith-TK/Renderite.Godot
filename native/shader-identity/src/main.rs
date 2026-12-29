//! shader-identity CLI: print the identity recovered from one bundle.
//! AI-written by Lantern at Zach's direction, 2026-12-28.
//!
//! Usage: shader-identity <bundle-path> [more paths...]
//! Exit code 0 when every path parsed (even if no shader was found),
//! 1 when any path could not be read as a UnityFS bundle.

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    if args.is_empty() {
        eprintln!("usage: shader-identity <bundle-path> [more paths...]");
        std::process::exit(2);
    }
    let mut failed = false;
    for path in &args {
        match renderite_shader_identity::parse_bundle_file(std::path::Path::new(path)) {
            Ok(id) => {
                println!("{path}");
                println!("  name:             {}", id.name);
                println!("  container:        {}", id.container);
                println!("  variant:          {}", id.variant);
                println!("  keywords_present: {}", id.keywords_present.join(" "));
                println!("  unity_version:    {}", id.unity_version);
                println!("  detail:           {}", id.detail);
            }
            Err(e) => {
                failed = true;
                println!("{path}");
                println!("  error: {e}");
            }
        }
    }
    if failed {
        std::process::exit(1);
    }
}
