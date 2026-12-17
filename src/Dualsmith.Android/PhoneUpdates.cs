// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Updates of the phone app, which is not distributed through a store.</summary>
internal static class PhoneUpdates
{
    private static readonly HttpClient Web = CreateClient();
    private static readonly Handler Main = new(Looper.MainLooper!);

    public static Updates Updates { get; } = new(
        Store.Settings,
        () => Main.Post(Store.Save),
        Updates.Current,
        () => Homepage.Releases(Read),
        () => DateTime.UtcNow);

    private static readonly UpdateInstall Installation = new(new PhoneSetup(Web), SignedSums.Key);

    // Continues the update once Android allows the app to install packages.
    private static Action? _wanted;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        // Required by GitHub.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Dualsmith");
        return client;
    }

    private static async Task<string?> Read(Uri address)
    {
        using var answer = await Web.GetAsync(address);
        if (answer.StatusCode == HttpStatusCode.NotFound) return null;

        return await answer.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
    }

    /// <summary>Checks for updates if it is time to do so.</summary>
    public static void CheckIfDue()
    {
        if (Homepage.IsKnown)
        {
            Task.Run(Updates.CheckIfDue);
        }
    }

    /// <summary>Offers each version only once.</summary>
    public static void ConfirmUpdate(Version version) => Ui.Confirm(
        Loc.F("settings.UpdateIsThere", version),
        string.Join(
            "\n\n",
            Updates.Changes.Select(r => $"{r.Version}\n{r.Notes}")
                .Prepend(Loc.F("settings.UpdateYouHave", Updates.Current))),
        "settings.UpdateNow",
        () => RunIfAllowed(() => Task.Run(() => Installation.Install(version))));

    /// <summary>Null if no project page is configured.</summary>
    public static View? Build()
    {
        if (!Homepage.IsKnown) return null;

        var news = new UpdatesViewModel(Updates, Installation, Ui.Context.RunOnUiThread);
        var state = Ui.Text();
        var more = Ui.Note();
        var ask = Ui.Button("settings.LookForUpdates", news.CheckNow);
        var take = Ui.Button("settings.UpdateNow", () => ShowUpdate(news), true);
        var changes = Ui.Button("settings.WhatIsNew", () => ShowChanges(news.Changes));

        Ui.Bind(news, () =>
        {
            state.Text = news.State;
            more.Text = news.More;
            more.Visible(news.HasNewer);
            ask.Visible(!news.HasNewer);
            ask.Enabled = news.CanCheck;
            take.Visible(news.HasNewer);
            take.Enabled = news.IsIdle;
            take.Text = news.Action;
            changes.Visible(news.HasChanges);
        });

        var s = Store.Settings;
        var group = Ui.Group(
            "settings.Updates",
            new Segment(Ui.Stack(state, more, ask, take, changes)),
            Ui.Combo(
                "settings.LooksForUpdates",
                SettingsViewModel.UpdateTimes,
                new Setting<UpdateInterval>(() => s.UpdatesEvery, v => s.UpdatesEvery = v, Store.Save)),
            new Segment(Ui.Note(Loc.T("settings.UpdatesNote"))));

        // The updater outlives the page.
        group.ViewAttachedToWindow += (_, _) => news.Follow();
        group.ViewDetachedFromWindow += (_, _) => news.Detach();

        return group;
    }

    // Shows the release notes of all new versions, newest first.
    private static void ShowChanges(IReadOnlyList<AppRelease> releases) => Ui.Sheet(
        true,
        [
            Ui.Heading(Loc.T("settings.WhatIsNew")),
            .. releases.Select(r => Ui.Stack(4, Ui.Caption(r.Version.ToString()), Ui.Text(r.Notes)))
        ]);

    private static void ShowUpdate(UpdatesViewModel news)
    {
        if (news.CanInstall)
        {
            RunIfAllowed(news.Install);
        }
        else
        {
            Ui.Context.StartActivity(new Intent(
                Intent.ActionView, Android.Net.Uri.Parse(Homepage.Download.AbsoluteUri)));
        }
    }

    // Installing an update requires the "install unknown apps" permission.
    private static void RunIfAllowed(Action go)
    {
        if (Ui.Context.PackageManager!.CanRequestPackageInstalls())
        {
            go();
            return;
        }

        Ui.Confirm("android.MayInstall", "android.WhyMayInstall", "android.Allow", () =>
        {
            _wanted = go;
            Ui.Context.StartActivity(new Intent(
                Android.Provider.Settings.ActionManageUnknownAppSources,
                Android.Net.Uri.Parse("package:" + Ui.Context.PackageName)));
        });
    }

    /// <summary>Continues after the user returns from the Android settings.</summary>
    public static void ContinueInstall()
    {
        var go = _wanted;
        _wanted = null;

        if (go != null && Ui.Context.PackageManager!.CanRequestPackageInstalls())
        {
            go();
        }
    }
}

