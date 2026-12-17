// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Calibration;

public enum NvsState { Unknown, Locked, Unlocked, PendingReboot }

public sealed class CalibrationException(string message) : Exception(Loc.T(message));

/// <summary>
/// Stick calibration stored inside the controller, based on the implementation in dualshock-tools.
/// Everything is applied to the controller's RAM first; <see cref="SavePermanently"/> commits it to flash.
/// Methods block, call them from a worker thread. USB only.
/// </summary>
public sealed class HardwareCalibration
{
    /// <summary>Number of 16-bit calibration values for both sticks.</summary>
    public const int FineTuneCount = 12;

    // Feature reports. A test command consists of a device inside the controller, an action and its arguments. It is
    // written to 0x80 and the response is read from 0x81. Stick calibration uses a separate pair.
    internal const byte TestCommand = TestCommands.Request, TestAnswer = TestCommands.Answer;
    internal const byte StickCommand = 0x82, StickAnswer = 0x83;

    /// <summary>Device ids of the test commands. NVS is the non-volatile memory.</summary>
    internal const byte Nvs = 3, FineTune = 12, EdgeModule = 21;

    /// <summary>Status byte: command completed.</summary>
    internal const byte Finished = TestCommands.Finished;

    // Stick command: action, always 1, target.
    internal const byte Begin = 1, End = 2, Sample = 3;
    private const byte Center = 1, Range = 2;

    // Response: 0x83, 1, target, and one of these.
    internal const byte Running = 1, Done = 2, DoneEdge = 3;

    private readonly IFeatureTransport _io;
    private readonly object _lock;
    private readonly bool _edge;
    private readonly Action<int> _sleep;

    public HardwareCalibration(DualSenseDevice device) : this(
        device, device.IsEdge, device.CommandLock, Thread.Sleep) { }

    public HardwareCalibration(IFeatureTransport io, bool edge, object commandLock, Action<int> sleep)
    {
        _io = io;
        _edge = edge;
        _lock = commandLock;
        _sleep = sleep;
    }

    /// <summary>Returns the reason why calibration must not be attempted, or null when it is fine.</summary>
    public string? GetBlockReason(bool bluetooth, FirmwareInfo? fw)
    {
        if (bluetooth) return "calibration.WritingTheCalibrationWorksOnlyOver";
        if (fw == null) return "calibration.CouldNotReadTheFirmwareVersion";

        if (!int.TryParse(fw.BuildDate.Trim().Split(' ').Last(), out var year))
        {
            return "calibration.UnrecognizedFirmwareDateThisMayBe";
        }

        if (year > DateTime.Now.Year) return "calibration.TheFirmwareDateIsInThe";

        if (year <= 2021)
        {
            // Command not supported by this firmware.
            return "calibration.TheFirmwareIsTooOld";
        }

        if (GetNvsState() == NvsState.PendingReboot)
        {
            return "calibration.TheControllerIsWaitingForA";
        }

        if (ReadFineTune() == null) return "calibration.TheControllerDoesntReturnCalibrationData";
        return null;
    }

    public void CenterBegin() =>
        Command(Begin, Center, "calibration.StartingCenterCalibration", Answer(Center, Running));

    public void CenterSample() => Command(Sample, Center, "calibration.MeasuringTheCenter", Answer(Center, Running));

    public void CenterEnd()
    {
        const string what = "calibration.FinishingCenterCalibration";
        if (_edge)
        {
            // The Edge requires the command twice, and some units answer the second one with a different code.
            Command(End, Center, what, Answer(Center, Running));
            Command(End, Center, what, Answer(Center, DoneEdge), 0x83010312);
        }
        else
        {
            Command(End, Center, what, Answer(Center, Done));
        }
    }

    public void RangeBegin() => Command(Begin, Range, "calibration.StartingRangeCalibration", Answer(Range, Running));

    public void RangeEnd()
    {
        const string what = "calibration.FinishingRangeCalibration";
        if (_edge)
        {
            Command(End, Range, what, Answer(Range, Running));
            Command(End, Range, what, Answer(Range, DoneEdge));
        }
        else
        {
            Command(End, Range, what, Answer(Range, Done));
        }
    }

    public ushort[]? ReadFineTune()
    {
        lock (_lock)
        {
            const byte read = 2, readEdge = 4;
            if (!Send(TestCommand, [FineTune, _edge ? readEdge : read])) return null;

            // The response takes a moment.
            _sleep(100);
            var r = _io.GetFeature(TestAnswer);

            // Report id, device, action, state, values.
            const int header = 4;
            if (r == null || r.Length < header + FineTuneCount * 2) return null;

            if (r[0] != TestAnswer || r[1] != FineTune || r[2] is not (read or readEdge) || r[3] != Finished)
            {
                return null;
            }

            var values = new ushort[FineTuneCount];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(header + i * 2));
            }

