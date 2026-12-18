// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Security.Cryptography;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class DriverInstallerTests
{
    private static readonly byte[] Setup = [1, 2, 3];
    private const string Id = "{9C581C76-2D68-40F8-AA6F-94D3C5215C05}";
    private int _runs;
    private string? _product = Id;
    private bool _released;

    private DriverInstaller Installer(Func<int> run, byte[]? served = null, bool ready = true) => new(
        new DriverPackage(
            "Test", "", 1, Convert.ToHexString(MD5.HashData(Setup)), Convert.ToHexString(SHA256.HashData(Setup))),
        () => Task.FromResult(served ?? Setup),
        path =>
        {
            _runs++;
            Assert.Equal(Setup, File.ReadAllBytes(path));
            // Locked while the installer is running.
            Assert.ThrowsAny<IOException>(() => File.WriteAllBytes(path, [9]));

            return run();
        }, () => ready, new DriverRemoval(() => _product, () => _released = true, id =>
        {
            Assert.True(_released);
            Assert.Equal(_product, id);
            return run();
        }));

    [Fact]
    public async Task InstallsVerifiedFile()
    {
        var installer = Installer(() => 0);
        var steps = new List<InstallStep>();
        installer.Changed += () => steps.Add(installer.Step);
        await installer.Install();
        Assert.Equal([InstallStep.Downloading, InstallStep.Installing, InstallStep.Done], steps);
        Assert.Equal(1, _runs);
    }

    /// <summary>The user removed HidHide, but it keeps running until Windows restarts.</summary>
    [Fact]
    public void RemovedDriverIsNotInstalled()
    {
        const string error = "emulation.HidHideWaitsForRestart";
        var drivers = new DriversViewModel(Installer(() => 0), true, Installer(() => 0), error, []);

        Assert.Equal((false, error), (drivers.CanHide, drivers.HidingNote));
        Assert.Equal((false, true), (drivers.All[1].IsInstalled, drivers.All[1].WaitsForRestart));
    }

    [Fact]
    public async Task RejectsUnknownFile()
    {
        var installer = Installer(() => 0, [1, 2, 4]);
        await installer.Install();
        Assert.Equal(
            (InstallStep.Failed, "emulation.TheDownloadedFileIsDifferent", 0),
            (installer.Step, installer.Message, _runs));
    }

    [Fact]
    public async Task CanRetryAfterCancel()
    {
        var refuse = true;
        var installer = Installer(() => refuse ? throw new Win32Exception(1223) : 0);
        await installer.Install();
        Assert.Equal(
            (InstallStep.Failed, "emulation.TheInstallationWasCanceled"), (installer.Step, installer.Message));
        refuse = false;
        await installer.Install();
        Assert.Equal((InstallStep.Done, ""), (installer.Step, installer.Message));
    }

    [Theory]
    [InlineData(0, InstallStep.Done, "")]
    [InlineData(1605, InstallStep.Done, "")]
    [InlineData(1602, InstallStep.Failed, "emulation.TheRemovalWasCanceled")]
    [InlineData(3010, InstallStep.Failed, "emulation.RestartWindowsToFinishRemoval")]
    public async Task RemovesDriver(int code, InstallStep step, string message)
    {
        var installer = Installer(() => code);
        await installer.Remove();
        Assert.Equal((step, message), (installer.Step, installer.Message));
    }

    [Fact]
    public async Task KeepsDriverIfRemovalFails()
    {
        _product = null;
        var installer = Installer(() => throw new InvalidOperationException());
        await installer.Remove();
        Assert.Equal(
            (InstallStep.Failed, "emulation.TheDriverIsNotInTheList", false),
            (installer.Step, installer.Message, _released));
    }

    [Fact]
    public void FindsInstalledDriver()
    {
        const string other = "{11111111-2222-3333-4444-555555555555}";
        DriverRemoval.Entry[] programs =
        [
            new(Id, "HidHide Tools", "Somebody else", ""),
            new(
                "HidHide 1.5.230",
                "HidHide",
                "Nefarius Software Solutions e.U.",
                $"\"C:\\x.exe\" /x {other} & evil.exe"),
            new(Id, "Other Driver", "Nefarius Software Solutions e.U.", "anything"),
        ];
        Assert.Equal(Id, DriverRemoval.Find(programs, "Another name", "Other Driver"));
        Assert.Equal(other, DriverRemoval.Find(programs, "HidHide"));
        Assert.Null(DriverRemoval.Find(programs, "DS4Windows"));
    }

    [Fact]
    public async Task ReportsFailedInstaller()
    {
        var installer = Installer(() => 1603);
        await installer.Install();
        Assert.Equal(InstallStep.Failed, installer.Step);
        Assert.Contains("1603", installer.Message);
    }

    [Fact]
    public async Task RequestsRestart()
    {
        var installer = Installer(() => 3010, ready: false);
        await installer.Install();
        Assert.Equal((InstallStep.Failed, "emulation.RestartWindowsToFinish"), (installer.Step, installer.Message));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\USBip\\unins000.exe\" /LOG", true)] // as written by the installer
    [InlineData("\"C:\\Program Files\\USBip\\unins000.exe\"", true)]
    [InlineData("C:\\Program Files\\USBip\\unins001.exe", true)]
    [InlineData("\"C:\\Program Files\\USBip\\other.exe\" \"C:\\Program Files\\USBip\\unins000.exe\"", false)]
    [InlineData("\"C:\\Program Files\\..\\Temp\\unins000.exe\" /LOG", false)]
    [InlineData("\"C:\\Users\\Public\\unins000.exe\"", false)]
    [InlineData("", false)]
    public void ParsesUninstallCommand(string command, bool found)
    {
        var entry = new DriverRemoval.Entry(
            "{199505b0-b93d-4521-a8c7-897818e0205a}_is1", "USBip 0.9.8.1", "usbip-win2", command);
        var path = DriverRemoval.FindUsbIp([entry], @"C:\Program Files");
        Assert.Equal(found, path != null);

        if (found)
        {
            Assert.Matches(@"^C:\\Program Files\\USBip\\unins\d{3}\.exe$", path);
        }

        Assert.Null(DriverRemoval.FindUsbIp([entry with { Key = "Other_is1" }], @"C:\Program Files"));
    }
}
