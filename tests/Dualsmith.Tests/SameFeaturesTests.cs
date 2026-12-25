// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;
using Dualsmith.Core;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>
/// Ensures that the Windows, Linux and Android apps have the same features. Intentional differences must be listed here
/// with a reason.
/// </summary>
public partial class SameFeaturesTests
{
    [GeneratedRegex(@"\b[a-z]+\.[A-Z]\w*")]
    private static partial Regex Key();

    // A view model member used in code or in a binding: vm.Speed, {x:Bind Speed}, {Binding !Speed}.
    [GeneratedRegex(@"(?:\.|\bBind(?:ing)? !?)([A-Z]\w*)")]
    private static partial Regex Member();

    [GeneratedRegex(@"\bShortcutsViewModel\.(Actions|Possible)\b")]
    private static partial Regex ListOfActions();

    private static readonly string[] OnlyOnWindows =
    [
        // Emulation drivers. Linux has them in the kernel.
        "emulation.DownloadingTheDriver", "emulation.DriverCanBeNewer", "emulation.DriverIsOlder",
        "emulation.DriverIsTested", "emulation.DriverIsUntested", "emulation.DriverPage", "emulation.Drivers",
        "emulation.HidesTheRealController", "emulation.MakesTheVirtualController",
        "emulation.HidHideIsNotInstalled", "emulation.HidHideWaitsForRestart", "emulation.IfPressesAreDoubledInA",
        "emulation.Install",
        "emulation.InstallingTheDriver", "emulation.InstallTheDriver", "emulation.InstallTheDriverQuestion",
        "emulation.ManageDrivers", "emulation.OtherProgramsMayUseTheDriver", "emulation.Remove",
        "emulation.RemoveTheDriver", "emulation.RemoveTheDriverQuestion", "emulation.RemovingTheDriver",
        "emulation.RestartWindowsToFinishRemoval", "emulation.SaveYourWorkFirst", "emulation.StoreNote",
        "emulation.TheOfficialInstallerIsDownloaded", "emulation.TheUsbDriverIsNotInstalled",
        "emulation.UsbStopsForAMoment",

        // Linux renders the model with OpenGL.
        "app.Direct3D11IsUnavailable",
    ];

    private static readonly string[] OnlyOnLinux =
    [
        // Linux permissions and virtual devices of the kernel.
        "app.AllowAccess", "app.AllowAccessNote", "emulation.NoAccessToUhid", "emulation.NoAccessToVirtualUsb",
    ];

    /// <summary>Every button, setting and page has a text, so comparing texts compares features.</summary>
    [Fact]
    public void WindowsAndLinuxTextsMatch()
    {
        using var file = Loc.Open("en");
        using var json = JsonDocument.Parse(file);
        var all = json.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();

        var windows = Found(Key(), "Dualsmith.Windows").Where(all.Contains).ToHashSet();
        var linux = Found(Key(), "Dualsmith.Linux").Where(all.Contains).ToHashSet();

        AssertOnly(OnlyOnWindows, windows.Except(linux), "Linux");
        AssertOnly(OnlyOnLinux, linux.Except(windows), "Windows");
    }

    // These are selected with the tiles that EffectSet creates for all apps.
    private static readonly string[] InTheTiles =
        ["LightingViewModel.Mode", "LightingViewModel.PlayerLeds", "LightingViewModel.ChargingLeds"];

    private static readonly string[] NotOnThePhone =
    [
        // Appearance and behaviour of the PC app. The phone has its own settings for some of these.
        "SettingsViewModel.AcrylicClarity", "SettingsViewModel.Backdrop", "SettingsViewModel.CloseToTray",
        "SettingsViewModel.DemoPads", "SettingsViewModel.FrameRate", "SettingsViewModel.IdleMinutes",
        "SettingsViewModel.NavLook", "SettingsViewModel.NoticesAt", "SettingsViewModel.NoticesFrom",
        "SettingsViewModel.NoticesSound", "SettingsViewModel.NotifyGames", "SettingsViewModel.NotifyMicrophone",
        "SettingsViewModel.NotifyPhones", "SettingsViewModel.NotifySound", "SettingsViewModel.PadControlsApp",
        "SettingsViewModel.PsOpensApp",
        "SettingsViewModel.SimpleMode", "SettingsViewModel.StartInTray",
        "SettingsViewModel.StartWithWindows",
        "DemoPadRow.IsCharging",

        // The tester on the phone uses the motors and triggers through the PC, see RemoteTest.
        "GuidedCheckViewModel.Resistance", "TesterViewModel.LeftMotor", "TesterViewModel.RightMotor",

        // The audio devices belong to the PC, and the phone does not show addresses or serial numbers.
        "SoundViewModel.Source", "InfoViewModel.ShowSecrets",

        // OBS and Discord run on the PC.
        "RecordingViewModel.MuteHaptics",
    ];

    /// <summary>New settings of a view model must be available in every app.</summary>
    [Theory]
    [InlineData("Dualsmith.Windows")]
    [InlineData("Dualsmith.Linux")]
    [InlineData("Dualsmith.Android")]
    public void SettingsAreShownEverywhere(string app)
    {
        var shown = Found(Member(), app).ToHashSet();
        var settings =
            from type in typeof(SettingsViewModel).Assembly.GetTypes()
            where type.Namespace == typeof(SettingsViewModel).Namespace
            from property in type.GetProperties()
            let kind = property.PropertyType
            where kind.IsGenericType && kind.GetGenericTypeDefinition() == typeof(Setting<>)
            select (Name: $"{type.Name}.{property.Name}", IsShown: shown.Contains(property.Name));

        var missing = settings.Where(s => !s.IsShown).Select(s => s.Name).Except(InTheTiles);
        AssertOnly(app == "Dualsmith.Android" ? NotOnThePhone : [], missing, app);
    }

    /// <summary>
    /// Linux has neither Game Bar nor a common on-screen keyboard, and the phone does not know what the PC supports.
    /// </summary>
    [Theory]
    [InlineData("Dualsmith.Windows")]
    [InlineData("Dualsmith.Linux")]
    public void OffersOnlySupportedFeatures(string app)
    {
        var lists = Found(ListOfActions(), app).Distinct();
        Assert.Equal([nameof(ShortcutsViewModel.Possible)], lists);
    }

    // Known: intentional differences.
    private static void AssertOnly(string[] known, IEnumerable<string> missing, string app)
    {
        var found = missing.ToHashSet();
        var forgotten = string.Join(", ", found.Except(known).Order());
        var there = string.Join(", ", known.Except(found).Order());
        Assert.True(forgotten == "", $"{app} does not have: {forgotten}");
        Assert.True(there == "", $"No exception any more, take it out of the list for {app}: {there}");
    }

    // Matches in the views of an app. The "Platform" folder is excluded, because it is different on every system. Linux
    // shares most views with Windows.
    private static IEnumerable<string> Found(Regex what, string app) =>
        from file in Repository.Sources(".cs", ".xaml")
            .Where(file => BelongsTo(file, app))
            .Concat(app == "Dualsmith.Linux" ? Repository.SharedWithLinux() : [])
        from line in File.ReadLines(file)
        where !line.TrimStart().StartsWith("//")
        from Match match in what.Matches(line)
        select match.Groups[^1].Value;

    private static bool BelongsTo(string file, string app)
    {
        var path = Path.GetRelativePath(Repository.At("src"), file).Split(Path.DirectorySeparatorChar);
        return path[0] == app && path[1] != "Platform";
    }
}
