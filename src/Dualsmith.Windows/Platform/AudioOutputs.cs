// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace Dualsmith.Platform;

public static class AudioOutputs
{
    /// <summary>All audio outputs of Windows.</summary>
    public static async Task<List<(string Id, string Name)>> Find()
    {
        var found = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector());
        return [.. found
            .Where(d => d.IsEnabled)
            .Select(d => (EndpointId(d.Id), d.Name))
            .Where(d => d.Item1 != "")
            .OrderBy(d => d.Name)];
    }

    /// <summary>
    /// Converts "\\?\SWD#MMDEVAPI#{0.0.0.00000000}.{guid}#{kind}" to "{0.0.0.00000000}.{guid}", the id used by WASAPI.
    /// </summary>
    public static string EndpointId(string id) => id.Split('#') is [_, _, var endpoint, ..] ? endpoint : "";
}
