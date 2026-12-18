// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;

namespace Dualsmith.ViewModels;

/// <param name="Note">Information shown before the installation, or empty.</param>
/// <param name="Warning">Warning that has to be accepted before installing or uninstalling, or empty.</param>
/// <param name="Version">Version of the installed driver, null if unknown.</param>
/// <param name="WaitsForRestart">Removed, but still running until Windows restarts.</param>
public sealed record DriverRow(
    DriverInstaller Installer,
    string Purpose,
    bool IsInstalled,
    bool IsExperimental = false,
    string Note = "",
    string Warning = "",
    Version? Version = null,
    bool WaitsForRestart = false)
{
    public string Name => Installer.Package.Name;
    public string InstallText => Loc.F("emulation.InstallTheDriver", Name);
}

/// <summary>State of the drivers required for emulation. Read once, so it must be recreated after a change.</summary>
public sealed class DriversViewModel : ObservableObject
{
    public DriverRow[] All { get; }

    /// <summary>
    /// The physical controller can be hidden. Otherwise <see cref="HidingNote"/> contains the reason.
    /// </summary>
    public bool CanHide { get; }
    public string HidingNote { get; } = "";

    /// <summary>Drivers can be installed and removed on the page. False in the Store version.</summary>
    public bool CanManage { get; }
    /// <summary>Explains how to enable unavailable emulation types, or empty.</summary>
    public string StoreNote { get; } = "";

    /// <summary>
    /// Why this emulation is unavailable, or empty. Only used in the Store version, elsewhere the page offers to
    /// install the driver.
    /// </summary>
    public static string GetBlockReason(EmulationTarget target) =>
        StorePackage.HasStoreRules
            && target != EmulationTarget.None
            && !WindowsDrivers.PadBackend.IsAvailable(out var error)
            ? Loc.T(error)
            : "";

    public DriversViewModel(
        DriverInstaller pads,
        bool hasPads,
        DriverInstaller hiding,
        string hidingError,
        IReadOnlyList<DriverRemoval.Entry> programs,
        bool isStore = false)
    {
        const string missing = "emulation.HidHideIsNotInstalled", removed = "emulation.HidHideWaitsForRestart";
        CanHide = hidingError == "";
        CanManage = !isStore;

        if (isStore)
        {
            // Without emulation there is no reason to hide the controller.
            HidingNote = hasPads ? hidingError : "";
            StoreNote = hasPads ? "" : "emulation.StoreNote";
        }
        else if (!CanHide)
        {
            // Or installed but not responding.
            HidingNote = hidingError == missing ? "emulation.IfPressesAreDoubledInA" : hidingError;
        }

        // Nothing may connect to a driver while it is being removed.
        static bool Is(DriverInstaller driver, bool installed) => driver.Step == InstallStep.Removing || installed;

        Version? GetVersion(DriverInstaller driver) => DriverVersions.Installed(driver.Package, programs);

        var padsReady = Is(pads, hasPads);
        All =
        [
            new(
                pads,
                "emulation.MakesTheVirtualController",
                padsReady,
                true,
                padsReady ? "" : "emulation.SaveYourWorkFirst",
                "emulation.UsbStopsForAMoment",
                GetVersion(pads)),
            // An installed driver that does not respond can only be removed.
            new(
                hiding,
                "emulation.HidesTheRealController",
                Is(hiding, hidingError is not (missing or removed)),
                Version: GetVersion(hiding),
                WaitsForRestart: hidingError == removed),
        ];
    }

    public static DriversViewModel Read()
    {
        var pads = WindowsDrivers.Pads;
        var hiding = WindowsDrivers.Hiding;
        var hidingError = AppPlatform.Current.Hiding.IsAvailable(out var error) ? "" : error;

        return new(
            pads, pads.Step != InstallStep.Removing && WindowsDrivers.PadBackend.IsAvailable(out _),
            hiding, hidingError, DriverRemoval.Installed().ToList(), StorePackage.HasStoreRules);
    }
}
