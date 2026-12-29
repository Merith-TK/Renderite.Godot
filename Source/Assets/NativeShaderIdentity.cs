// NativeShaderIdentity.cs
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, as part of the no-mod shader identity
// experiment. See SHADER_IDENTITY.md in the repo root.
//
// What this file owns:
//   The managed side of the Rust UnityFS parser in
//   native/shader-identity/. The Rust cdylib exports one C function,
//   renderite_shader_identity_resolve(path, out, out_len), returning a
//   tab-separated line: name, container, variant, keywords-present,
//   unity version, detail. This file loads that library if present
//   and parses the line. P/Invoke rather than a GDExtension because
//   the renderer is already a Godot .NET project; see the crate's
//   Cargo.toml for the reasoning.
//
// Where inputs come from:
//   ShaderIdentityResolver passes the bundle path from
//   ShaderUpload.file. The library file is looked for next to the
//   running assembly, in the working directory (project root when run
//   from the editor), and in native/shader-identity/target/release/.
//
// Where outputs go:
//   A NativeIdentity, or null when the library is missing, the bundle
//   cannot be parsed, or anything else goes wrong. Null is normal:
//   the resolver falls through to its strings scan, then to the
//   magenta fallback. This code must never throw into the renderer.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Renderite.Godot.Source;

/// <summary>Identity recovered by the Rust UnityFS parser.</summary>
public sealed class NativeIdentity
{
    public string Name = "";
    public string Container = "";
    public string Variant = "";
    /// <summary>Keywords present in the serialized Shader. Present,
    /// not necessarily enabled; see SHADER_IDENTITY.md.</summary>
    public string[] KeywordsPresent = Array.Empty<string>();
    public string UnityVersion = "";
    public string Detail = "";
}

public static class NativeShaderIdentity
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ResolveFn(IntPtr path, byte[] outBuffer, UIntPtr outLen);

    private static ResolveFn _resolve;
    private static bool _loadAttempted;

    private static string LibraryFileName =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "renderite_shader_identity.dll"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? "librenderite_shader_identity.dylib"
                : "librenderite_shader_identity.so";

    private static ResolveFn Load()
    {
        if (_loadAttempted) return _resolve;
        _loadAttempted = true;
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, LibraryFileName),
            Path.Combine(Environment.CurrentDirectory, LibraryFileName),
            Path.Combine(Environment.CurrentDirectory,
                "native", "shader-identity", "target", "release", LibraryFileName),
            LibraryFileName, // OS loader search path
        };
        foreach (var candidate in candidates)
        {
            try
            {
                if (NativeLibrary.TryLoad(candidate, out var handle) &&
                    NativeLibrary.TryGetExport(handle,
                        "renderite_shader_identity_resolve", out var fn))
                {
                    _resolve = Marshal.GetDelegateForFunctionPointer<ResolveFn>(fn);
                    return _resolve;
                }
            }
            catch
            {
                // Wrong-arch or corrupt library: try the next candidate.
            }
        }
        return null;
    }

    /// <summary>Parse the tab-separated line from the Rust side.
    /// Separate from the P/Invoke so it is unit-testable standalone.</summary>
    public static NativeIdentity ParseLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return null;
        var parts = line.Split('\t');
        if (parts.Length < 6) return null;
        return new NativeIdentity
        {
            Name = parts[0],
            Container = parts[1],
            Variant = parts[2],
            KeywordsPresent = parts[3].Length == 0
                ? Array.Empty<string>()
                : parts[3].Split(','),
            UnityVersion = parts[4],
            Detail = parts[5],
        };
    }

    /// <summary>Resolve a bundle path via the Rust parser, or null.</summary>
    public static NativeIdentity TryResolve(string bundlePath)
    {
        try
        {
            var resolve = Load();
            if (resolve == null || string.IsNullOrWhiteSpace(bundlePath))
                return null;
            var pathPtr = Marshal.StringToCoTaskMemUTF8(bundlePath);
            try
            {
                var needed = resolve(pathPtr, null, UIntPtr.Zero);
                if (needed <= 0) return null;
                var buffer = new byte[needed + 1];
                var written = resolve(pathPtr, buffer, (UIntPtr)buffer.Length);
                if (written <= 0 || written > needed) return null;
                return ParseLine(Encoding.UTF8.GetString(buffer, 0, written));
            }
            finally
            {
                Marshal.FreeCoTaskMem(pathPtr);
            }
        }
        catch
        {
            // Missing library, bad image, anything: identity recovery
            // is best-effort and the fallback shader exists for this.
            return null;
        }
    }
}
