// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Settings;

public enum AudioOutput { Default, Headphones, Speaker, Both }

/// <summary>Volumes 0..1, null = not set, keeps the value of the controller.</summary>
public sealed class AudioSettings
{
    public double? Headphones { get; set; }
    public double? Speaker { get; set; }
    public double? Microphone { get; set; }
    public AudioOutput Output { get; set; }

    /// <summary>Streams all PC audio to the controller over Bluetooth.</summary>
    public bool PcSoundOverBluetooth { get; set; }

    /// <summary>Output device to capture, null for the default one.</summary>
    public string? SoundSource { get; set; }
}
