// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Dualsmith.Core;
using Microsoft.Win32;

namespace Dualsmith.Platform;

public enum InstallStep { Idle, Downloading, Installing, Removing, Done, Failed }

/// <summary>
/// A specific version of a driver installer that was tested with the app. The size is only used for display.
/// </summary>
/// <param name="Switches">Arguments for a silent installation without a restart.</param>
public sealed record DriverPackage(
    string Name, string Url, int Megabytes, string Md5, string Sha256, string Switches = "/exenoui /qn /norestart")
{
    public string Version { get; init; } = "";

    /// <summary>"owner/name" on GitHub, null if no newer version is expected.</summary>
    public string? Repository { get; init; }

    /// <summary>Part of the product name in the list of installed programs.</summary>
    public string Product { get; init; } = Name;
    public string Publisher { get; init; } = "Nefarius";

    /// <summary>
    /// Virtual USB ports. The protocol depends on the version, so updating it requires changes in
    /// <see cref="UsbIpDriver"/>.
    /// </summary>
    public static readonly DriverPackage UsbIp = new("USBip",
        "https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe", 25,
        "9D3D9D23E592FED4AFAE79D78C763A02", "38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A",
        "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /COMPONENTS=\"main,client\"")
    {
        Version = "0.9.8.1",
        Repository = "vadimgrn/usbip-win2",
        Publisher = "usbip-win2"
    };

    public static readonly DriverPackage HidHide = new("HidHide",
        "https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe", 8,
        "705173711090D36275D62CA7B111BFC3", "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6")
    {
        Version = "1.5.230",
        Repository = "nefarius/HidHide"
    };

    public static readonly DriverPackage[] All = [UsbIp, HidHide];

    /// <summary>
    /// MD5 is shown to the user for comparison, but it is not collision resistant. SHA-256 is what protects the
    /// download.
    /// </summary>
    public bool Matches(byte[] file) =>
        Convert.ToHexString(SHA256.HashData(file)) == Sha256 && Convert.ToHexString(MD5.HashData(file)) == Md5;
}

/// <summary>Uninstalls a driver. Separate for testability.</summary>
/// <param name="Product">Returns the product code of the installed driver, null if there is none.</param>
/// <param name="Release">Releases the driver, because uninstalling it while in use requires a restart.</param>
/// <param name="Run">Uninstalls this product and returns the exit code of Windows Installer.</param>
public sealed partial record DriverRemoval(Func<string?> Product, Action Release, Func<string, int> Run)
{
    public readonly record struct Entry(
        string Key, string Name, string Publisher, string Command, string Version = "");

    [GeneratedRegex(@"\{[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\}")]
    private static partial Regex ProductId();

