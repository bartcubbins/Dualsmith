// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core;

public enum NoticeKind { Connection, Battery, Games, Phone, Microphone, Update }

public enum NoticeLight { Off, Blue, Green, Red }

/// <param name="Key">Controller or phone. A new notification replaces the previous one of the same kind.</param>
/// <param name="Title">Short title.</param>
/// <param name="More">Name of the controller and further information.</param>
/// <param name="Light">Colour of the lightbar and the glow.</param>
/// <param name="Battery">Battery level, null if unknown or irrelevant.</param>
public sealed record Notice(
    NoticeKind Kind, string Key, string Title, string More, NoticeLight Light, NoticeBattery? Battery = null);

public readonly record struct NoticeBattery(int Percent, ChargingState Charging);

/// <summary>Snapshot of a controller for comparison.</summary>
/// <param name="IsKnown">The battery state is known.</param>
/// <param name="Sees">Name of the emulated controller.</param>
/// <param name="Error">Error that stopped the emulation.</param>
/// <param name="AlsoBluetooth">Connected by cable while the Bluetooth connection still exists.</param>
/// <param name="IsIdle">The app is turning it off because it is idle.</param>
/// <param name="Profile">Name of the active profile, empty for the default settings.</param>
/// <param name="IsMuted">The microphone was muted with the Mute button.</param>
/// <param name="IsReady">The state is complete: the emulation is running or has failed.</param>
public readonly record struct PadNow(
    string Key,
    string Name,
    bool IsBluetooth,
    bool IsKnown,
    int Battery,
    ChargingState Charging,
    int LowAt,
    string Sees,
    bool Emulates,
    string Error,
    bool AlsoBluetooth = false,
    bool IsIdle = false,
    string Profile = "",
    bool IsMuted = false,
    bool IsReady = false);

/// <summary>Decides which changes are worth a notification. Independent of the platform and time.</summary>
public sealed class Notices
{
    // Maximum wait for battery and emulation state.
    private const double SettleSeconds = 1.5;
    // Not all controllers report their battery.
    private const double KnowSeconds = 5;
    // Changing from cable to Bluetooth is not a disconnect.
    private const double GoneSeconds = 3;
    // Emulation restarts when its type is changed.
    private const double GamesSeconds = 1;
    // Phones disconnect whenever the screen turns off.
    private const double AwaySeconds = 60;
    private const int Critical = 5;

    private sealed class Pad
    {
        public PadNow Now;
        public double Since;
        public double? GoneAt;
        public bool IsTold, HasCharged, FullIsTold;
        public int LowTold = int.MaxValue;
        public (string Sees, bool Emulates, string Profile) Games, NewGames;
        public double GamesSince;
    }

    private readonly Dictionary<string, Pad> _pads = [];

    /// <param name="time">Current time in seconds.</param>
    public List<Notice> Step(double time, IEnumerable<PadNow> connected)
    {
        var notices = new List<Notice>();
        var all = connected.DistinctBy(p => p.Key).ToDictionary(p => p.Key);

        foreach (var (key, pad) in _pads.ToList())
        {
            if (!all.ContainsKey(key))
            {
                OnMissing(key, pad, time, notices);
            }
        }

        foreach (var now in all.Values)
        {
            Update(now, time, notices);
        }

        return notices;
    }

    // Handles a missing controller. It may reconnect right away, so the notification is delayed.
    private void OnMissing(string key, Pad pad, double time, List<Notice> notices)
    {
        pad.GoneAt ??= time;
        if (time - pad.GoneAt < GoneSeconds) return;

        _pads.Remove(key);
        if (!pad.IsTold) return;

        notices.Add(new(
            NoticeKind.Connection,
            key,
            Loc.T(pad.Now.IsIdle ? "notice.SwitchedOff" : "notice.Disconnected"),
            pad.Now.IsIdle ? $"{pad.Now.Name}. {Loc.T("notice.WasIdle")}" : pad.Now.Name,
            NoticeLight.Off,
            Charge(pad.Now)));
    }

    private void Update(PadNow now, double time, List<Notice> notices)
    {
        if (!_pads.TryGetValue(now.Key, out var pad))
        {
            _pads[now.Key] = pad = new Pad { Now = now, Since = time };
        }

        pad.GoneAt = null;
        if (pad.Now.IsBluetooth != now.IsBluetooth)
        {
            pad.IsTold = false;
            pad.Since = time;
        }

        if (pad.Now.IsMuted != now.IsMuted)
        {
            // Immediately, as a response to a button press.
            notices.Add(Microphone(now));
        }

        pad.Now = now;
        if (!pad.IsTold)
        {
            var waited = time - pad.Since;
            var isComplete = now.IsKnown && (now.IsReady || waited >= SettleSeconds);
            if (!isComplete && waited < KnowSeconds) return;

            pad.IsTold = true;
            pad.Games = pad.NewGames = (now.Sees, now.Emulates, now.Profile);
            notices.Add(Connected(now));

            // One notification per step.
            return;
        }

        if (now.IsKnown && Battery(pad, now) is { } battery)
        {
            notices.Add(battery);
        }

        if (Games(pad, now, time) is { } games)
        {
            notices.Add(games);
        }
    }

