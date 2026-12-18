// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Installs or removes a driver, with progress and download source. Continues if the page is closed.</summary>
public sealed partial class DriverInstallPanel : UserControl
{
    private DriverRow? _driver;

    /// <summary>The driver was installed or removed.</summary>
    public event Action<DriverRow>? Done;

    public DriverInstallPanel()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (_driver == null) return;

            _driver.Installer.Changed += OnChanged;
            WindowsDrivers.Versions.Changed += OnVersions;
            Show();
        };
        Unloaded += (_, _) =>
        {
            if (_driver != null)
            {
                _driver.Installer.Changed -= OnChanged;
                WindowsDrivers.Versions.Changed -= OnVersions;
            }
        };
    }

    /// <summary>Set once before the panel is loaded.</summary>
    public DriverRow? Driver
    {
        get => _driver;
        set
        {
            _driver = value;
            if (value == null) return;

            var package = value.Installer.Package;
            Action.Content = value.IsInstalled ? Loc.F("emulation.RemoveTheDriver", value.Name) : value.InstallText;
            Action.Visibility = VisibleIf.Not(value.WaitsForRestart);
            Source.Visibility = VisibleIf.Not(value.IsInstalled || value.WaitsForRestart);
            Address.Text = package.Url;
            Link.NavigateUri = new Uri(package.Url);
            Checksum.Text = $"MD5 {package.Md5}";
            ShowVersion();
            Show();
        }
    }

    private async void InstallOrRemove(object sender, RoutedEventArgs e)
    {
        if (_driver is not { } d) return;

        if (!d.IsInstalled)
        {
            var isAgreed = d.Warning == ""
                || await this.Confirm(
                    Loc.F("emulation.InstallTheDriverQuestion", d.Name), d.Warning, "emulation.Install");
            if (isAgreed)
            {
                await d.Installer.Install();
            }

            return;
        }

        var text = Loc.T("emulation.OtherProgramsMayUseTheDriver") + (d.Warning == "" ? "" : "\n\n" + Loc.T(d.Warning));
        if (await this.Confirm(Loc.F("emulation.RemoveTheDriverQuestion", d.Name), text, "emulation.Remove"))
        {
            await d.Installer.Remove();
        }
    }

    private void OnChanged() => DispatcherQueue.Post(() =>
    {
        Show();
        if (_driver is { Installer.Step: InstallStep.Done } done && IsLoaded)
        {
            Done?.Invoke(done);
        }
    });

    private void OnVersions() => DispatcherQueue.Post(ShowVersion);

    private void ShowVersion()
    {
        if (_driver is not { Installer.Package: var package } driver) return;

        var age = driver.IsInstalled ? WindowsDrivers.Versions.GetAge(package, driver.Version) : DriverAge.Unknown;
        var newest = WindowsDrivers.Versions.GetNewest(package);
        BoundText.SetText(Age, age switch
        {
            DriverAge.Tested => Loc.F("emulation.DriverIsTested", Short(driver.Version)),
            DriverAge.Older => Loc.F("emulation.DriverIsOlder", Short(driver.Version), package.Version),
            DriverAge.Untested => Loc.F("emulation.DriverIsUntested", Short(driver.Version), package.Version),
            DriverAge.CanBeNewer => Loc.F("emulation.DriverCanBeNewer", Short(newest), package.Version),
            _ => "",
        });
        Author.Visibility = age == DriverAge.CanBeNewer ? Visibility.Visible : Visibility.Collapsed;
        Author.NavigateUri = new Uri($"https://github.com/{package.Repository}/releases/latest");
    }

    // Formats 1.5.230.0 as 1.5.230.
    private static string Short(Version? v) => v is { Revision: 0 } ? v.ToString(3) : v?.ToString() ?? "";

    private void Show()
    {
        if (_driver is not { Installer: var installer } driver) return;

        Action.IsEnabled = !installer.IsBusy;
        Progress.Visibility = installer.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        BoundText.SetText(State, installer.Step switch
        {
            _ when driver.WaitsForRestart => "emulation.RestartWindowsToFinishRemoval",
            InstallStep.Downloading => "emulation.DownloadingTheDriver",
            InstallStep.Installing => "emulation.InstallingTheDriver",
            InstallStep.Removing => "emulation.RemovingTheDriver",
            InstallStep.Failed => installer.Message,
            _ when driver.IsInstalled => "",
            _ => Loc.F("emulation.TheOfficialInstallerIsDownloaded", installer.Package.Megabytes),
        });
    }
}
