// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace Dualsmith.Core;

/// <summary>
/// Logs important events to events.log: connections, emulation, installations. Lines are buffered and written at most
/// once every ten minutes, to spare the disk.
/// </summary>
public sealed class Journal(Func<string?> folder, Func<DateTime> now, int saveAfterMs = 10 * 60_000)
{
    // A loose cable can reconnect constantly.
    private const int MaxWaiting = 300;

    private static readonly LogFile Log = new("events.log", 100_000, "\n");
    private static readonly Journal Usual = new(() => ErrorLog.Folder, () => DateTime.Now);

    private readonly Lock _lock = new();
    private readonly List<string> _waiting = [];
    private Timer? _timer;
    private int _left;

    /// <summary>Always in English and without personal data, because problem reports include the last lines.</summary>
    public static void Note(string text)
    {
        if (Elsewhere is { } other)
        {
            other.Note(text);
        }
        else
        {
            Usual.Add(text);
        }
    }

    /// <summary>Set if another process writes the file, to keep the lines in order.</summary>
    internal static (Action<string> Note, Func<string> Last)? Elsewhere { get; set; }

    public static void SaveNow() => Usual.Save();
    public static string ReadTail() => Elsewhere is { } other ? other.Last() : Usual.ReadTail();

    public void Add(string text)
    {
        if (folder() == null) return;

        lock (_lock)
        {
            if (_waiting.Count >= MaxWaiting)
            {
                _left++;
                return;
            }

            _waiting.Add(string.Create(
                CultureInfo.InvariantCulture, $"{now():yyyy-MM-dd HH:mm:ss} {text.ReplaceLineEndings(" ").Trim()}"));
            // The timer is already running.
            if (_waiting.Count > 1) return;

            _timer ??= new Timer(_ => Save(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(saveAfterMs, Timeout.Infinite);
        }
    }

    /// <summary>Flushes pending lines. Called on exit and after a crash, otherwise by a timer.</summary>
    public void Save()
    {
        lock (_lock)
        {
            if (_waiting.Count == 0 || folder() is not { } to) return;

            if (_left > 0)
            {
                _waiting.Add($"... and {_left} more");
            }

            try
            {
                Log.Append(to, string.Join("\n", _waiting) + "\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not essential.
            }

            _waiting.Clear();
            _left = 0;
        }
    }

    /// <summary>Last lines for a problem report.</summary>
    public string ReadTail(int lines = 60)
    {
        if (folder() is not { } from) return "";

        Save();
        try
        {
            var file = Path.Combine(from, "events.log");
            lock (_lock)
            {
                return File.Exists(file) ? string.Join("\n", File.ReadLines(file).TakeLast(lines)) : "";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }
}
