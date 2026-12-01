using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] internal static extern int SetWindowLong(IntPtr hwnd, int index, int style);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}

internal sealed partial class Controller
{
    private HwndSource? hotkeys;
    private readonly Dictionary<int, Action> bindings = new();
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public bool CanStartWithWindows => !portable && !smoke;
    public bool AutoStart
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("SenkifyMH") is string; }
    }

    public void SetAutoStart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue("SenkifyMH", $"\"{Environment.ProcessPath}\" --background", RegistryValueKind.String);
            else key.DeleteValue("SenkifyMH", false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { Report(Caption("Could not change Windows startup.", "Не удалось изменить автозапуск Windows.")); }
    }

    public void ApplyOverlaySettings()
    {
        MarkDirty();
        overlay.Rebuild();
    }

    private void RegisterHotkeys()
    {
        hotkeys = new HwndSource(new HwndSourceParameters("SenkifyMH shortcuts") { ParentWindow = new IntPtr(-3) });
        hotkeys.AddHook(ReceiveHotkey);
        Add(0x20, ToggleTransport); Add(0x25, () => MoveTransport(-1)); Add(0x27, () => MoveTransport(1));
        Add(0x48, ToggleOverlay); Add(0x44, () => { if (!OverlayShown) ToggleOverlay(); overlay.ToggleExpanded(); }); Add(0x4D, OpenMain);
        Add(0x4C, () => { Settings.ClickThrough = !Settings.ClickThrough; SettingsChanged(true); });
        Add(0xB3, ToggleTransport, false); Add(0xB1, () => MoveTransport(-1), false); Add(0xB0, () => MoveTransport(1), false);

        void Add(uint key, Action action, bool modifiers = true)
        {
            var id = (int)key;
            if (Native.RegisterHotKey(hotkeys.Handle, id, modifiers ? 0x4003u : 0x4000u, key)) bindings.Add(id, action);
        }
    }

    private IntPtr ReceiveHotkey(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
    {
        if (message == 0x0312 && bindings.TryGetValue(wparam.ToInt32(), out var action)) { handled = true; action(); }
        return IntPtr.Zero;
    }

    private void RemoveHotkeys()
    {
        if (hotkeys is null) return;
        foreach (var id in bindings.Keys) Native.UnregisterHotKey(hotkeys.Handle, id);
        hotkeys.Dispose();
        hotkeys = null;
    }
}
