// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>
/// Remembers which controllers this app has hidden. HidHide keeps its list forever, so after a crash the uninstaller
/// would otherwise leave them invisible to games.
/// </summary>
public sealed class HiddenPads(IPadHiding driver, string file) : IPadHiding
{
    /// <summary>The uninstaller starts the app with this argument.</summary>
    public const string RevealArgument = "--unhide";

    // Shared by all controllers, because changing the list of the driver means reading and writing it as a whole.
    private readonly Lock _lock = new();

    public static HiddenPads OfThisApp() =>
        new(new HidHide(), Path.Combine(SettingsStore.UsualFolder, "hidden-controllers.txt"));

    public bool IsAvailable(out string error) => driver.IsAvailable(out error);

    public bool Hide(string instanceId, out string error)
    {
        lock (_lock)
        {
            if (!driver.Hide(instanceId, out error)) return false;

            Remember(Read().Append(instanceId));
            return true;
        }
    }

    public bool Unhide(string instanceId)
    {
        lock (_lock)
        {
            if (!driver.Unhide(instanceId)) return false;

            Remember(Read().Where(id => !id.Equals(instanceId, StringComparison.OrdinalIgnoreCase)));
            return true;
        }
    }

    /// <summary>Unhides everything that a previous run has left hidden.</summary>
    public void RevealAll() => Array.ForEach(Read(), id => Unhide(id));

    private string[] Read()
    {
        try
        {
            return File.Exists(file) ? File.ReadAllLines(file) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Once("Hidden controllers", ex);
            return [];
        }
    }

    private void Remember(IEnumerable<string> ids)
    {
        try
        {
            string[] now = [.. ids.Distinct(StringComparer.OrdinalIgnoreCase)];
            if (now.SequenceEqual(Read())) return;

            SafeFile.Write(file, string.Join(Environment.NewLine, now));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The controller itself was hidden or unhidden.
            ErrorLog.Once("Hidden controllers", ex);
        }
    }
}
