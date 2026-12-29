// NativeShaderIdentity: managed side of the Rust UnityFS parser in
// native/shader-identity/. Loads the cdylib if present and parses its
// tab-separated identity line (FFI contract: ffi.rs header). Null is
// normal (missing library, unreadable bundle); never throws.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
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
    public string UnityVersion = "";
    public string Detail = "";
}

public static class NativeShaderIdentity
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ResolveFn(IntPtr path, byte[] outBuffer, UIntPtr outLen);

    private static ResolveFn _resolve;
    private static bool _loadAttempted;

    /// <summary>True once the cdylib loaded; triggers the load attempt.</summary>
    public static bool LibraryAvailable => Load() != null;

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
    /// Field 4 (keywords present) is part of the wire format but is
    /// not consumed: present is not enabled, so it is never applied.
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
