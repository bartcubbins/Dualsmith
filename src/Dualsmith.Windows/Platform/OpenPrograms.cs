// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>Finds running programs by their windows.</summary>
internal sealed class OpenPrograms : IPrograms
{
    private const uint QueryLimited = 0x1000;
    private const uint StillActive = 259;

    private delegate bool WindowFound(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowFound found, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowExW(
        IntPtr parent, IntPtr after, string type, string? title);

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(
        IntPtr window, char[] text, int length);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(
        uint access, bool inherit, int process);

    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out uint code);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(
        IntPtr process, uint flags, char[] name, ref int length);

    public FrontProgram GetForeground(IReadOnlyList<GameProfile> games) =>
        GetForegroundWindow() is var w && w != 0 ? Program(w) : default;

    private static readonly string OfWindows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\";

    public int? InFront
    {
        get
        {
            // Store apps are hosted in a window of ApplicationFrameHost.
            var window = GetForegroundWindow();
            var inside = window == 0 ? 0 : FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null);
            GetWindowThreadProcessId(inside != 0 ? inside : window, out var id);

            // Protected processes, such as some games, do not reveal their path.
            var file = GetFile(id);
            if (IsThisApp(file)) return null;

            return file.StartsWith(OfWindows, StringComparison.OrdinalIgnoreCase) ? 0 : id;
        }
    }

    private static bool IsThisApp(string file) =>
        file.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    private static FrontProgram Program(IntPtr window) =>
        GetFile(window, out var id) is { Length: > 0 } file ? new(id, Path.GetFileName(file)) : default;

    // The full path of the program that owns the window. Empty for this app, or if it cannot be determined.
    private static string GetFile(IntPtr window, out int id)
    {
        GetWindowThreadProcessId(window, out id);
        var file = GetFile(id);
        return IsThisApp(file) ? "" : file;
    }

    /// <summary>Full path of the program, empty if it cannot be determined.</summary>
    public static string GetFile(int id)
    {
        if (id == 0) return "";

        var process = OpenProcess(QueryLimited, false, id);
        if (process == 0) return "";

        try
        {
            var name = new char[1024];
            var length = name.Length;
            return QueryFullProcessImageNameW(process, 0, name, ref length) ? new string(name, 0, length) : "";
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public bool IsRunning(int id)
    {
        var process = OpenProcess(QueryLimited, false, id);
        if (process == 0) return false;

        try
        {
            return GetExitCodeProcess(process, out var code) && code == StillActive;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public List<(string Program, string Title, string File)> Open()
    {
        var all = new List<(string Program, string Title, string File)>();
        EnumWindows((w, _) =>
        {
            var text = new char[200];
            if (!IsWindowVisible(w) || GetWindowTextW(w, text, text.Length) is not (> 0 and var length))
            {
                return true;
            }

            var file = GetFile(w, out int _);
            var name = Path.GetFileName(file);
            // Some system processes have invisible windows with titles.
            if (name == ""
                || name.ToLowerInvariant() is "explorer.exe" or "textinputhost.exe" or "applicationframehost.exe"
                    or "systemsettings.exe" or "shellexperiencehost.exe")
            {
                return true;
            }

            all.Add((name, new string(text, 0, length), file));
            return true;
        }, 0);
        return [.. all
            .DistinctBy(p => p.Program, StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase)];
    }
}
