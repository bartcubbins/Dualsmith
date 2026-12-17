// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Windows.Services.Store;

namespace Dualsmith.Platform;

/// <summary>Finds and installs updates from Microsoft Store.</summary>
internal sealed class MicrosoftStore : IAppStore
{
    private static nint _window;
    private static Action<Action> _post = work => work();

    /// <summary>The Store needs an owner window for its dialogs and must be called on the window's thread.</summary>
    /// <param name="post">Runs an action on that thread.</param>
    public static void Attach(nint window, Action<Action> post) => (_window, _post) = (window, post);

    public Uri Page { get; } = new("ms-windows-store://downloadsandupdates");

    public async Task<Version?> FindUpdate()
    {
        try
        {
            var updates = await RunOnWindowThread(
                async store => await store.GetAppAndOptionalStorePackageUpdatesAsync());
            return updates.Select(u => u.Package.Id.Version).Select(v => new Version(v.Major, v.Minor, v.Build)).Max();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Asking Microsoft Store", ex);
            throw;
        }
    }

    public async Task<string> Install()
    {
        // Without arguments, so that the window opens too, since the update was started there.
        StorePackage.RegisterRestart("");
        var state = await RunOnWindowThread(Install);
        return state is StorePackageUpdateState.Completed or StorePackageUpdateState.Canceled
            ? ""
            : Loc.F("settings.UpdateNotInstalled", state);
    }

    private static async Task<StorePackageUpdateState> Install(StoreContext store)
    {
        var updates = await store.GetAppAndOptionalStorePackageUpdatesAsync();

        // Not possible if automatic updates are disabled or the connection is metered.
        if (store.CanSilentlyDownloadStorePackageUpdates)
        {
            var silent = await store.TrySilentDownloadAndInstallStorePackageUpdatesAsync(updates);
            if (silent.OverallState is StorePackageUpdateState.Completed or StorePackageUpdateState.Canceled)
            {
                return silent.OverallState;
            }
        }

        // Uses the Store dialogs, which also show errors.
        return (await store.RequestDownloadAndInstallStorePackageUpdatesAsync(updates)).OverallState;
    }

    private static Task<T> RunOnWindowThread<T>(Func<StoreContext, Task<T>> question)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _post(async () =>
        {
            try
            {
                var store = StoreContext.GetDefault();
                WinRT.Interop.InitializeWithWindow.Initialize(store, _window);
                answer.SetResult(await question(store));
            }
            catch (Exception ex)
            {
                answer.SetException(ex);
            }
        });
        return answer.Task;
    }
}
