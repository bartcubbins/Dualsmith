// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>
/// Finds programs by their processes. Wayland does not expose the active window, so a game counts as active for as long
/// as it runs.
/// </summary>
/// <param name="processes">Path of /proc.</param>
internal sealed class RunningPrograms(string processes = "/proc") : IPrograms
{
    // A process with one of these files open is using the GPU.
    private static readonly string[] Graphics = ["/dev/dri/", "/dev/nvidia"];

    // These use the GPU too, but are not games: parts of the desktop and Wine helpers.
    private static readonly string[] NoGames =
    [
        "gnome-shell", "plasmashell", "kwin_x11", "kwin_wayland", "Xorg", "Xwayland", "xdg-desktop-portal", "mutter",
        "explorer.exe", "steamwebhelper"
    ];

    /// <summary>The game started most recently, as launchers often stay open.</summary>
    public FrontProgram GetForeground(IReadOnlyList<GameProfile> games)
    {
        if (games.All(g => g.Programs.Count == 0)) return default;

        return GetProcesses()
            .Select(id => new FrontProgram(id, Path.GetFileName(GetFile(id))))
            .Where(p => GameProfiles.For(games, p.Name) != null)
            .OrderByDescending(p => GetStart(p.Process))
            .FirstOrDefault();
    }

    public bool IsRunning(int id) => GetCommand(id) != "";

    public int? InFront => GetOwner(FrontWindow.Process);

    /// <summary>Process of the window for <see cref="IPrograms.InFront"/>.</summary>
    public int? GetOwner(int process)
    {
        if (process == 0) return 0;

        var file = GetFile(process);
        if (file == Environment.ProcessPath) return null;

        return NoGames.Contains(Path.GetFileName(file)) ? 0 : process;
    }

    /// <summary>Whether a process is the program itself or one of its descendants.</summary>
    public bool IsPartOf(int process, int program)
    {
        const int parent = 1, system = 1;
        while (process > system && process != program)
        {
            process = (int)GetNumber(process, parent);
        }

        return process == program;
    }

    public List<(string Program, string Title, string File)> Open() =>
    [
        .. GetProcesses()
            .Where(id => id != Environment.ProcessId && Draws(id))
            .OrderByDescending(GetStart)
            .Select(GetFile)
            .Select(file => (Program: Path.GetFileName(file), Title: Path.GetFileNameWithoutExtension(file), file))
            .Where(p => p.Program != "" && !NoGames.Contains(p.Program))
            .DistinctBy(p => p.Program)
    ];

    private IEnumerable<int> GetProcesses() => Directory.EnumerateDirectories(processes)
        .Select(folder => int.TryParse(Path.GetFileName(folder), out var id) ? id : 0)
        .Where(id => id > 0);

    // The path of the executable. For Windows games this is the .exe, not Wine.
    private string GetFile(int id)
    {
        var command = GetCommand(id);
        if (command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return command.Replace('\\', '/');
        }

        // Some programs change their command line, but the path of the executable is only readable by its owner.
        // Appended when an update has replaced the file of a running program.
        const string removed = " (deleted)";
        var file = GetLink($"{processes}/{id}/exe") ?? command;
        return file.EndsWith(removed) ? file[..^removed.Length] : file;
    }

    // The command without its arguments. Empty if the process has exited.
    private string GetCommand(int id)
    {
        try
        {
            var all = File.ReadAllText($"{processes}/{id}/cmdline");
            var end = all.IndexOf('\0');
            return end < 0 ? all : all[..end];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    // In clock ticks since boot.
    private long GetStart(int id) => GetNumber(id, 19);

    // Place: index of the field, starting with the program name.
    private long GetNumber(int id, int place)
    {
        try
        {
            // The name is in parentheses and may itself contain spaces and parentheses.
            var all = File.ReadAllText($"{processes}/{id}/stat");
            var fields = all[(all.LastIndexOf(')') + 2)..].Split(' ');

            return long.Parse(fields[place]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private bool Draws(int id)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries($"{processes}/{id}/fd")
                .Any(file => GetLink(file) is { } target && Graphics.Any(target.StartsWith));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Owned by another user, or already exited.
            return false;
        }
    }

    private static string? GetLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
