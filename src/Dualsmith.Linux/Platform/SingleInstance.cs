// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net.Sockets;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>
/// Allows one instance per data folder. Another instance asks the first one to show its window through a socket in that
/// folder.
/// </summary>
internal sealed class SingleInstance(string folder) : IDisposable
{
    private readonly string _lockPath = Path.Combine(folder, "running.lock");
    private readonly string _socketPath = Path.Combine(folder, "show.socket");
    private FileStream? _lock;
    private Socket? _socket;

    /// <summary>Another instance was started. Raised on a background thread.</summary>
    public event Action? Wanted;

    /// <returns>False if another instance is running, which was asked to show its window.</returns>
    public bool TryAcquire(bool showOther)
    {
        Directory.CreateDirectory(folder);
        try
        {
            // The lock is released when the process exits, even if it is killed.
            _lock = new FileStream(_lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            if (showOther)
            {
                NotifyRunningInstance();
            }

            return false;
        }

        Listen();
        return true;
    }

    private void NotifyRunningInstance()
    {
        try
        {
            using var socket = NewSocket();
            socket.Connect(new UnixDomainSocketEndPoint(_socketPath));
        }
        catch (SocketException ex)
        {
            ErrorLog.Once("Showing the other copy", ex);
        }
    }

    private static Socket NewSocket() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

    private void Listen()
    {
        try
        {
            // Left behind by a killed process.
            File.Delete(_socketPath);
            _socket = NewSocket();
            _socket.Bind(new UnixDomainSocketEndPoint(_socketPath));
            _socket.Listen();
            _ = Answer(_socket);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ArgumentException)
        {
            // The path may be too long for a socket.
            ErrorLog.Once("Waiting for other copies", ex);
        }
    }

    private async Task Answer(Socket socket)
    {
        try
        {
            while (true)
            {
                using var other = await socket.AcceptAsync();
                Wanted?.Invoke();
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // The app is exiting.
        }
    }

    public void Dispose()
    {
        _socket?.Dispose();
        _lock?.Dispose();
    }
}
