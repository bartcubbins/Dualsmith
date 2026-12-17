// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// A DualSense connected by cable, as seen by Windows. Feature reports are copied from the real controller.
/// </summary>
/// <param name="features">Feature reports of the physical controller by id, including the id in byte 0.</param>
/// <param name="sound">Include speaker and microphone. Not needed for a wired controller, which has its own.</param>
public sealed class VirtualDualSense(IReadOnlyDictionary<byte, byte[]> features, bool sound = true) : HidUsbDevice(
    About(sound),
    sound ? WithSound : WithoutSound,
    ReportDescriptor,
    NoInput(),
    [
        "Sony Interactive Entertainment",
        "DualSense Wireless Controller",
        PairingInfo.Parse(features.GetValueOrDefault(PairingId))?.DeviceMacText.Replace(":", "") ?? "1"
    ])
{
    private const byte InputReportId = 0x01, PairingId = 0x09;
    private const int SpeakerEndpoint = 1, MicrophoneEndpoint = 2;
    private const byte SpeakerInterface = 1, MicrophoneInterface = 2;

    // Offsets of the two touch points in the input report.
    private const int Finger0 = 33, Finger1 = 37;
    private const byte NoFinger = 0x80;

    // Feature reports read by games, with their length: motion calibration, address, firmware, hardware.
    private static readonly (byte Id, int Length)[] Readable = [(0x05, 41), (PairingId, 20), (0x20, 64), (0x22, 64)];

    // The real controller has no serial number. The version with audio needs one: Windows caches drivers per device,
    // and it may already know the version without audio on the same virtual port.
    private static byte[] About(bool sound) =>
    [
        18, 1,                       // length, type
        0x00, 0x02,                  // USB 2.0
        0, 0, 0,                     // class is defined by the interfaces
        64,                          // maximum packet size of endpoint 0
        0x4C, 0x05, 0xE6, 0x0C,      // vendor 054C, product 0CE6
        0x00, 0x01,                  // release 1.00
        1, 2, (byte)(sound ? 3 : 0), // string indexes: manufacturer, product, serial number
        1,                           // configurations
    ];

    /// <summary>Report descriptor of a DualSense connected by cable.</summary>
    public static readonly byte[] ReportDescriptor = Convert.FromHexString(
        "05010905A1018501093009310932093509330934150026FF007508950681020600FF0920950181020501093915002507" +
        "3500463B016514750495018142650005091901290F150025017501950F81020600FF0921950D81020600FF0922150026" +
        "FF0075089534810285020923952F9102850509339528B10285080934952FB102850909249513B102850A0925951AB102" +
        "850B09419529B102850C09429529B10285200926953FB102852109279504B10285220940953FB10285800928953FB102" +
        "85810929953FB1028582092A9509B1028583092B953FB1028584092C953FB1028585092D9502B10285A0092E9501B102" +
        "85E0092F953FB10285F00930953FB10285F10931953FB10285F20932950FB10285F40935953FB10285F509369503B102C0");

    // The configuration descriptor of the wired DualSense: interface 0 is audio control, 1 the speaker and motors, 2
    // the microphone, 3 HID.
    private static readonly byte[] WithSound = Convert.FromHexString(
        "0902E300040100C0FA"
            + "0904000000010100000A2401000149000201020C24020101010604330000000C2406020101030000000000"
            + "0924030301030402000C240204020403020300000009240605040103000009240306010101"
            + "0500"
            + "090401000001020000090401010101020000072401010101000B2402010402100180BB00"
            + "09050109880104000007250100000000"
            + "09040200000102000009040201010102000007240106010100"
            + "0B2402010202100180BB0009058205C40004000007250100000000"
            + "090403000203000000092111010001222101070584034000060705030340"
            + "0006");

    private static readonly byte[] WithoutSound = OneInterface(ReportDescriptor, 6);

    public override UsbSpeed Speed => UsbSpeed.High;

    /// <summary>Null if created without audio.</summary>
    public VirtualSoundCard? Sound { get; } = sound ? new VirtualSoundCard() : null;

    /// <summary>Reads all feature reports the virtual controller needs from the real one.</summary>
    public static Dictionary<byte, byte[]> ReadFeatures(Func<byte, byte[]?> read)
    {
        var result = new Dictionary<byte, byte[]>();
        foreach (var (id, length) in Readable)
        {
            byte[]? answer = null;

            // Responses occasionally get lost over Bluetooth.
            for (var i = 0; i < 3 && answer == null; i++)
            {
                answer = read(id) is { } a && a.Length > 0 && a[0] == id ? a : null;
            }

            if (answer == null) continue;

            Array.Resize(ref answer, length);
            // Use a different address, so that it is not mistaken for the same controller, see PairingInfo.IsVirtual.
            if (id == PairingId)
            {
                answer[6] |= PairingInfo.VirtualBit;
            }

            result[id] = answer;
        }

        return result;
    }

    private static byte[] NoInput()
    {
        var r = new byte[InputLength];
        r[0] = InputReportId;
        // Both sticks centred.
        r.AsSpan(1, 4).Fill(128);
        r[8] = (byte)DPad.None;
        r[Finger0] = r[Finger1] = NoFinger;

        return r;
    }

    /// <summary>Builds the input report from the real one with the remapped sticks, triggers and buttons.</summary>
    /// <param name="state">State block of the input report, which is the same over USB and Bluetooth.</param>
    public static byte[] InputReport(ReadOnlySpan<byte> state, VirtualState v, byte number)
    {
        var r = new byte[InputLength];
        r[0] = InputReportId;
        state[..Math.Min(state.Length, InputLength - 1)].CopyTo(r.AsSpan(1));

        r[1] = Ds4Report.Axis(v.LX);
        r[2] = Ds4Report.Axis(v.LY);
        r[3] = Ds4Report.Axis(v.RX);
        r[4] = Ds4Report.Axis(v.RY);
        r[5] = Ds4Report.Trigger(v.LT);
        r[6] = Ds4Report.Trigger(v.RT);
        r[7] = number;

        var buttons = Ds4Report.ButtonBits(v);
        r[8] = (byte)buttons;
        r[9] = (byte)(buttons >> 8);

        // PS and touchpad come from the profile, the mute button from the real controller.
        var guide = v.Buttons.Contains(VirtualButton.Guide) ? 0x01 : 0;
        var click = v.Buttons.Contains(VirtualButton.TouchpadClick) ? 0x02 : 0;
        r[10] = (byte)(guide | click | r[10] & 0x04);

        if (!v.Touches)
        {
            r[Finger0] = r[Finger1] = NoFinger;
        }

        return r;
    }

    public override bool Receive(int endpoint, ReadOnlySpan<byte> data)
    {
        if (endpoint != SpeakerEndpoint) return base.Receive(endpoint, data);
        if (Sound is not { IsPlaying: true }) return false;

        Sound.Write(data);
        return true;
    }

    public override int Stream(int endpoint, Span<byte> packet) =>
        endpoint == MicrophoneEndpoint && Sound is { IsRecording: true } ? Sound.ReadMicrophone(packet) : -1;

    protected override void Start()
    {
        Sound?.SetPlaying(false);
        Sound?.SetRecording(false);
    }

    /// <summary>Audio interfaces have the settings 0 (closed) and 1 (open), all others only 0.</summary>
    protected override bool Choose(byte number, byte setting)
    {
        switch (number)
        {
            case SpeakerInterface when setting <= 1:
                Sound!.SetPlaying(setting == 1);
                return true;
            case MicrophoneInterface when setting <= 1:
                Sound!.SetRecording(setting == 1);
                return true;
            default: return setting == 0;
        }
    }

    protected override byte GetSetting(byte number) => number switch
    {
        SpeakerInterface when Sound is { IsPlaying: true } => 1,
        MicrophoneInterface when Sound is { IsRecording: true } => 1,
        _ => 0,
    };

    protected override byte[]? Answer(byte id) => features.GetValueOrDefault(id);

    /// <summary>
    /// Handles the volume requests of the USB audio class. The control is in the high byte of wValue, the unit in
    /// wIndex.
    /// </summary>
    protected override byte[]? HandleSpecial(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data) =>
        (setup[0], setup[1]) is (0x21, 0x01) or (0xA1, >= 0x81 and <= 0x84)
            ? Sound?.Request(setup[1], setup[5], setup[3], data)
            : base.HandleSpecial(setup, data);
}
