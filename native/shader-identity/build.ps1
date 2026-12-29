# Build the shader-identity cdylib and copy it to the repo root,
# where the renderer looks for it. Manual equivalent:
#   cd native\shader-identity; cargo build --release
#   copy target\release\renderite_shader_identity.dll ..\..\
# Written by Lantern (AI) at Zach's direction.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
cargo build --release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item target\release\renderite_shader_identity.dll ..\..\
Write-Host "renderite_shader_identity.dll copied to repo root"
