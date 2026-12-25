// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>
/// Mutes OBS and Discord on the audio devices of controllers. Games send their haptics there as audio, and recording
/// the audio of a program includes all its devices, so viewers would hear the haptics as a buzz. While a program is
/// recording, the volume mixer lists it for each of these devices. Its volume there only changes the recording.
/// </summary>
/// <remarks>
/// OBS: https://obsproject.com/forum/threads/dualsense-vibration-haptic-feedback-being-recorded.180541/
/// Discord: https://steamcommunity.com/app/2651280/discussions/0/599643530220017329
/// </remarks>
internal sealed class Recorders : IRecorders
{
    // ERole.
    private const int Multimedia = 1, Communications = 2;

    private static readonly string[] Obs = ["obs64.exe", "obs32.exe"];
    private static readonly string[] Discord = ["Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe"];

    // Sessions muted here. Those muted by the user stay that way.
    private readonly HashSet<string> _muted = [];

    public void Mute(bool on)
    {
        var devices = Wasapi.Devices();
        var (main, calls) = (GetId(FindDefault(devices, Multimedia)), GetId(FindDefault(devices, Communications)));

        foreach (var output in Wasapi.ActiveOutputs(devices).Where(Wasapi.IsController))
        {
            var id = GetId(output);
            foreach (var session in Wasapi.Sessions(output))
            {
                session.GetProcessId(out var process);
                var program = Path.GetFileName(OpenPrograms.GetFile(process));
                var isDiscord = Discord.Contains(program, StringComparer.OrdinalIgnoreCase);
                if (!isDiscord && !Obs.Contains(program, StringComparer.OrdinalIgnoreCase)) continue;

                // The game itself or the voices of others are played through the controller.
                var isNeeded = id == main || isDiscord && id == calls;
                SetMuted(session, on && !isNeeded);
            }
        }
    }

    private void SetMuted(Wasapi.IAudioSessionControl2 session, bool wanted)
    {
        session.GetSessionInstanceIdentifier(out var id);
        var volume = (Wasapi.ISimpleAudioVolume)session;
        volume.GetMute(out var isMuted);

        if (wanted && !isMuted)
        {
            volume.SetMute(true, 0);
            _muted.Add(id);
        }
        else if (!wanted && _muted.Remove(id))
        {
            volume.SetMute(false, 0);
        }
    }

    public string Problem
    {
        get
        {
            var devices = Wasapi.Devices();
            if (IsController(Multimedia)) return "overlay.ControllerIsTheOutput";

            return IsController(Communications) ? "overlay.ControllerPlaysCalls" : "";

            bool IsController(int role) => FindDefault(devices, role) is { } device && Wasapi.IsController(device);
        }
    }

    private static Wasapi.IMMDevice? FindDefault(Wasapi.IMMDeviceEnumerator devices, int role)
    {
        try
        {
            devices.GetDefaultAudioEndpoint(0, role, out var device);
            return device;
        }
        catch (COMException)
        {
            // No audio output.
            return null;
        }
    }

    private static string? GetId(Wasapi.IMMDevice? device)
    {
        if (device == null) return null;

        device.GetId(out var id);
        return id;
    }
}
