using System;
using System.Runtime.InteropServices;

namespace Renderite.Godot.Source.Desktop;

/// <summary>
/// The parts of DXGI and Direct3D 11 that are needed to see what's on a display (Desktop Duplication API). Everything here is COM,
/// which gets called through the tables of function pointers that its objects start with
/// </summary>
public static unsafe class Dxgi
{
    public const int WaitTimeout = unchecked((int)0x887A0027);
    public const int Bgra8 = 87;

    public static readonly Guid Factory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    public static readonly Guid Output1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    public static readonly Guid Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [DllImport("dxgi")]
    public static extern int CreateDXGIFactory1(in Guid id, out IntPtr factory);
    [DllImport("d3d11")]
    public static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint featureLevelCount,
        uint sdkVersion, out IntPtr device, IntPtr featureLevel, out IntPtr context);

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct OutputDescription
    {
        public fixed char DeviceName[32];
        public Rect Desktop;
        public int AttachedToDesktop;
        /// <summary>
        /// 0 or 1 is not rotated, 2 to 4 are 90 to 270 degrees
        /// </summary>
        public int Rotation;
        public IntPtr Monitor;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct FrameInfo
    {
        /// <summary>
        /// 0 if only the cursor changed
        /// </summary>
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public int PointerX;
        public int PointerY;
        public int PointerVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MoveRect
    {
        public int SourceX;
        public int SourceY;
        public Rect Destination;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct TextureDescription
    {
        public uint Width, Height, MipLevels, ArraySize;
        public int Format;
        public uint SampleCount, SampleQuality;
        public int Usage;
        public uint BindFlags, CpuAccessFlags, MiscFlags;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MappedTexture
    {
        public IntPtr Data;
        public uint RowPitch;
        public uint DepthPitch;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct Box
    {
        public uint Left, Top, Front, Right, Bottom, Back;
    }

    private static void* Method(IntPtr instance, int index) => (*(void***)instance)[index];

    public static int QueryInterface(IntPtr instance, in Guid id, out IntPtr result)
    {
        fixed (Guid* pointer = &id)
        fixed (IntPtr* resultPointer = &result)
            return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Method(instance, 0))(instance, pointer, resultPointer);
    }
    public static void Release(ref IntPtr instance)
    {
        if (instance != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Method(instance, 2))(instance);
        instance = IntPtr.Zero;
    }

    /// <summary>
    /// Fails when there are no more
    /// </summary>
    public static int EnumAdapters(IntPtr factory, uint index, out IntPtr adapter)
    {
        fixed (IntPtr* result = &adapter) return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Method(factory, 12))(factory, index, result);
    }
    public static int EnumOutputs(IntPtr adapter, uint index, out IntPtr output)
    {
        fixed (IntPtr* result = &output) return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Method(adapter, 7))(adapter, index, result);
    }
    public static int GetDescription(IntPtr output, out OutputDescription description)
    {
        fixed (OutputDescription* result = &description) return ((delegate* unmanaged[Stdcall]<IntPtr, OutputDescription*, int>)Method(output, 7))(output, result);
    }
    public static int DuplicateOutput(IntPtr output1, IntPtr device, out IntPtr duplication)
    {
        fixed (IntPtr* result = &duplication) return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Method(output1, 22))(output1, device, result);
    }

    public static int AcquireNextFrame(IntPtr duplication, uint milliseconds, out FrameInfo info, out IntPtr resource)
    {
        fixed (FrameInfo* infoPointer = &info)
        fixed (IntPtr* result = &resource)
            return ((delegate* unmanaged[Stdcall]<IntPtr, uint, FrameInfo*, IntPtr*, int>)Method(duplication, 8))(duplication, milliseconds, infoPointer, result);
    }
    /// <param name="size">In bytes, becomes how many of them are used</param>
    public static int GetFrameDirtyRects(IntPtr duplication, ref uint size, Rect* rects)
    {
        fixed (uint* sizePointer = &size)
            return ((delegate* unmanaged[Stdcall]<IntPtr, uint, Rect*, uint*, int>)Method(duplication, 9))(duplication, size, rects, sizePointer);
    }
    public static int GetFrameMoveRects(IntPtr duplication, ref uint size, MoveRect* rects)
    {
        fixed (uint* sizePointer = &size)
            return ((delegate* unmanaged[Stdcall]<IntPtr, uint, MoveRect*, uint*, int>)Method(duplication, 10))(duplication, size, rects, sizePointer);
    }
    public static int ReleaseFrame(IntPtr duplication) => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Method(duplication, 14))(duplication);

    public static int CreateTexture2D(IntPtr device, in TextureDescription description, out IntPtr texture)
    {
        fixed (TextureDescription* pointer = &description)
        fixed (IntPtr* result = &texture)
            return ((delegate* unmanaged[Stdcall]<IntPtr, TextureDescription*, IntPtr, IntPtr*, int>)Method(device, 5))(device, pointer, IntPtr.Zero, result);
    }
    public static void GetTextureDescription(IntPtr texture, out TextureDescription description)
    {
        fixed (TextureDescription* result = &description) ((delegate* unmanaged[Stdcall]<IntPtr, TextureDescription*, void>)Method(texture, 10))(texture, result);
    }
    /// <summary>
    /// Waits until earlier copies to the texture are finished
    /// </summary>
    public static int MapForReading(IntPtr context, IntPtr texture, out MappedTexture mapped)
    {
        fixed (MappedTexture* result = &mapped)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, MappedTexture*, int>)Method(context, 14))(context, texture, 0, 1, 0, result);
    }
    public static void Unmap(IntPtr context, IntPtr texture) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Method(context, 15))(context, texture, 0);
    /// <summary>
    /// Copies some rows to the same place in another texture
    /// </summary>
    public static void CopyRows(IntPtr context, IntPtr destination, IntPtr source, int width, int start, int end)
    {
        var box = new Box { Left = 0, Top = (uint)start, Front = 0, Right = (uint)width, Bottom = (uint)end, Back = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, Box*, void>)Method(context, 46))(context, destination, 0, 0, (uint)start, 0, source, 0, &box);
    }
}
