// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>
/// By default only root can access hidraw and create virtual devices. A udev rule grants this to the logged-in user. It
/// is installed once and requires the administrator password.
/// </summary>
internal static class SystemAccess
{
    private const string Rule = "70-dualsmith.rules", Ports = "71-dualsmith-usb.rules", Modules = "dualsmith.conf";

    /// <summary>Permissions are missing.</summary>
    public static bool IsNeeded => !VirtualInput.IsAllowed || Ds4Backend.IsForbidden || IsRuleOld;

    // An older version of the app has installed its rule. It takes precedence over the rule of a package, so it must be
    // replaced there too.
    private static bool IsRuleOld
    {
        get
        {
            try
            {
                var file = $"/etc/udev/rules.d/{Rule}";
                return File.Exists(file) && File.ReadAllText(file) != Text(Rule);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    // Installs the files, loads the modules for virtual devices and applies the new rules to existing devices. The
    // contents are passed as arguments, because another program could modify a temporary file before it is copied as
    // root. The virtual USB ports are two files in /sys that only support an owner, so they are assigned to the user
    // who entered the password. Not every kernel has them, which must not stop the rest.
    private const string Script =
        """
        umask 022 &&
        mkdir -p /etc/udev/rules.d /etc/modules-load.d &&
        printf "%s" "$1" > "/etc/udev/rules.d/$3" &&
        printf "%s" "$2" > "/etc/modules-load.d/$5" &&
        { modprobe uinput; modprobe uhid; true; } &&
        if [ -n "$PKEXEC_UID" ] && modprobe vhci-hcd; then
            echo vhci-hcd >> "/etc/modules-load.d/$5" &&
            printf 'ACTION=="bind|change", SUBSYSTEM=="platform", KERNEL=="vhci_hcd.*", %s\n' \
                "RUN+=\"/bin/chown $PKEXEC_UID /sys%p/attach /sys%p/detach\"" > "/etc/udev/rules.d/$4"
        fi &&
        udevadm control --reload &&
        udevadm trigger --subsystem-match=hidraw --subsystem-match=misc --action=change &&
        udevadm trigger --subsystem-match=input --sysname-match='event*' --action=change &&
        udevadm trigger --subsystem-match=platform --sysname-match='vhci_hcd.*' --action=change &&
        udevadm settle --timeout=5
        """;

    private static string Text(string file)
    {
        using var stream = typeof(SystemAccess).Assembly.GetManifestResourceStream(file)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>The system prompts for the password, the app never sees it.</summary>
    /// <returns>Error message, empty on success.</returns>
    public static async Task<string> Allow()
    {
        var command = new ProcessStartInfo("pkexec") { UseShellExecute = false };
        string[] arguments =
        [
            "/bin/sh", "-c", Script, "dualsmith", Text(Rule), Text(Modules), Rule, Ports, Modules
        ];

        foreach (var argument in arguments)
        {
            command.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(command)!;
            await process.WaitForExitAsync();
            const int dismissed = 126;

            return process.ExitCode switch
            {
                0 => "",
                dismissed => "system.AccessWasNotGiven",
                var code => Loc.F("system.AccessFailed", code)
            };
        }
        catch (Win32Exception ex)
        {
            ErrorLog.Once("Access", ex);
            // Minimal system without polkit.
            return "system.NoPolkit";
        }
    }
}
