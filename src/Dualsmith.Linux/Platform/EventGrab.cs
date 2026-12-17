// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

// Workaround for a bug in the kernel driver hid-playstation, see KernelPatch for the fix.
//
// Over Bluetooth the DualSense sends two kinds of input reports with the same id (0x31), length (78 bytes) and CRC:
//
//   byte 1, bit 1 = 0   controller state: buttons, sticks, sensors, touchpad, starting at byte 2
//   byte 1, bit 1 = 1   microphone audio: an Opus frame of 71 bytes, starting at byte 3
//
// dualsense_parse_report() only checks the id, the length and the CRC, so it also parses the audio as controller state.
// While the microphone is on, this produces random button presses, stick movements and touchpad clicks. The driver
// never enables the microphone itself, but any program can do so through hidraw, see SoundReports.Microphone.
//
// IHidDevice.ReserveInput grabs the event devices (EVIOCGRAB) while the microphone is on. If that fails, the microphone
// stays off.
//
// This does not help against a second effect of the bug: the audio also "presses" the Mute button, and the driver
// responds by toggling the microphone in the controller, up to 47 times per second. That can only be fixed in the
// driver, so the app recommends a cable or another microphone. Measurements:
// https://lore.kernel.org/all/20261226134844.9258-1-pashadubrova@gmail.com/
//
// Once a kernel contains the fix, set KernelPatch.Since and update docs/using.md. The warning and ReserveInput are then
// disabled on newer kernels. When most users have such a kernel, KernelPatch, GrabReason.Microphone and ReserveInput can
// be removed. The rule for "event*" in 70-dualsmith.rules is still needed to hide the touchpad during emulation.

/// <summary>Reasons for grabbing a controller's input.</summary>
[Flags]
internal enum GrabReason { None = 0, Emulation = 1, Microphone = 2 }

/// <summary>
/// Grabs the event devices of the physical controller, so that other programs see no input from it. Programs that use
/// hidraw, such as Steam, are not affected: Linux has no way to hide it from programs of the same user.
/// </summary>
internal sealed class EventGrab : IPadHiding, IDisposable
{
    /// <summary>Shared, because Linux allows only one exclusive owner per device.</summary>
    public static EventGrab Shared { get; } = new();

    private readonly Lock _lock = new();
    private readonly Dictionary<string, (GrabReason Reasons, Dictionary<string, SafeFileHandle> Files)> _taken = [];

    // EVIOCGRAB
    private static readonly nuint Grab = Order.WriteCode('E', 0x90, sizeof(int));

    public bool IsAvailable(out string error)
    {
        error = "";
        return true;
    }

    public bool Hide(string instanceId, out string error)
    {
        error = TryGrab(instanceId, GrabReason.Emulation) ? "" : "emulation.CouldNotTakeTheInput";
        return error == "";
    }

    public bool Unhide(string instanceId) => Release(instanceId, GrabReason.Emulation);

    /// <param name="instanceId">Device name in /dev.</param>
    /// <returns>True if all event devices were grabbed. Partial success is kept.</returns>
    public bool TryGrab(string instanceId, GrabReason reason)
    {
        lock (_lock)
        {
            var (reasons, files) = _taken.GetValueOrDefault(instanceId, (GrabReason.None, []));
            var all = Events(instanceId);

            // The kernel releases the grab when the file is closed, even if the app is killed.
            foreach (var path in all.Where(path => !files.ContainsKey(path)))
            {
                var file = Libc.Open(path, Libc.ReadOnly | Libc.NonBlocking);
                if (!file.IsInvalid && Libc.Control(file, Grab, 1) == 0)
                {
                    files.Add(path, file);
                }
                else
                {
                    file.Dispose();
                }
            }

            _taken[instanceId] = (reasons | reason, files);
            return all.All(files.ContainsKey);
        }
    }

    /// <summary>Releases the device once there are no other reasons left.</summary>
    /// <returns>True if it was grabbed for this reason.</returns>
    public bool Release(string instanceId, GrabReason reason)
    {
        lock (_lock)
        {
            if (!_taken.TryGetValue(instanceId, out var taken) || !taken.Reasons.HasFlag(reason))
            {
                return false;
            }

            if ((taken.Reasons & ~reason) is var rest and not GrabReason.None)
            {
                _taken[instanceId] = (rest, taken.Files);
            }
            else
            {
                Remove(instanceId);
            }

            return true;
        }
    }

    private void Remove(string instanceId)
    {
        if (!_taken.Remove(instanceId, out var taken)) return;

        foreach (var file in taken.Files.Values)
        {
            file.Dispose();
        }
    }

    // On Linux the gamepad, the touchpad and the motion sensors are separate input devices.
    private static List<string> Events(string instanceId)
    {
        var inputs = $"{PadSearch.DeviceFolder(instanceId)}/input";
        try
        {
            return [.. Directory.EnumerateDirectories(inputs, "input*")
                .SelectMany(i => Directory.EnumerateDirectories(i, "event*"))
                .Select(e => $"/dev/input/{Path.GetFileName(e)}")];
        }
        catch (IOException)
        {
            // There is nothing to hide.
            return [];
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var id in _taken.Keys.ToArray())
            {
                Remove(id);
            }
        }
    }
}
