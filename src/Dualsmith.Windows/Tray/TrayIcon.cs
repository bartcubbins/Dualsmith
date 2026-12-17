// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Windows.Graphics;

namespace Dualsmith.Tray;

/// <summary>Tray icon. Runs in the background process without WinUI.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8000 + 1;                                   // WM_APP + 1
    private const uint SettingChange = 0x1A, ContextMenu = 0x7B;                // WM_...
    private const uint Select = 0x400, KeySelect = 0x401;                       // NIN_...
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;         // NIM_...
    private const uint HasMessage = 1, HasIcon = 2, HasTip = 4, ShowTip = 0x80; // NIF_...
    private const int SmallIconWidth = 49, SmallIconHeight = 50;                // SM_CXSMICON, SM_CYSMICON
    private const uint IsIcon = 1, FromFile = 0x10;                             // IMAGE_ICON, LR_LOADFROMFILE
    private const uint ReturnCommand = 0x100, RightButtonToo = 2;               // TPM_...
    private const uint Checked = 8, Separator = 0x800;                          // MF_...
    private const int LongestTip = 127;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconId
    {
        public int Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(
        uint message, ref IconData data);

    [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref IconId id, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImageW(
        IntPtr module, string name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(
        IntPtr menu, uint flags, UIntPtr id, string? text);

    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);

    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(
        IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr parameters);

    private readonly IntPtr _window;
    private readonly string _folder;
    private readonly Func<List<TrayMenuItem?>> _menu;
    private IntPtr _icon;
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private string _tip = "Dualsmith";

    /// <summary>False while there is no taskbar. The icon is added once it appears.</summary>
    public bool IsShown { get; private set; }

    public event Action? Clicked;

    /// <param name="window">Window that receives the messages of the icon.</param>
    /// <param name="folder">Folder with TrayLight.ico and TrayDark.ico.</param>
    /// <param name="menu">
    /// Items of the right click menu, asked for every time it opens. The first one is the default, null is a line
    /// between two groups.
    /// </param>
    public TrayIcon(HiddenWindow window, string folder, Func<List<TrayMenuItem?>> menu)
    {
        (_window, _folder, _menu) = (window.Handle, folder, menu);
        _icon = Load();
        window.MessageReceived += OnMessage;
        Show();
    }

    // A dark icon for a light taskbar and vice versa.
    private IntPtr Load() => LoadImageW(
        IntPtr.Zero,
        Path.Combine(_folder, WindowsPanels.AreLight ? "TrayDark.ico" : "TrayLight.ico"),
        IsIcon,
        GetSystemMetrics(SmallIconWidth),
        GetSystemMetrics(SmallIconHeight),
        FromFile);

    private void Reload()
    {
        var old = _icon;
        _icon = Load();
        var d = Data();

        if (IsShown)
        {
            Shell_NotifyIconW(Modify, ref d);
        }

        DestroyIcon(old);
    }

    public string Tip
    {
        set
        {
            if (value.Length > LongestTip)
            {
                value = value[..LongestTip];
            }

            if (value == _tip) return;

            _tip = value;
            var d = Data();

            if (IsShown)
            {
                Shell_NotifyIconW(Modify, ref d);
            }
        }
    }

    private IconData Data() => new()
    {
        Size = Marshal.SizeOf<IconData>(),
        Window = _window,
        Id = 1,
        Flags = HasMessage | HasIcon | HasTip | ShowTip,
        CallbackMessage = Callback,
        Icon = _icon,
        Tip = _tip,
        Info = "",
        InfoTitle = "",
        Version = 4,
    };

    private void Show()
    {
        var d = Data();
        IsShown = Shell_NotifyIconW(Add, ref d) || Shell_NotifyIconW(Modify, ref d);
        Shell_NotifyIconW(SetVersion, ref d);
    }

    /// <summary>Position of the icon on the screen, in pixels.</summary>
    public RectInt32? Bounds
    {
        get
        {
            var id = new IconId { Size = Marshal.SizeOf<IconId>(), Window = _window, Id = 1 };
            return Shell_NotifyIconGetRect(ref id, out var r) == 0
                ? new RectInt32(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)
                : null;
        }
    }

    private void OnMessage(uint message, nint w, nint l)
    {
        if (message == _taskbarCreated)
        {
            // Explorer has restarted.
            Show();
        }
        else if (message == SettingChange && Marshal.PtrToStringUni(l) == "ImmersiveColorSet")
        {
            // The theme has changed.
            Reload();
        }
        else if (message == Callback)
        {
            // The event is in the low word of lParam, the position in both words of wParam.
            switch ((uint)l & 0xFFFF)
            {
                case Select or KeySelect:
                    Clicked?.Invoke();
                    break;
                // Right click or the menu key.
                case ContextMenu:
                    OpenMenu((short)((long)w & 0xFFFF), (short)((long)w >> 16 & 0xFFFF));
                    break;
            }
        }
    }

    private void OpenMenu(int x, int y)
    {
        var items = _menu();
        var menu = CreatePopupMenu();

        for (var i = 0; i < items.Count; i++)
        {
            var look = items[i] switch
            {
                null => Separator,
                { IsOn: true } => Checked,
                _ => 0u
            };
            // A single & marks an access key.
            AppendMenuW(menu, look, (UIntPtr)(i + 1), items[i]?.Text.Replace("&", "&&"));
        }

        SetMenuDefaultItem(menu, 0, 1);
        // Otherwise the menu does not close when clicking elsewhere.
        SetForegroundWindow(_window);
        var chosen = TrackPopupMenuEx(menu, ReturnCommand | RightButtonToo, x, y, _window, IntPtr.Zero);
        DestroyMenu(menu);

        if (chosen > 0)
        {
            items[chosen - 1]?.Run();
        }
    }

    public void Dispose()
    {
        var d = Data();
        Shell_NotifyIconW(Delete, ref d);
        IsShown = false;
        DestroyIcon(_icon);
    }
}
