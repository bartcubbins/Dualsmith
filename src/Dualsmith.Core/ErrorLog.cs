// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Writes errors.log to the settings folder. It is never sent automatically.</summary>
public static class ErrorLog
{
    private const int MaxKinds = 200;

    private static readonly LogFile Log = new("errors.log", 200_000, "\n\n");
    private static readonly Lock Lock = new();
    private static readonly HashSet<string> Seen = [];

    /// <summary>Null disables logging, for example in tests.</summary>
    public static string? Folder { get; set; }

    /// <summary>Call first in every process.</summary>
    public static void Initialize()
    {
        Folder = SettingsStore.UsualFolder;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Once("Background", e.Exception);
    }

    public static void Write(Exception? ex, string where = "")
    {
        if (Folder is not { } folder) return;

        try
        {
            lock (Lock)
            {
                var version = typeof(ErrorLog).Assembly.GetName().Version?.ToString(3);
                Log.Append(folder, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {version} {where} {ex}\n\n");
            }
        }
        catch
        {
            // There is no other way to report it.
        }

        Journal.Note($"Error: {where} {ex?.GetType().Name}: {ex?.Message}");
        if (where == "")
        {
            // The app is about to end.
            Journal.SaveNow();
        }
    }

    /// <summary>End of the log for a problem report, empty if there were no errors.</summary>
    public static string ReadTail(int letters = 20_000)
    {
        if (Folder is not { } folder) return "";

        try
        {
            string text;
            lock (Lock)
            {
                text = File.Exists(Path.Combine(folder, "errors.log"))
                    ? File.ReadAllText(Path.Combine(folder, "errors.log")).ReplaceLineEndings("\n").Trim()
                    : "";
            }

            return Log.ReadTail(text, letters).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }

    /// <summary>Logs a non-fatal error once per run, as it may occur many times a second.</summary>
    public static void Once(string where, Exception ex)
    {
        Debug.WriteLine($"{where}: {ex}");
        lock (Lock)
        {
            if (Seen.Count >= MaxKinds || !Seen.Add($"{where} {ex.GetType()} {ex.Message}"))
            {
                return;
            }
        }

        Write(ex, where);
    }
}
