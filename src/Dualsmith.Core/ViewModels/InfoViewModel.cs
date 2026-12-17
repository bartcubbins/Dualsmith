// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Globalization;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <param name="IsSecret">Identifies this controller, like a serial number.</param>
public sealed record InfoRow(string Name, string Value, bool IsSecret = false)
{
    // No init accessors, because the XAML compiler generates setters for all of them.
    public string Name { get; } = Name;
    public string Value { get; } = Value;
    public bool IsSecret { get; } = IsSecret;
}

/// <summary>A group of related counters.</summary>
public sealed record InfoGroup(string Glyph, string Title, InfoRow[] Rows)
{
    private static readonly NumberFormatInfo Grouped = new() { NumberGroupSeparator = "\u00A0" };

    // Serial numbers are the only texts.
    internal static InfoGroup CreateGroup(string glyph, string title, List<UsageRow> rows) =>
        new(glyph, title, [.. rows.Select(r => new InfoRow(r.Name,
        r.Kind switch
        {
            UsageKind.Seconds => Duration(r.Value),
            UsageKind.Text => r.Text,
            _ => Count(r.Value)
        },
        r.Kind == UsageKind.Text))]);

    internal static string Count(long value) => value.ToString("#,0", Grouped);

    private static string Duration(uint seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.Days > 0
            ? Loc.F("info.DaysHoursMinutes", t.Days, t.Hours, t.Minutes)
            : Loc.F("info.HoursMinutes", t.Hours, t.Minutes);
    }
}

/// <summary>Device information and usage counters.</summary>
public sealed class InfoViewModel : ObservableObject
{
    /// <summary>Queries to the controller. They are slow and run in the background.</summary>
    public sealed record Questions(Func<byte, byte, byte[]?> Command, Func<byte[]?> Usage, Func<byte, byte[]?> Feature);

    private static readonly string[] Secrets =
    [
        "info.ControllerMAC", "info.PairedWith", "info.SerialNumber", "MCU Unique ID", "PCBA ID", "info.BatteryBarcode",
        "info.LeftStickModuleBarcode", "info.RightStickModuleBarcode", "Touchpad ID",
    ];

    // Read-only commands that are not on the page. Other commands (reset, memory unlock, calibration writes) change the
    // controller.
    private static readonly (byte, byte)[] AlsoAllowed = [(2, 6), (4, 3), (9, 2)];

    private readonly Questions _ask;
    private readonly bool _isEdge, _isBluetooth;
    private readonly int _updateVersion;

    public string Model { get; }
    public string Connection { get; }
    public string Firmware { get; }
    public InfoRow[] About { get; }
    /// <summary>Firmware, board and system information.</summary>
    public InfoRow[] Technical { get; }

    public InfoRow[] Factory { get; private set => SetProperty(ref field, value); } = [];
    public string FactoryNote { get; private set => SetProperty(ref field, value); } = "info.Reading";

    public InfoGroup[] Usage { get; private set => SetProperty(ref field, value); } = [];
    public string UsageNote { get; private set => SetProperty(ref field, value); } = "info.Reading";

    public string Charge { get; private set => SetProperty(ref field, value); } = "-";
    public string Color { get; private set => SetProperty(ref field, value); } = "-";
    public InfoRow[] Live { get; private set => SetProperty(ref field, value); } = [];

    /// <summary>Hidden values are not copied either.</summary>
    public Setting<bool> ShowSecrets { get; }

    // Manual reads.
    public string ReportId { get; set; } = "20";
    public string CommandText { get; set; } = "";
    public string Answer { get; private set => SetProperty(ref field, value); } = "";
    public AsyncRelayCommand ReadReport { get; }
    public AsyncRelayCommand RunCommand { get; }