    private static Notice Microphone(PadNow pad) => new(
        NoticeKind.Microphone,
        pad.Key,
        Loc.T(pad.IsMuted ? "notice.MicrophoneIsOff" : "notice.MicrophoneIsOn"),
        $"{pad.Name}. {Loc.T(pad.IsMuted ? "notice.MuteTurnsItOn" : "notice.MuteTurnsItOff")}",
        pad.IsMuted ? NoticeLight.Red : NoticeLight.Green);

    private static Notice Connected(PadNow pad)
    {
        var how = pad.IsBluetooth ? "Bluetooth"
            : pad.AlsoBluetooth ? "USB + Bluetooth"
            : "USB";
        var games = pad.Emulates ? $"\n{Loc.TitleWithColon("tray.GamesSee")}{pad.Sees}" : "";

        return new(
            NoticeKind.Connection,
            pad.Key,
            Loc.T("notice.Connected"),
            $"{pad.Name}, {how}{games}",
            NoticeLight.Blue,
            Charge(pad));
    }

    private static NoticeBattery? Charge(PadNow pad) => pad.IsKnown ? new(pad.Battery, pad.Charging) : null;

    private readonly Dictionary<string, double> _phones = [];

    /// <summary>Notifies about newly connected phones. Short reconnects are ignored.</summary>
    public List<Notice> Phones(double time, IEnumerable<(string Id, string Name)> connected)
    {
        var notices = new List<Notice>();
        foreach (var (id, name) in connected)
        {
            if (!_phones.TryGetValue(id, out var last) || time - last > AwaySeconds)
            {
                notices.Add(new(
                    NoticeKind.Phone,
                    id,
                    Loc.T("notice.PhoneConnected"),
                    Loc.F("notice.PhoneControls", name),
                    NoticeLight.Blue));
            }

            _phones[id] = time;
        }

        return notices;
    }

    private static Notice? Battery(Pad pad, PadNow now)
    {
        if (now.Charging != ChargingState.Discharging)
        {
            pad.LowTold = int.MaxValue;
            pad.HasCharged |= now.Charging == ChargingState.Charging;
            if (now.Charging != ChargingState.Full || !pad.HasCharged || pad.FullIsTold)
            {
                return null;
            }

            pad.FullIsTold = true;
            return new(
                NoticeKind.Battery,
                now.Key,
                Loc.T("notice.Charged"),
                $"{now.Name}. {Loc.T("notice.UnplugIt")}",
                NoticeLight.Green,
                Charge(now));
        }

        pad.HasCharged = pad.FullIsTold = false;
        var low = now.Battery <= Critical ? Critical : now.LowAt;
        if (now.Battery > low || pad.LowTold <= low) return null;

        pad.LowTold = low;
        return new(
            NoticeKind.Battery,
            now.Key,
            Loc.T("notice.BatteryIsLow"),
            $"{now.Name}. {Loc.T("notice.PlugItIn")}",
            NoticeLight.Red,
            Charge(now));
    }

    private static Notice? Games(Pad pad, PadNow now, double time)
    {
        var games = (now.Sees, now.Emulates, now.Profile);
        if (games != pad.NewGames)
        {
            pad.NewGames = games;
            pad.GamesSince = time;
        }

        if (games == pad.Games || time - pad.GamesSince < GamesSeconds) return null;

        var before = pad.Games;
        pad.Games = games;

        if (!now.Emulates && now.Error != "")
        {
            return new(
                NoticeKind.Games,
                now.Key,
                Loc.T("notice.EmulationHasStopped"),
                $"{now.Name}. {Loc.T(now.Error)}",
                NoticeLight.Red);
        }

        if (now.Profile != before.Profile)
        {
            var name = now.Profile == "" ? Loc.T("games.Usual") : now.Profile;
            return new(
                NoticeKind.Games,
                now.Key,
                $"{Loc.TitleWithColon("games.Profile")}{name}",
                $"{now.Name}. {Loc.TitleWithColon("tray.GamesSee")}{now.Sees}",
                NoticeLight.Blue);
        }

        return new(
            NoticeKind.Games,
            now.Key,
            $"{Loc.TitleWithColon("tray.GamesSee")}{now.Sees}",
            $"{now.Name}. {Loc.T(now.Emulates ? "notice.EmulationIsOn" : "notice.EmulationIsOff")}",
            NoticeLight.Blue);
    }
}
