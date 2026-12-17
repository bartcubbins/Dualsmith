// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;
using Dualsmith.Core.Background;

namespace Dualsmith.Core.Settings;

/// <summary>Settings in memory, saved with a delay through <see cref="SettingsFolder"/>.</summary>
public sealed class SettingsStore
{
    private readonly SettingsFolder _files;
    private readonly object _lock = new();
    // Lock order: always before the settings lock.
    private readonly object _fileLock = new();
    private Timer? _saveTimer;

    public AppSettings Settings { get; private set; } = new();
    /// <summary>Data folder of the app.</summary>
    public string Folder { get; }

    /// <summary>First start without existing settings.</summary>
    public bool IsNew { get; private set; }

    /// <summary>Overrides the data folder, for testing without touching the real settings.</summary>
    public static string? CustomFolder { get; } =
        Environment.GetEnvironmentVariable("DUALSMITH_DATA") is { Length: > 0 } f
            ? f
            : null;

    // The settings in memory must no longer be written.
    private bool _keepFiles;

    public static string UsualFolder => CustomFolder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dualsmith");

    public SettingsStore() : this(UsualFolder) { }

    public SettingsStore(string folder)
    {
        Directory.CreateDirectory(folder);
        Folder = folder;
        _files = new SettingsFolder(folder);
        IsNew = !_files.Exists;

        try
        {
            Settings = _files.Read();
        }
        catch (Exception ex)
        {
            // Skip saving once rather than lose everything.
            ErrorLog.Once("Settings", ex);
            _keepFiles = true;
        }
    }

    private readonly Action? _saveElsewhere;
    private readonly Action<AppSettings?>? _replaceElsewhere;
    private long _mark;

    /// <summary>For a process that does not own the files and only holds a copy.</summary>
    internal SettingsStore(
        string folder, AppSettings settings, bool isNew, Action save, Action<AppSettings?> replace)
    {
        Folder = folder;
        _files = new SettingsFolder(folder);
        _keepFiles = true;
        (Settings, IsNew) = (settings, isNew);
        (_saveElsewhere, _replaceElsewhere) = (save, replace);
    }

    /// <summary>Changes with every save.</summary>
    internal long Mark => Interlocked.Read(ref _mark);

    /// <summary>Snapshot of all settings, see <see cref="SettingsPatch"/>.</summary>
    internal JsonObject Copy()
    {
        for (var attempt = 1;; attempt++)
        {
            try
            {
                lock (_lock)
                {
                    return SettingsPatch.Read(Settings);
                }
            }
            catch (InvalidOperationException) when (attempt < 5)
            {
                // A list was modified during serialisation.
                Thread.Sleep(5);
            }
        }
    }

    /// <summary>Applies changes made by another process.</summary>
    internal void Merge(JsonObject patch)
    {
        lock (_lock)
        {
            SettingsPatch.ApplyTo(patch, Settings);
        }
    }

    /// <summary>Throws if a required part is missing.</summary>
    public static void PrepareAll(AppSettings s)
    {
        foreach (var p in s.Profiles.Values)
        {
            Prepare(p);
        }

        if (s.Remote is not { Phones: not null } || s.Overlay is null || s.OwnSkins is null)
        {
            throw new InvalidDataException();
        }
    }

    /// <summary>Prepares a loaded profile for use.</summary>
    public static void Prepare(DeviceProfile p)
    {
        // The active game is not known yet and will activate its profile again. Otherwise the last emulation type is
        // kept.
        GameProfiles.Activate(p, "");
        p.Emulation.Normalize();
        p.Shortcuts.Normalize();

        foreach (var g in p.Games)
        {
            g.Settings.Emulation.Normalize();
        }
    }

    public DeviceProfile GetProfile(string key)
    {
        lock (_lock)
        {
            if (!Settings.Profiles.TryGetValue(key, out var p))
            {
                p = new DeviceProfile { Name = key };
                Settings.Profiles[key] = p;
                Interlocked.Increment(ref _mark);
            }

            return p;
        }
    }

    /// <summary>Saves after 500 ms, so that dragging a slider does not write every step.</summary>
    public void Save()
    {
        Interlocked.Increment(ref _mark);
        if (_saveElsewhere != null)
        {
            _saveElsewhere();
            return;
        }

        lock (_lock)
        {
            _saveTimer ??= new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
            _saveTimer.Change(500, Timeout.Infinite);
        }
    }

    public void RemoveProfiles(Func<string, bool> which)
    {
        lock (_lock)
        {
            string[] keys = [.. Settings.Profiles.Keys.Where(which)];
            foreach (var key in keys)
            {
                Settings.Profiles.Remove(key);
            }

            if (keys.Length == 0) return;
        }

        Save();
    }

    /// <summary>
    /// Replaces all settings, null resets them. The app must be restarted, since much of it keeps references to the old
    /// ones. The previous settings are kept as "settings-before.json", which can be imported.
    /// </summary>
    public void Replace(AppSettings? settings)
    {
        if (_replaceElsewhere != null)
        {
            _replaceElsewhere(settings);
            return;
        }

        lock (_fileLock)
        {
            SaveNow();
            _keepFiles = true;

            if (_files.Exists)
            {
                SettingsFile.Write(Path.Combine(Folder, "settings-before.json"), _files.Read());
            }

            if (settings == null)
            {
                // The next start shows the first-run wizard again.
                _files.Clear();
            }
            else
            {
                _files.Write(SettingsFolder.Split(settings));
            }
        }
    }

    public void SaveNow()
    {
        lock (_fileLock)
        {
            for (var attempt = 1; !_keepFiles; attempt++)
            {
                try
                {
                    IReadOnlyList<(string, string)> files;
                    lock (_lock)
                    {
                        files = SettingsFolder.Split(Settings);
                    }

                    _files.Write(files);
                    return;
                }
                catch (Exception ex)
                {
                    // A list was modified during serialisation, or another program has locked the file.
                    if (attempt == 5)
                    {
                        ErrorLog.Once("Saving the settings", ex);
                        return;
                    }

                    Thread.Sleep(30);
                }
            }
        }
    }
}