    public InfoViewModel(
        InfoRow[] about, InfoRow[] technical, bool edge, bool bluetooth, FirmwareInfo? firmware, Questions ask)
    {
        About = about;
        Technical = technical;
        _isEdge = edge;
        _isBluetooth = bluetooth;
        _ask = ask;
        Model = edge ? "DualSense Edge" : "DualSense";
        Connection = bluetooth ? "Bluetooth" : "USB";
        Firmware = firmware?.UpdateVersionText ?? "-";
        _updateVersion = firmware?.UpdateVersion ?? 0;

        var shown = false;
        ShowSecrets = new(() => shown, v => shown = v);
        ReadReport = new AsyncRelayCommand(async () =>
        {
            if (byte.TryParse(ReportId, NumberStyles.HexNumber, null, out var id))
            {
                Publish(await Task.Run(() => ask.Feature(id)));
            }
        });
        RunCommand = new AsyncRelayCommand(async () =>
        {
            var parts = CommandText.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2
                || !byte.TryParse(parts[0], out var device)
                || !byte.TryParse(parts[1], out var action))
            {
                return;
            }

            if (!TestCommands.Known.Any(k => k.Device == device && k.Action == action)
                && !AlsoAllowed.Contains((device, action)))
            {
                Answer = Loc.T("info.ThisCommandIsNotOnThe");
            }
            else
            {
                Publish(await Task.Run(() => ask.Command(device, action)));
            }
        });
    }

    private void Publish(byte[]? data) =>
        Answer = data == null ? Loc.T("info.TheControllerDidNotAnswer") : TesterViewModel.Hex(data);

    public static InfoViewModel From(DualSenseDevice d) =>
        new(
            Describe(d),
            DescribeTechnically(d),
            d.IsEdge,
            d.IsBluetooth,
            d.Firmware,
            new(d.RunTestCommand, d.ReadUsageBlock, d.GetFeature));

    private static InfoRow Row(string name, string value) =>
        new(name, value, Secrets.Contains(name) && value is not ("info.NoAnswer" or "-"));

    private static InfoRow[] Describe(DualSenseDevice d) =>
    [
        Row("info.Model", d.ModelName),
        Row("common.Connection", d.IsBluetooth ? "Bluetooth" : "USB"),
        Row("info.Manufacturer", d.Manufacturer),
        Row("info.Name", d.Product),
        Row("VID / PID", Loc.F("info.VendorProductVersion", d.VendorId, d.ProductId, d.VersionNumber)),
        Row("info.ControllerMAC", d.Pairing?.DeviceMacText ?? "-"),
        Row("info.PairedWith", d.Pairing?.HostMacText ?? "-"),
    ];

    private static InfoRow[] DescribeTechnically(DualSenseDevice d)
    {
        var lines = new List<InfoRow>();
        if (d.Firmware is { } f)
        {
            lines.AddRange(new[]
            {
                Row("info.Board", f.Board),
                Row("info.FirmwareDate", $"{f.BuildDate} {f.BuildTime}"),
                Row("info.UpdateVersion", f.UpdateVersionText),
                Row("info.FirmwareVersion", FirmwareInfo.FormatVersion(f.FirmwareVersion)),
                Row("info.TypeSeries", $"{f.FwType:X4} / {f.SwSeries:X4}"),
                Row("Hardware info", $"{f.HardwareInfo:X8}"),
                Row("Device info", f.DeviceInfo),
                Row("SBL", FirmwareInfo.FormatVersion(f.SblFwVersion)),
                Row("Venom", FirmwareInfo.FormatVersion(f.VenomFwVersion)),
                Row("Spider DSP", FirmwareInfo.FormatVersion(f.SpiderDspFwVersion)),
            });
        }

        if (d.Imu is { } i)
        {
            lines.Add(Row("info.GyroscopeBias", $"{i.GyroPitchBias} {i.GyroYawBias} {i.GyroRollBias}"));
            lines.Add(Row("info.IMUCalibration", Convert.ToHexString(i.Raw)));
        }

        lines.Add(Row(
            "info.ReportLengths",
            Loc.F("info.InputOutputFeature", d.InputReportLength, d.OutputReportLength, d.FeatureReportLength)));
        lines.Add(Row("Instance ID", d.InstanceId));
        lines.Add(Row("info.Path", d.Path));

        return [.. lines];
    }

    /// <summary>Reads the factory data and usage counters, which takes a few seconds.</summary>
    public Task Load() => Task.WhenAll(LoadFactory(), LoadUsage());

    private async Task LoadFactory()
    {
        var rows = await Task.Run(() =>
        {
            var lines = new List<InfoRow>();
            foreach (var (name, device, action, length, isText) in TestCommands.Known)
            {
                var r = _ask.Command(device, action);
                var value = r == null ? "info.NoAnswer"
                    : isText ? FirmwareInfo.Ascii(r.AsSpan(0, length))
                    : Convert.ToHexString(r, 0, length);

                if (r != null && (device, action) == (1, 17))
                {
                    value = new string(value.Reverse().ToArray());
                }

                lines.Add(Row(name, value));
            }

            if (_ask.Command(2, 6) is { } mv)
            {
                lines.Add(Row(
                    "info.BatteryVoltage", Loc.F("info.Volts", BinaryPrimitives.ReadUInt16LittleEndian(mv) / 1000.0)));
            }

            return lines.ToArray();
        });
        var silent = _isBluetooth && rows.All(l => l.Value == "info.NoAnswer");
        FactoryNote = silent ? "info.TheControllerDidNotAnswerThese" : "";

        if (!silent)
        {
            Factory = rows;
        }
    }

    private async Task LoadUsage()
    {
        var stats = await Task.Run(() => UsageStats.Parse(_ask.Usage(), _isEdge, _updateVersion));
        if (stats == null)
        {
            UsageNote = _isBluetooth ? "info.TheControllerDidNotAnswerThese" : "info.TheControllerDidNotAnswer";
            return;
        }

        UsageNote = stats.IsFull ? "info.LifetimeCountersKeptByTheController" : "info.ThisFirmwareGivesOnlyTheTotal";
        var time = InfoGroup.CreateGroup("\uE823", "info.UsageTime", stats.Time);
        Usage = !stats.IsFull
            ? [time]
            :
            [
                time,
                InfoGroup.CreateGroup("\uE83E", "info.ConnectionsAndBattery", stats.Connections),
                InfoGroup.CreateGroup("\uE7FC", "info.ButtonPresses", stats.Buttons),
                InfoGroup.CreateGroup("\uE759", "common.Sticks", stats.Sticks)
            ];
    }

    /// <param name="bodyColor">Colour code reported by the controller, empty if unknown.</param>
    public void Update(InputState s, string bodyColor, double rateHz)
    {
        if (!s.IsFullReport) return;

        static string FormatYesNo(bool b) => Loc.T(b ? "info.Yes" : "info.No");

        Color = BodyColor.Find(bodyColor)?.Name ?? (bodyColor == "" ? "-" : bodyColor);
        Charge = $"{s.BatteryPercent}%";
        Live =
        [
            new("info.Charge", Charge),
            new("info.Power", s.Charging switch
            {
                ChargingState.Discharging => "info.OnBattery",
                ChargingState.Charging => "info.Charging",
                ChargingState.Full => "info.Charged",
                ChargingState.AbnormalVoltage => "info.ErrorVoltage",
                ChargingState.AbnormalTemperature => "info.ErrorTemperature",
                _ => "info.ChargingError",
            }),
            new("info.USBDataPower", $"{FormatYesNo(s.UsbData)} / {FormatYesNo(s.UsbPower)}"),
            new("info.BodyColor", Color),
            new("common.Headphones", FormatYesNo(s.HeadphonesPlugged)),
            new("common.HeadsetMicrophone", FormatYesNo(s.MicPlugged)),
            new("info.MicrophoneMuted", FormatYesNo(s.MicMuted)),
            new("info.TemperatureRaw", $"{s.Temperature}"),
            new("info.ReportRate", Loc.F("info.Hertz", rateHz)),
            new("info.SensorTime", Loc.F("info.Seconds", s.SensorTimestamp / 3_000_000.0)),
        ];
    }
}
