// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Microsoft.Win32;

namespace Dualsmith.Platform;

/// <summary>
/// Silent update using the installer. The installer closes the app, waits for it to exit and starts the new version,
/// see packaging\windows\Dualsmith.iss.
/// </summary>
/// <param name="forAll">Installed for all users, which requires administrator rights.</param>
internal sealed class AppSetup(bool forAll) : IUpdateSetup
{
    private const string Entry =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F1C7E0B-3B5D-4E0B-9C55-0D5A7B1E8A42}_is1";

    private const string TemporaryFolder = "Dualsmith-update-";

    /// <summary>Null for the Store version and for portable copies.</summary>
    public static AppSetup? Find()
    {
        if (StorePackage.IsUsed) return null;

        return IsHere(RegistryHive.CurrentUser) ? new(false)
            : IsHere(RegistryHive.LocalMachine) ? new(true)
            : null;
    }

    // Whether this copy was installed by the installer.
    private static bool IsHere(RegistryHive hive)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var entry = root.OpenSubKey(Entry);
        return entry?.GetValue("InstallLocation") is string folder
            && Path.TrimEndingDirectorySeparator(folder).Equals(
                Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
    }

    public string GetFile(Version version) => $"Dualsmith-Setup-{version}.exe";

    public Task<byte[]> Load(Uri address) => DriverInstaller.Download(address, TimeSpan.FromMinutes(15));

    public async Task<string> Install(byte[] file)
    {
        var folder = Directory.CreateTempSubdirectory(TemporaryFolder);
        var path = Path.Combine(folder.FullName, "setup.exe");
        await File.WriteAllBytesAsync(path, file);

        // Keep the file open until the installer runs, so that it cannot be replaced after the check.
        await using var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var written = new byte[file.Length];
        await hold.ReadExactlyAsync(written);

        if (hold.Length != file.Length || !written.AsSpan().SequenceEqual(file))
        {
            return Loc.T("settings.UpdateIsForeign");
        }

        // Do not elevate, even for an installation for all users: the installer elevates itself and can then still
        // start the app as the original user.
        string[] switches =
        [
            "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", forAll ? "/ALLUSERS" : "/CURRENTUSER", $"/LANG={Loc.Now}",
            "/UPDATE=1"
        ];
        using var setup = Process.Start(new ProcessStartInfo(path, switches) { UseShellExecute = false })!;
        await setup.WaitForExitAsync();

        // Still running, so the installer has failed before closing the app.
        return Loc.F("settings.UpdateNotInstalled", setup.ExitCode);
    }

    /// <summary>Deletes the installer of the last update, which could not be deleted while it was running.</summary>
    public static void CleanUp()
    {
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(Path.GetTempPath(), TemporaryFolder + "*"))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a temporary file, which may still be in use.
        }
    }
}
