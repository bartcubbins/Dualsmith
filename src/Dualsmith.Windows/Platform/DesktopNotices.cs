// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Dualsmith.Platform;

/// <summary>
/// Adds notifications to the notification centre without a toast or sound, since the app shows its own. If "Do Not
/// Disturb" is active or toasts are disabled in the Windows settings, only the notification centre is used. Uses the
/// Windows API directly, because the one of the Windows App SDK depends on a package that is often not installed.
/// </summary>
/// <param name="clicked">Called on a background thread when a notification is clicked.</param>
internal sealed class DesktopNotices(Action<Notice> clicked) : IDisposable
{
    // The app id for Windows notifications. The uninstaller removes the registry key.
    private const string Id = "Dualsmith";
    private const string IdKey = @"Software\Classes\AppUserModelId\" + Id;

    // QUERY_USER_NOTIFICATION_STATE: locked or away, full-screen app, full-screen game, presentation, the first hour
    // after a Windows setup.
    private const int IsAway = 1, IsWholeScreen = 2, IsPlaying = 3, IsPresenting = 4, IsNew = 6;

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    // Keep a reference, otherwise the click event is not raised.
    private readonly Dictionary<(string, NoticeKind), ToastNotification> _shown = [];
    private ToastNotifier? _notifier;

    /// <summary>Registry key with the user's notification settings for this app.</summary>
    public static string Settings =>
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\"
            + (StorePackage.IsUsed ? Windows.ApplicationModel.AppInfo.Current.AppUserModelId : Id);

    // The app icon without transparent margins.
    private static readonly string Icon = Path.Combine(
        AppContext.BaseDirectory, "Assets", "Square44x44Logo.scale-200.png");

    // Only created when there is a notification to show.
    private static ToastNotifier Register()
    {
        // Packaged apps have their own identity.
        if (StorePackage.IsUsed) return ToastNotificationManager.CreateToastNotifier();

        using var key = Registry.CurrentUser.CreateSubKey(IdKey);
        key.SetValue("DisplayName", "Dualsmith");
        key.SetValue("IconUri", Icon);

        return ToastNotificationManager.CreateToastNotifier(Id);
    }

    // Whether "Do not disturb" is on. A running game does not count.
    private bool IsQuietNow
    {
        get
        {
            var state = SHQueryUserNotificationState(out var now) == 0 ? now : 0;
            return state is IsAway or IsPresenting or IsNew
                || (IsDoNotDisturb && !(state is IsWholeScreen or IsPlaying && IsOnlyForNow))
                || !IsOn
                || Registry.GetValue(Settings, "ShowBanner", 1) is 0;
        }
    }

    // Not available on older versions of Windows.
    private static bool IsDoNotDisturb =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)
        && ToastNotificationManager.GetDefault().NotificationMode != ToastNotificationMode.Unrestricted;

    // Windows turns "Do not disturb" on automatically during a game. The setting of the user is only in the registry,
    // at an undocumented place. If it cannot be read, the current state is used.
    private static bool IsOnlyForNow
    {
        get
        {
            const string store = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current";
            const string choice = "windows.data.donotdisturb.quiethourssettings";
            using var all = Registry.CurrentUser.OpenSubKey(store);
            var name = all?.GetSubKeyNames().FirstOrDefault(n => n.EndsWith("$" + choice, StringComparison.Ordinal));
            using var key = name == null ? null : all!.OpenSubKey(@$"{name}\{choice}");

            return key?.GetValue("Data") is byte[] data && IsUnrestricted(data);
        }
    }

    /// <summary>Searches for the name of the option, which is stored between other values.</summary>
    internal static bool IsUnrestricted(byte[] choice) =>
        choice.AsSpan().IndexOf(Encoding.Unicode.GetBytes("QuietHoursProfile.Unrestricted")) >= 0;

    private bool IsOn
    {
        get
        {
            try
            {
                return _notifier == null || _notifier.Setting == NotificationSetting.Enabled;
            }
            catch (COMException)
            {
                // The app is unknown to Windows before its first notification.
                return true;
            }
        }
    }

    /// <returns>True if the user does not want to be disturbed, so no window should be shown.</returns>
    public Task<bool> Archive(Notice n, PadSkin skin)
    {
        try
        {
            _notifier ??= Register();

            var xml = new XmlDocument();
            xml.LoadXml(Xml(n, skin));
            // Replaces the previous notification of the same kind.
            var toast = new ToastNotification(xml)
            {
                Tag = GetTag(n.Key),
                Group = n.Kind.ToString(),
                ExpirationTime = DateTimeOffset.Now.AddHours(12),
                ExpiresOnReboot = true,
                SuppressPopup = true,
            };
            toast.Activated += (_, _) => clicked(n);
            _shown[(n.Key, n.Kind)] = toast;
            _notifier.Show(toast);
        }
        catch (Exception ex)
        {
            // Not essential.
            ErrorLog.Once("Notification", ex);
        }

        return Task.FromResult(IsQuietNow);
    }

    private static string GetTag(string key) => key.Replace(":", "");

    /// <summary>Removes a notification from the notification centre, including those of the other process.</summary>
    public static void Remove(Notice n) => Remove(n.Key, n.Kind);

    private static void Remove(string key, NoticeKind kind)
    {
        try
        {
            if (StorePackage.IsUsed)
            {
                ToastNotificationManager.History.Remove(GetTag(key), kind.ToString());
            }
            else
            {
                ToastNotificationManager.History.Remove(GetTag(key), kind.ToString(), Id);
            }
        }
        catch (Exception)
        {
            // It expires on its own.
        }
    }

    // The toast with the picture of the controller, the text and the battery.
    private static string Xml(Notice n, PadSkin skin)
    {
        static string EscapeXml(string text) => System.Security.SecurityElement.Escape(text);

        var picture = new Uri(PadStills.Find(skin, isNotice: true));
        var bar = "";

        if (n.Battery is { } b)
        {
            var state = new InputState { BatteryPercent = (byte)b.Percent, Charging = b.Charging };
            var part = (b.Percent / 100.0).ToString(CultureInfo.InvariantCulture);
            bar = $"<progress value=\"{part}\" valueStringOverride=\"{EscapeXml(Battery.Text(state))}\""
                + $" status=\"{EscapeXml(Loc.T("info.Charge"))}\"/>";
        }

        return "<toast><visual><binding template=\"ToastGeneric\">"
            + $"<image placement=\"appLogoOverride\" src=\"{EscapeXml(picture.AbsoluteUri)}\"/>"
            + $"<text>{EscapeXml(n.Title)}</text><text>{EscapeXml(n.More)}</text>{bar}"
            + "</binding></visual><audio silent=\"true\"/></toast>";
    }

    /// <summary>Removes notifications that would be outdated after the app is closed.</summary>
    public void Dispose()
    {
        foreach (var (key, kind) in _shown.Keys)
        {
            Remove(key, kind);
        }
    }
}
