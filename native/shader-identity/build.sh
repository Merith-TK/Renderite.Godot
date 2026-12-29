#!/bin/sh
# Build the shader-identity cdylib and copy it to the repo root,
# where the renderer looks for it. Manual equivalent:
#   cd native/shader-identity && cargo build --release
#   cp target/release/librenderite_shader_identity.so ../..
# Written by Lantern (AI) at Zach's direction.
set -eu
cd "$(dirname "$0")"
cargo build --release
cp target/release/librenderite_shader_identity.so ../..
echo "librenderite_shader_identity.so copied to repo root"
