// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;

namespace Dualsmith.Core.History;

/// <summary>Stores history.json with one entry per controller.</summary>
public sealed class HistoryStore
{
    private const int SaveAfterMs = 5000;

    private readonly string _path;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, PadHistory> _all = [];
    private Timer? _timer;

    /// <summary>Read-only: the file belongs to another process.</summary>
    internal bool IsCopy { get; init; }

    public HistoryStore(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path))
            {
                _all = JsonSerializer.Deserialize(File.ReadAllText(path), AppJson.Default.DictionaryStringPadHistory)
                    ?? [];
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Once("History", ex);
            // The copy is only for troubleshooting.
            try { File.Copy(path, path + ".broken", true); } catch { }
        }
    }

    public PadHistory Get(string key)
    {
        lock (_lock)
        {
            if (!_all.TryGetValue(key, out var h))
            {
                _all[key] = h = new PadHistory();
            }

            return h;
        }
    }

    public void Save()
    {
        if (IsCopy) return;

        lock (_lock)
        {
            _timer ??= new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(SaveAfterMs, Timeout.Infinite);
        }
    }

    public void SaveNow()
    {
        if (IsCopy) return;

        try
        {
            lock (_lock)
            {
                if (_all.Count == 0) return;
                SafeFile.Write(_path, JsonSerializer.Serialize(_all, AppJson.Default.DictionaryStringPadHistory));
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Saving the history", ex);
        }
    }
}
