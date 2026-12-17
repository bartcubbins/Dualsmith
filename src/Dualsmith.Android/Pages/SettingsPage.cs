// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Content;
using Android.Views;
using AndroidX.Core.App;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Settings of the phone app itself.</summary>
internal static class SettingsPage
{
    private static readonly (ModelTurn, string)[] Turns =
        [
            (ModelTurn.Tilt, "tester.FollowTheTilt"), (ModelTurn.Stick, "tester.TurnWithTheStick"),
            (ModelTurn.None, "android.OnlyWithAFinger")
        ];

    public const int NotificationRequest = 3;

    private const string Notifications = "android.permission.POST_NOTIFICATIONS";

    public static event Action? LanguageChanged;

    private static View Appearance()
    {
        var s = Store.Settings;
        return Ui.Group("settings.Appearance",
            Ui.Combo(
                "settings.Language",
                [("auto", "android.SameAsThePhone"), .. Loc.Languages],
                new Setting<string>(() => s.Language, v => s.Language = v, () =>
                {
                    Store.Save();
                    Loc.Set(s.Language);
                    LanguageChanged?.Invoke();
                })));
    }

    // The change to apply once the notification permission is granted.
    private static Action? _wanted;

    /// <summary>Notification permission, which the user can revoke at any time.</summary>
    public static bool MayTell => NotificationManagerCompat.From(Ui.Context)!.AreNotificationsEnabled();

    private static Setting<bool> CreateNotificationSetting(Func<bool> get, Action<bool> set) => new(
        () => get() && MayTell,
        on =>
        {
            if (on)
            {
                RequestNotifications(() => set(true));
            }
            else
            {
                set(false);
                Store.Save();
            }
        });

    // Asks for the permission or opens the Android settings. The activity returns to ApplyPendingSetting.
    private static void RequestNotifications(Action change)
    {
        _wanted = change;

        if (MayTell)
        {
            ApplyPendingSetting();
        }
        else if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            Ui.Context.RequestPermissions([Notifications], NotificationRequest);
        }
        else
        {
            Ui.Context.StartActivity(new Intent(Android.Provider.Settings.ActionAppNotificationSettings)
                .PutExtra(Android.Provider.Settings.ExtraAppPackage, Ui.Context.PackageName));
        }
    }

    /// <returns>Whether something was turned on.</returns>
    public static bool ApplyPendingSetting()
    {
        if (_wanted == null || !MayTell) return false;

        _wanted();
        _wanted = null;
        Store.Save();

        return true;
    }

    /// <summary>
    /// Offers notifications once after the first connection, because few users would find the setting.
    /// </summary>
    public static void OfferNotifications(Action changed)
    {
        var s = Store.Settings;
        if (s.WasAskedToTell || s.Tells) return;

        s.WasAskedToTell = true;
        Store.Save();
        Ui.Confirm(
            "settings.Notifications", "android.OfferToTell", "games.TurnOn", () =>
            {
                RequestNotifications(() => s.TellsBattery = s.TellsConnection = true);
                changed();
            });
    }

    /// <param name="paint">Opens the paint page.</param>
    public static View Build(PcLink link, Action paint)
    {
        var s = Store.Settings;
        var model = new List<Segment>
        {
            PaintPage.Scenes(),
            Ui.Combo(
                "android.TurnTheModel",
                Turns,
                new Setting<ModelTurn>(() => s.ModelTurn, v => s.ModelTurn = v, Store.Save)),
            Ui.NoteSegment("android.DoubleTapResetsTheView"),
            Ui.Toggle("settings.Snow", new(() => s.Snow, v => s.Snow = v, Store.Save), "settings.SnowNote")
        };

        if (link.Client is { Pad: not null, KnowsColors: true } client)
        {
            var row = Ui.Row(Resource.Drawable.ic_brush, "paint.Title", out var skin, Resource.Drawable.ic_next, paint);
            skin.Text = client.Colors.PadSkin == PadSkin.Auto
                ? Loc.T("settings.SameAsTheController")
                : client.Colors.FindSkin(client.Colors.PadSkin).Name;
            model.Insert(0, row);
        }

        var rows = new List<View>
        {
            Appearance(),
            Ui.Group("app.ControllerModel", [.. model]),
            Ui.Group("settings.Notifications",
                Ui.Toggle("settings.NotifyBattery",
                    CreateNotificationSetting(() => s.TellsBattery, v => s.TellsBattery = v)),
                Ui.Toggle("settings.NotifyConnection",
                    CreateNotificationSetting(() => s.TellsConnection, v => s.TellsConnection = v)),
                Ui.NoteSegment("android.WhatTheWatchCosts")),
        };

        if (s.Pc is { } pc)
        {
            var known = Ui.Row(Resource.Drawable.ic_games, pc.Name, out var address);
            address.Text = pc.Address;
            rows.Add(Ui.Stack(12,
                Ui.Group(
                    "android.Pc",
                    known,
                    Ui.NoteSegment("android.SettingsLiveOnThePc"),
                    Ui.NoteSegment("android.HowItIsProtected")),
                Ui.Button(
                    "android.Disconnect",
                    () => Ui.Confirm(
                        "android.Disconnect", Loc.F("android.ForgetThePc", pc.Name), "remote.Forget", link.Forget))));
        }

        if (PhoneUpdates.Build() is { } updates)
        {
            rows.Add(updates);
        }

        rows.Add(AboutSheet.Build());
        return Ui.Groups([.. rows]);
    }
}
