// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;

namespace Dualsmith.Droid;

/// <summary>
/// Keeps the connection while the app is not on the screen, to tell about the controllers: a battery that is low or
/// charged, one that comes or goes. Only when the user wants that. Android shows a quiet notification for it, with the
/// charge.
/// </summary>
[Service(
    Name = "dev.cubbins.dualsmith.WatchService",
    Exported = false,
    ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public sealed class WatchService : Service
{
    private const string RunningChannel = "running", BatteryChannel = "battery", ConnectionChannel = "connection";
    private const int RunningId = 1, BatteryId = 2, ConnectionId = 3;

    // Notices delays some events, so check a few more times after every message.
    private const int MaxChecks = 3, CheckDelayMs = 2000;

    // Give up if the PC is unreachable, because searching drains the battery.
    private static readonly TimeSpan GivesUpAfter = TimeSpan.FromMinutes(1);

    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly PadNews _news = new();
    private RemoteClient? _client;
    private bool _runs;
    private int _losses;
    private string _charge = "";

    /// <summary>Must be called while the app is in the foreground, as required by Android.</summary>
    internal static void Start(Context context)
    {
        if (Store.Settings.Tells && SettingsPage.MayTell && App.Link.State == LinkState.Connected)
        {
            context.StartService(new Intent(context, typeof(WatchService)));
        }
    }

    /// <summary>Called when the app returns to the foreground. Pending notifications are removed.</summary>
    internal static void Stop(Context context)
    {
        context.StopService(new Intent(context, typeof(WatchService)));
        NotificationManagerCompat.From(context)!.CancelAll();
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (_runs) return StartCommandResult.NotSticky;

        CreateChannels();
        try
        {
            _charge = Charge(App.Link.Client);
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                StartForeground(RunningId, Running(), ForegroundService.TypeConnectedDevice);
            }
            else
            {
                StartForeground(RunningId, Running());
            }
        }
        catch (Java.Lang.Exception ex)
        {
            // Android may refuse to start it, the app works without it.
            Android.Util.Log.Warn("Dualsmith", ex.ToString());
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        _runs = true;
        App.Link.Changed += OnLink;
        OnLink();

        return StartCommandResult.NotSticky;
    }

    private void OnLink()
    {
        if (_client != null)
        {
            _client.Arrived -= OnArrived;
        }

        _client = App.Link.Client;

        if (_client != null)
        {
            _client.Arrived += OnArrived;
        }
        else
        {
            StopIfStillLost();
        }
    }

    private async void StopIfStillLost()
    {
        var loss = ++_losses;
        await Task.Delay(GivesUpAfter);

        // The PC may have reconnected and disconnected in the meantime.
        if (_runs && _client == null && loss == _losses)
        {
            End();
        }
    }

    private void OnArrived() => _handler.Post(() =>
    {
        _handler.RemoveCallbacksAndMessages(null);
        CheckPads(MaxChecks);
    });

    private void CheckPads(int again)
    {
        // While the app is visible, it handles the messages itself.
        if (!_runs || _client is not { } client || !App.Link.IsResting) return;

        client.Update();
        if (!client.KnowsPads) return;

        foreach (var notice in _news.GetNotices(SystemClock.ElapsedRealtime() / 1000.0, client.Pads))
        {
            PostNotification(notice);
        }

        var notices = NotificationManagerCompat.From(this)!;
        foreach (var pad in client.Pads.Where(p => p.Battery is { Charging: ChargingState.Charging }))
        {
            // No longer low.
            notices.Cancel(pad.Id, BatteryId);
        }

        if (Charge(client) is var charge && charge != _charge)
        {
            _charge = charge;
            notices.Notify(RunningId, Running());
        }

        if (again > 0)
        {
            _handler.PostDelayed(() => CheckPads(again - 1), CheckDelayMs);
        }
    }

    private void PostNotification(Notice notice)
    {
        var s = Store.Settings;
        var (isWanted, channel, id) = notice.Kind == NoticeKind.Battery
            ? (s.TellsBattery, BatteryChannel, BatteryId)
            : (s.TellsConnection, ConnectionChannel, ConnectionId);
        if (!isWanted) return;

        // Replaces the previous notification of the same kind.
        NotificationManagerCompat.From(this)!.Notify(
            notice.Key, id, CreateNotification(channel, notice.Title, notice.More).SetAutoCancel(true)!.Build()!);
    }

    // The charge of all controllers, for the ongoing notification.
    private static string Charge(RemoteClient? client) => string.Join(", ", (client?.Pads ?? []).Select(p =>
        p.Battery is { } battery ? $"{p.Name}: {battery.Percent}%" : p.Name));

    private Notification Running() =>
        CreateNotification(
            RunningChannel,
            _charge != "" ? _charge : Loc.T("common.NoControllerConnected"),
            Loc.T("android.WatchesTheControllers"))
            .SetOngoing(true)!
            .SetOnlyAlertOnce(true)!
            .Build()!;

    private void CreateChannels()
    {
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        (string Id, string Name, NotificationImportance Importance)[] channels =
        [
            (RunningChannel, "android.ConnectionInTheBackground", NotificationImportance.Low),
            (BatteryChannel, "settings.NotifyBattery", NotificationImportance.Default),
            (ConnectionChannel, "settings.NotifyConnection", NotificationImportance.Low)
        ];

        foreach (var (id, name, importance) in channels)
        {
            manager.CreateNotificationChannel(new NotificationChannel(id, Loc.T(name), importance));
        }
    }

    private NotificationCompat.Builder CreateNotification(string channel, string title, string text)
    {
        var open = new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop);
        return new NotificationCompat.Builder(this, channel)
            .SetSmallIcon(Resource.Drawable.ic_pad)!
            .SetContentTitle(title)!
            .SetContentText(text)!
            // Otherwise Android groups it with the permanent notification.
            .SetGroup(channel)!
            .SetContentIntent(PendingIntent.GetActivity(this, 0, open, PendingIntentFlags.Immutable))!;
    }

    /// <summary>The app was removed from the recent apps.</summary>
    public override void OnTaskRemoved(Intent? rootIntent) => End();

    private void End()
    {
        if (App.Link.IsResting)
        {
            App.Link.Stop();
        }

        StopSelf();
    }

    public override void OnDestroy()
    {
        _runs = false;
        _handler.RemoveCallbacksAndMessages(null);
        App.Link.Changed -= OnLink;

        if (_client != null)
        {
            _client.Arrived -= OnArrived;
        }

        base.OnDestroy();
    }
}