    /// <summary>
    /// Reads only the product code from the list. The uninstall command stored there is never executed.
    /// </summary>
    public static string? Find(IEnumerable<Entry> programs, params string[] names) => programs
        .Where(p => p.Publisher.Contains("Nefarius", StringComparison.OrdinalIgnoreCase)
            && names.Any(n => p.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
        .Select(p => ProductId().Match(p.Key) is { Success: true } key ? key.Value : ProductId().Match(p.Command).Value)
        .FirstOrDefault(id => id != "");

    /// <summary>Finds the uninstaller of USBip. Accepts only the expected file inside Program Files.</summary>
    public static string? FindUsbIp(IEnumerable<Entry> programs, string programFiles) => programs
        .Where(p => p.Key.Equals("{199505b0-b93d-4521-a8c7-897818e0205a}_is1", StringComparison.OrdinalIgnoreCase))
        .Select(p => GetPath(p.Command))
        .FirstOrDefault(path => Uninstaller().IsMatch(Path.GetFileName(path))
            && Path.GetFullPath(path).Equals(path, StringComparison.OrdinalIgnoreCase)
            && path.StartsWith(programFiles + "\\", StringComparison.OrdinalIgnoreCase));

    // Extracts the path from an uninstall command. Simple switches after it, such as "/LOG", are ignored. With anything
    // else the command is rejected.
    private static string GetPath(string command) =>
        CommandLine().Match(command.Trim()) is { Success: true } m ? m.Groups[1].Value : command.Trim();

    [GeneratedRegex(@"^""([^""]+)""(?:\s+/[A-Za-z]+)*$")]
    private static partial Regex CommandLine();

    [GeneratedRegex(@"^unins\d{3}\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Uninstaller();

    /// <summary>Installed programs, as listed in the Windows settings.</summary>
    public static IEnumerable<Entry> Installed()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var name in list?.GetSubKeyNames() ?? [])
            {
                using var key = list!.OpenSubKey(name);

                string Text(string value) => key?.GetValue(value) as string ?? "";

                yield return new Entry(
                    name, Text("DisplayName"), Text("Publisher"), Text("UninstallString"), Text("DisplayVersion"));
            }
        }
    }

    public static int RunAsAdministrator(string product) =>
        DriverInstaller.RunAsAdministrator(
            Path.Combine(Environment.SystemDirectory, "msiexec.exe"), $"/x {product} /qn /norestart");
}

/// <summary>
/// Downloads a driver installer and runs it as administrator. Only runs files that match the hashes stored in the app.
/// </summary>
public sealed class DriverInstaller(
    DriverPackage package, Func<Task<byte[]>> download, Func<string, int> run, Func<bool> ready, DriverRemoval removal)
{
    // Windows Installer.
    private const int Canceled = 1602, RestartStarted = 1641, RestartNeeded = 3010;
    private const int NotInstalled = 1605;
    // The UAC prompt was declined.
    private const int RefusedByUser = 1223;

    private int _running;

    public DriverInstaller(DriverPackage package, Func<bool> ready, Action release, params string[] names)
        : this(
            package,
            ready,
            new DriverRemoval(
                () => DriverRemoval.Find(DriverRemoval.Installed(), names),
                release,
                DriverRemoval.RunAsAdministrator)) { }

    public DriverInstaller(DriverPackage package, Func<bool> ready, DriverRemoval removal)
        : this(
            package,
            () => Download(new(package.Url), TimeSpan.FromMinutes(3)),
            path => RunAsAdministrator(path, package.Switches),
            ready,
            removal) { }

    /// <summary>For USBip, which has its own uninstaller.</summary>
    public static DriverInstaller UsbIp(Func<bool> ready, Action release) =>
        new(DriverPackage.UsbIp, ready, new DriverRemoval(
            () => DriverRemoval.FindUsbIp(
                DriverRemoval.Installed(), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
            release,
            path =>
            {
                var code = RunAsAdministrator(path, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
                for (var i = 0; code == 0 && i < 20 && ready(); i++)
                {
                    Thread.Sleep(250);
                }

                return code == 0 && ready() ? RestartNeeded : code;
            }));

    public DriverPackage Package => package;

    public InstallStep Step { get; private set; }

    /// <summary>Error message or remaining steps.</summary>
    public string Message { get; private set; } = "";

    public bool IsBusy => Step is InstallStep.Downloading or InstallStep.Installing or InstallStep.Removing;

    /// <summary>Raised on any thread.</summary>
    public event Action? Changed;

    /// <summary>Does nothing if an installation is already running.</summary>
    public async Task Install()
    {
        // Not offered in the Store version. This is a safeguard for future callers.
        if (StorePackage.HasStoreRules || Interlocked.Exchange(ref _running, 1) == 1) return;

        try
        {
            Set(InstallStep.Downloading);
            byte[] file;

            try
            {
                file = await Task.Run(download);
            }
            catch (Exception ex)
            {
                Set(InstallStep.Failed, Loc.F("emulation.TheDownloadFailed", ex.Message));
                return;
            }

            if (!package.Matches(file))
            {
                Set(InstallStep.Failed, "emulation.TheDownloadedFileIsDifferent");
                return;
            }

            Set(InstallStep.Installing);
            var (step, message) = await Task.Run(() => Start(file));
            Set(step, message);
        }
        catch (Exception ex)
        {
            Set(InstallStep.Failed, ex.Message);
        }
        finally
        {
            _running = 0;
        }
    }

    /// <summary>Uninstalls the driver. Does nothing if an operation is already running.</summary>
    public async Task Remove()
    {
        if (StorePackage.HasStoreRules || Interlocked.Exchange(ref _running, 1) == 1) return;

        try
        {
            Set(InstallStep.Removing);
            var (step, message) = await Task.Run(() =>
            {
                if (removal.Product() is not { } product)
                {
                    return (InstallStep.Failed, "emulation.TheDriverIsNotInTheList");
                }

                removal.Release();
                return RunElevated(() => removal.Run(product)) switch
                {
                    0 or NotInstalled => (InstallStep.Done, ""),
                    Canceled => (InstallStep.Failed, "emulation.TheRemovalWasCanceled"),
                    RestartNeeded or RestartStarted => (InstallStep.Failed, "emulation.RestartWindowsToFinishRemoval"),
                    var code => (InstallStep.Failed, Loc.F("emulation.TheRemovalFailed", code)),
                };
            });
            Set(step, message);
        }
        catch (Exception ex)
        {
            Set(InstallStep.Failed, ex.Message);
        }
        finally
        {
            _running = 0;
        }
    }

    private static int RunElevated(Func<int> run)
    {
        try
        {
            return run();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == RefusedByUser)
        {
            return Canceled;
        }
    }

    private (InstallStep, string) Start(byte[] file)
    {
        var folder = Directory.CreateTempSubdirectory("Dualsmith-");
        try
        {
            var path = Path.Combine(folder.FullName, "setup.exe");
            File.WriteAllBytes(path, file);
            int code;

            // Keep the file open until the end, so that it cannot be replaced after the check.
            using (var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (Convert.ToHexString(SHA256.HashData(hold)) != package.Sha256)
                {
                    return (InstallStep.Failed, "emulation.TheDownloadedFileIsDifferent");
                }

                code = RunElevated(() => run(path));
            }

            if (code == Canceled)
            {
                return (InstallStep.Failed, "emulation.TheInstallationWasCanceled");
            }

            if (code is not (0 or RestartNeeded or RestartStarted))
            {
                return (InstallStep.Failed, Loc.F("emulation.TheInstallationFailed", code));
            }

            if (code != 0) return (InstallStep.Failed, "emulation.RestartWindowsToFinish");

            // Windows needs a moment to start the new device.
            for (var i = 0; i < 20; i++)
            {
                if (ready()) return (InstallStep.Done, "");
                Thread.Sleep(250);
            }

            return (InstallStep.Failed, "emulation.RestartWindowsToFinish");
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception)
            {
                // Only a temporary file.
            }
        }
    }

    private void Set(InstallStep step, string message = "")
    {
        Step = step;
        Message = message;

        if (step != InstallStep.Downloading)
        {
            Journal.Note($"Driver {package.Name}: {step}{(message == "" ? "" : $", {message}")}");
        }

        Changed?.Invoke();
    }

    /// <summary>Uses the HTTP client of Windows, because the one of .NET adds 3 MB to the executable.</summary>
    internal static async Task<byte[]> Download(Uri address, TimeSpan patience)
    {
        using var client = new Windows.Web.Http.HttpClient();
        using var limit = new CancellationTokenSource(patience);
        var file = await client.GetBufferAsync(address).AsTask(limit.Token);

        return file.ToArray();
    }

    /// <summary>Installers get the same switches as in winget. Never restarts Windows automatically.</summary>
    internal static int RunAsAdministrator(string path, string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true, Verb = "runas" })
                      ?? throw new InvalidOperationException(path);
        p.WaitForExit();
        return p.ExitCode;
    }
}
