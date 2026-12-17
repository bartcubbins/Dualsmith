// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;
using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace Dualsmith.ScreenLight;

/// <summary>
/// Screen cast session of the desktop portal, which Wayland requires. The user selects a screen in a dialog and the
/// choice is remembered. Valid until disposed.
/// </summary>
internal sealed class ScreenPermission : IDisposable
{
    private const string
        Service = "org.freedesktop.portal.Desktop",
        Folder = "/org/freedesktop/portal/desktop",
        ScreenCast = "org.freedesktop.portal.ScreenCast";

    private readonly DBusConnection _bus = new(DBusAddress.Session!);
    private int _questions;

    // The restore token, which avoids asking the user again. Each token is valid once and is replaced by a new one.
    private static string TokenFile => Path.Combine(SettingsStore.UsualFolder, "screen-permission");

    /// <summary>PipeWire connection.</summary>
    public SafeFileHandle Remote { get; private set; } = new();

    /// <summary>PipeWire node of the screen.</summary>
    public uint Stream { get; private set; }

    /// <returns>Null if the user has declined.</returns>
    public static async Task<ScreenPermission?> RequestAccess(CancellationToken cancel)
    {
        var permission = new ScreenPermission();
        try
        {
            if (await permission.Request(cancel)) return permission;
        }
        catch
        {
            permission.Dispose();
            throw;
        }

        permission.Dispose();
        return null;
    }

    private async Task<bool> Request(CancellationToken cancel)
    {
        const uint monitor = 1, withoutPointer = 1, untilTakenBack = 2;
        await _bus.ConnectAsync();

        var made = await SendRequest(
            "CreateSession",
            "a{sv}",
            (ref MessageWriter _) => { },
            new() { ["session_handle_token"] = "dualsmith" },
            cancel);
        if (made == null) return false;

        var session = made["session_handle"].GetString();
        var wanted = new Dictionary<string, VariantValue>
        {
            ["types"] = monitor,
            ["cursor_mode"] = withoutPointer,
            ["persist_mode"] = untilTakenBack
        };

        if (File.Exists(TokenFile))
        {
            wanted["restore_token"] = await File.ReadAllTextAsync(TokenFile, cancel);
        }

        if (await SendRequest("SelectSources", "oa{sv}", WriteSession, wanted, cancel) == null)
        {
            return false;
        }

        var answer = await SendRequest("Start", "osa{sv}", WriteSessionAndWindow, [], cancel);
        if (answer == null) return false;

        if (answer.TryGetValue("restore_token", out var token))
        {
            await File.WriteAllTextAsync(TokenFile, token.GetString(), cancel);
        }

        Stream = answer["streams"].GetItem(0).GetItem(0).GetUInt32();
        Remote = await _bus.CallMethodAsync(
            Call("OpenPipeWireRemote", "oa{sv}", WriteSession, []),
            static (message, _) => message.GetBodyReader().ReadHandle<SafeFileHandle>());

        return true;

        void WriteSession(ref MessageWriter writer) => writer.WriteObjectPath(session);

        void WriteSessionAndWindow(ref MessageWriter writer)
        {
            writer.WriteObjectPath(session);
            // Parent window, only used for placing the dialog.
            writer.WriteString("");
        }
    }

    private delegate void Write(ref MessageWriter writer);

    private MessageBuffer Call(string method, string signature, Write begin, Dictionary<string, VariantValue> options)
    {
        var writer = _bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, Folder, ScreenCast, method, signature);
            begin(ref writer);
            writer.WriteDictionary(options);

            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    // The portal replies with a signal, because the user may have to confirm first. Returns null if the request was
    // declined.
    private async Task<Dictionary<string, VariantValue>?> SendRequest(
        string method,
        string signature,
        Write begin,
        Dictionary<string, VariantValue> options,
        CancellationToken cancel)
    {
        var name = $"dualsmith{++_questions}";
        var sender = _bus.UniqueName!.TrimStart(':').Replace('.', '_');
        var answered = new TaskCompletionSource<(uint Result, Dictionary<string, VariantValue> More)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        using var watch = await _bus.WatchSignalAsync(
            Service, $"{Folder}/request/{sender}/{name}", "org.freedesktop.portal.Request", "Response",
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (reader.ReadUInt32(), reader.ReadDictionaryOfStringToVariantValue());
            },
            signal =>
            {
                if (signal.HasValue)
                {
                    answered.TrySetResult(signal.Value);
                }
                else if (signal.IsCompletion)
                {
                    answered.TrySetException(signal.Exception);
                }
            },
            ObserverFlags.EmitOnConnectionClosed, emitOnCapturedContext: false);

        await _bus.CallMethodAsync(Call(method, signature, begin, new(options) { ["handle_token"] = name }));
        var (result, more) = await answered.Task.WaitAsync(cancel);
        return result == 0 ? more : null;
    }

    /// <summary>The portal ends the session when its owner disconnects.</summary>
    public void Dispose()
    {
        Remote.Dispose();
        _bus.Dispose();
    }
}