            return values;
        }
    }

    /// <summary>Writes the 12 values to RAM and reads them back to make sure they were accepted.</summary>
    public void WriteFineTune(ushort[] values)
    {
        if (values.Length != FineTuneCount)
        {
            throw new ArgumentException(Loc.T("calibration.TwelveValuesAreRequired"));
        }

        lock (_lock)
        {
            WriteFineTuneCore(values);
            _sleep(100);

            var back = ReadFineTune();
            if (back == null || !back.SequenceEqual(values))
            {
                throw new CalibrationException("calibration.TheControllerDidNotAcceptThe");
            }
        }
    }

    private void WriteFineTuneCore(ushort[] values)
    {
        const byte write = 1;
        var p = new byte[2 + FineTuneCount * 2];
        p[0] = FineTune;
        p[1] = write;

        for (var i = 0; i < FineTuneCount; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(2 + i * 2), values[i]);
        }

        if (!Send(TestCommand, p))
        {
            throw new CalibrationException("calibration.CouldNotSendTheCalibrationValues");
        }
    }

    public NvsState GetNvsState()
    {
        lock (_lock)
        {
            const byte ask = 3;
            if (!Send(TestCommand, [Nvs, ask])) return NvsState.Unknown;

            var r = _io.GetFeature(TestAnswer);
            if (r == null) return NvsState.Unknown;

            // Device, action, state, locked.
            return BinaryPrimitives.ReadUInt32BigEndian(r.AsSpan(1)) switch
            {
                0x03030201 => NvsState.Locked,
                0x03030200 => NvsState.Unlocked,
                0x15010100 => NvsState.PendingReboot,
                _ => NvsState.Unknown,
            };
        }
    }

    /// <summary>
    /// Commits the current RAM calibration to flash. The memory is always locked again, even on failure.
    /// </summary>
    public void SavePermanently()
    {
        // Interrupted if the next entry is missing.
        Journal.Note("The calibration is being written into the controller");
        lock (_lock)
        {
            if (!_edge)
            {
                try { NvsUnlock(); }
                finally { NvsLock(); }
            }
            else
            {
                SaveEdge();
            }

            if (GetNvsState() == NvsState.Unlocked)
            {
                throw new CalibrationException("calibration.TheControllersMemoryIsStillUnlocked");
            }

            Journal.Note("The calibration is in the controller");
        }
    }

    // The stick modules of the DualSense Edge have their own memory: unlock, write the values again, lock. The order
    // and the delays are taken from dualshock-tools.
    private void SaveEdge()
    {
        _sleep(100);
        try
        {
            Module(open: true, 0);
            Module(open: true, 1);
            NvsUnlock();
            _sleep(50);
            var data = ReadFineTune() ?? throw new CalibrationException("calibration.CouldNotReadTheStickModule");

            _sleep(50);
            WriteFineTuneCore(data);
            _sleep(100);
            Module(open: false, 0);
            Module(open: false, 1);
            _sleep(100);
        }
        finally
        {
            NvsLock();
        }

        _sleep(250);
    }

    // Index: 0 = left, 1 = right.
    private void Module(bool open, byte index)
    {
        // Undocumented argument for each action.
        var (action, argument) = open ? ((byte)6, (byte)11) : ((byte)4, (byte)8);
        if (Send(TestCommand, [EdgeModule, action, index, argument]))
        {
            _sleep(200);

            // Up to 500 ms.
            for (var i = 0; i < 10; i++)
            {
                var r = _io.GetFeature(TestAnswer);
                if (r != null && r[1] == EdgeModule && r[2] == action && r[3] == Finished) return;

                _sleep(50);
            }
        }

        throw new CalibrationException(index == 0
            ? "calibration.TheLeftStickModuleDidNot"
            : "calibration.TheRightStickModuleDidNot");
    }

    private void NvsUnlock()
    {
        // The last four numbers are the password, which is the same for all controllers.
        const byte unlock = 2;
        if (!Send(TestCommand, [Nvs, unlock, 101, 50, 64, 12]) || _io.GetFeature(TestAnswer) == null)
        {
            throw new CalibrationException("calibration.CouldNotUnlockTheControllersMemory");
        }
    }

    public void NvsLock()
    {
        lock (_lock)
        {
            const byte close = 1;
            if (!Send(TestCommand, [Nvs, close]) || _io.GetFeature(TestAnswer) == null)
            {
                throw new CalibrationException("calibration.CouldNotLockTheControllersMemory");
            }
        }
    }

    private static uint Answer(byte target, byte state) => 0x83010000u | (uint)target << 8 | state;

    // What: text key that describes the operation for error messages. expected: any other response is an error.
    private void Command(byte action, byte target, string what, params uint[] expected)
    {
        lock (_lock)
        {
            if (!Send(StickCommand, [action, 1, target]))
            {
                throw new CalibrationException(Loc.F("calibration.TheCommandWasNotSent", Loc.T(what)));
            }

            var r = _io.GetFeature(StickAnswer)
                ?? throw new CalibrationException(Loc.F("calibration.NoAnswer", Loc.T(what)));
            var status = BinaryPrimitives.ReadUInt32BigEndian(r);
            if (!expected.Contains(status))
            {
                throw new CalibrationException(Loc.F("calibration.TheControllerReturned0x", Loc.T(what), status));
            }
        }
    }

    private bool Send(byte id, ReadOnlySpan<byte> payload)
    {
        // Feature reports have a fixed length.
        var b = new byte[64];
        b[0] = id;
        payload.CopyTo(b.AsSpan(1));

        return _io.SetFeature(b);
    }
}
