using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Renderite.Shared;

namespace Renderite.Godot.Source.Desktop;

/// <summary>
/// Which displays there are. In the same order as in unity, because people save the index of the one they want to see
/// </summary>
public sealed unsafe class DisplayList : IDisposable
{
    public class Display
    {
        /// <summary>
        /// Like \\.\DISPLAY1
        /// </summary>
        public string Name;
        public uint Adapter;
        public uint Output;
        public DisplayState State;
    }

    private readonly Action<string> _log;
    private readonly ManualResetEventSlim _stop = new(false);
    private volatile List<Display> _displays = [];
    /// <summary>
    /// A new list when something changes. Empty where it isn't supported
    /// </summary>
    public IReadOnlyList<Display> Displays => _displays;

    public DisplayList(Action<string> log)
    {
        _log = log;
        if (OperatingSystem.IsWindows()) new Thread(Run) { IsBackground = true, Name = "Display list" }.Start();
    }
    public void Dispose() => _stop.Set();

    private void Run()
    {
        string last = null;
        try
        {
            do
            {
                //asking DXGI again takes long and wakes up every graphics card, so only do that when something changed
                var layout = GetLayout();
                if (layout == last) continue;
                last = layout;
                var displays = Find();
                foreach (var display in displays)
                {
                    var state = display.State;
                    _log($"Display {state.displayIndex}: {display.Name}, {state.resolution.x}x{state.resolution.y} at {state.offset.x},{state.offset.y}, {state.orientation}, primary {state.isPrimary}");
                }
                _displays = displays;
            } while (!_stop.Wait(1000));
        }
        catch (Exception ex)
        {
            _log($"Can't list the displays: {ex.Message}");
        }
    }

    private static List<Display> Find()
    {
        var displays = new List<Display>();
        if (Dxgi.CreateDXGIFactory1(Dxgi.Factory1, out var factory) < 0) return displays;
        for (uint adapterIndex = 0; Dxgi.EnumAdapters(factory, adapterIndex, out var adapter) >= 0; adapterIndex++)
        {
            for (uint outputIndex = 0; Dxgi.EnumOutputs(adapter, outputIndex, out var output) >= 0; outputIndex++)
            {
                if (Dxgi.GetDescription(output, out var description) >= 0)
                {
                    var monitor = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
                    GetMonitorInfo(description.Monitor, ref monitor);
                    //unity doesn't use the scale from the windows settings here, but the real density
                    if (GetDpiForMonitor(description.Monitor, 2, out var dpiX, out var dpiY) < 0) dpiX = dpiY = 0;
                    var desktop = description.Desktop;
                    displays.Add(new Display
                    {
                        Name = new string(description.DeviceName),
                        Adapter = adapterIndex,
                        Output = outputIndex,
                        State = new DisplayState
                        {
                            displayIndex = displays.Count,
                            monitorHandle = (ulong)description.Monitor,
                            resolution = new RenderVector2i(desktop.Right - desktop.Left, desktop.Bottom - desktop.Top),
                            offset = new RenderVector2i(desktop.Left, desktop.Top),
                            refreshRate = -1,
                            orientation = description.Rotation switch
                            {
                                2 => RectOrientation.Clockwise90,
                                3 => RectOrientation.UpsideDown180,
                                4 => RectOrientation.CounterClockwise90,
                                _ => RectOrientation.Default,
                            },
                            dpi = new RenderVector2(dpiX == 0 ? 100 : dpiX, dpiY == 0 ? 100 : dpiY),
                            isPrimary = (monitor.Flags & 1) != 0,
                        },
                    });
                }
                Dxgi.Release(ref output);
            }
            Dxgi.Release(ref adapter);
        }
        Dxgi.Release(ref factory);
        return displays;
    }

    private static string GetLayout()
    {
        var monitors = new List<string>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
            GetMonitorInfo(monitor, ref info);
            var name = new string(info.Name);
            var mode = stackalloc byte[DevModeSize];
            *(ushort*)(mode + 68) = DevModeSize;
            EnumDisplaySettings(name, -1, mode);
            monitors.Add($"{monitor} {name} {info.Monitor.Left} {info.Monitor.Top} {info.Monitor.Right} {info.Monitor.Bottom} {info.Flags} {*(int*)(mode + 84)}"); //orientation
            return true;
        }, IntPtr.Zero);
        return string.Join('\n', monitors.Order());
    }

    /// <summary>
    /// In the same coordinates as the offsets of the displays
    /// </summary>
    public static global::Godot.Vector2 GetCursorPosition() =>
        OperatingSystem.IsWindows() && GetCursorPos(out var position) ? new global::Godot.Vector2(position.x, position.y) : default;
    [DllImport("user32")]
    private static extern bool GetCursorPos(out RenderVector2i position);

    private const int DevModeSize = 220;
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Dxgi.Rect Monitor;
        public Dxgi.Rect Work;
        public uint Flags;
        public fixed char Name[32];
    }
    private delegate bool MonitorCallback(IntPtr monitor, IntPtr context, IntPtr rect, IntPtr data);
    [DllImport("user32")]
    private static extern bool EnumDisplayMonitors(IntPtr context, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string name, int mode, byte* result);
    [DllImport("shcore")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
}
