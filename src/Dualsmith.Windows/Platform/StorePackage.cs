// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.Settings;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace Dualsmith.Platform;

/// <summary>
/// Specifics of the packaged version from Microsoft Store: registry writes are virtualised, so autostart and
/// notifications work differently, and updates are provided by the Store.
/// </summary>
public static class StorePackage
{
    // The task id in Package.appxmanifest.
    private const string Task = "Autostart";
    // APPMODEL_ERROR_NO_PACKAGE
    private const int NoPackage = 15700;

    // RESTART_NO_CRASH, RESTART_NO_HANG and RESTART_NO_REBOOT, so the app is only restarted after an update.
    private const uint OnlyAfterUpdates = 1 | 2 | 8;

    [DllImport("kernel32.dll")]
    private static extern int GetCurrentPackageFullName(ref int length, nint name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterApplicationRestart(string arguments, uint flags);

    public static bool IsUsed { get; } = DetectPackage();

    /// <summary>
    /// Store policy does not allow apps to install third-party drivers, so emulation uses the ones already installed.
    /// Can be enabled without a package for tests with a custom data folder.
    /// </summary>
    public static bool HasStoreRules { get; } =
        IsUsed
            || (SettingsStore.CustomFolder != null
                && Environment.GetEnvironmentVariable("DUALSMITH_STORE") == "1");

    private static bool DetectPackage()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, 0) != NoPackage;
    }

    /// <summary>
    /// Windows closes the app to install an update and only restarts it if it was registered. Requires the process to
    /// have run for a minute.
    /// </summary>
    public static void RegisterRestart(string arguments) => RegisterApplicationRestart(arguments, OnlyAfterUpdates);

    /// <summary>The app was started by Windows. In this case there are no arguments.</summary>
    public static bool IsAutostarted =>
        IsUsed && AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask;

    public static bool StartsWithWindows
    {
        get => RunSync(async () => (await StartupTask.GetAsync(Task)).State)
            is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        set => RunSync(async () =>
        {
            var task = await StartupTask.GetAsync(Task);
            if (!value)
            {
                task.Disable();
                return task.State;
            }

            // Fails if the user has disabled it in Task Manager.
            return await task.RequestEnableAsync();
        });
    }

    // Runs on another thread, because the UI thread would deadlock.
    private static T RunSync<T>(Func<Task<T>> work) => System.Threading.Tasks.Task.Run(work).GetAwaiter().GetResult();
}