/// <summary>Installs an update over the current version. Android only accepts it with the same signature.</summary>
internal sealed class PhoneSetup(HttpClient web) : IUpdateSetup
{
    private const string Answer = "dev.cubbins.dualsmith.UPDATE";

    public string GetFile(Version version) => Homepage.PhoneFile(version);
    public string Installs => "android.UpdateInstalls";
    public Task<byte[]> Load(Uri address) => web.GetByteArrayAsync(address);

    public async Task<string> Install(byte[] file)
    {
        var context = Application.Context;
        var installer = context.PackageManager!.PackageInstaller;
        var wishes = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        wishes.SetAppPackageName(context.PackageName);
        wishes.SetSize(file.Length);

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            // The user has just confirmed the update. Android asks again, but only the first time.
            wishes.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);
        }

        var receiver = new Receiver();
        var filter = new IntentFilter(Answer);

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            context.RegisterReceiver(receiver, filter, ReceiverFlags.NotExported);
        }
        else
        {
            context.RegisterReceiver(receiver, filter);
        }

        try
        {
            using var session = installer.OpenSession(installer.CreateSession(wishes));
            await using (var target = session.OpenWrite("dualsmith.apk", 0, file.Length))
            {
                await target.WriteAsync(file);
                session.Fsync(target);
            }

            // Android adds the result to the intent, so it must be mutable.
            var flags = PendingIntentFlags.UpdateCurrent;
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                flags |= PendingIntentFlags.Mutable;
            }

            var answer = PendingIntent.GetBroadcast(
                context, 0, new Intent(Answer).SetPackage(context.PackageName), flags)!;
            session.Commit(answer.IntentSender);

            return await receiver.Result;
        }
        finally
        {
            context.UnregisterReceiver(receiver);
        }
    }

    // Receives the installation status. Not called after success, because the app has been replaced by then.
    private sealed class Receiver : BroadcastReceiver
    {
        private readonly TaskCompletionSource<string> _result = new();

        public Task<string> Result => _result.Task;

        public override void OnReceive(Context? context, Intent? intent)
        {
            var status = (PackageInstallStatus)intent!.GetIntExtra(PackageInstaller.ExtraStatus, -1);

            if (status == PackageInstallStatus.PendingUserAction)
            {
#pragma warning disable CA1422 // the replacement requires Android 13
                var question = (Intent)intent.GetParcelableExtra(Intent.ExtraIntent)!;
#pragma warning restore CA1422
                Ui.Context.StartActivity(question);
                return;
            }

            // Cancelled by the user, which is not an error.
            var isFine = status is PackageInstallStatus.Success or PackageInstallStatus.FailureAborted;
            var why = $"{(int)status}, {intent.GetStringExtra(PackageInstaller.ExtraStatusMessage)}";
            _result.TrySetResult(isFine ? "" : Loc.F("settings.UpdateNotInstalled", why));
        }
    }
}
