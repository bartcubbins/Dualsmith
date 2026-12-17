// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace Dualsmith.Core.Background;

/// <summary>
/// IPC endpoint: a Unix domain socket in the data folder, or a named pipe derived from it on Windows. Unlike a file, a
/// pipe has no problems with long paths or the folders of Store apps. Only accessible to the same user.
/// </summary>
internal abstract class LinkPlace : IDisposable
{
    /// <summary>
    /// Creates the socket. Throws on failure. The caller must make sure that no other instance is running.
    /// </summary>
    /// <param name="path">Path of the socket.</param>
    public static LinkPlace Create(string path) =>
        OperatingSystem.IsWindows() ? new PipePlace(GetName(path)) : new SocketPlace(path);

    public abstract Task<Stream> Accept(CancellationToken stop);

    public abstract void Dispose();

    /// <summary>Connects from the window process.</summary>
    public static async Task<Stream> Open(string path, CancellationToken stop)
    {
        if (!OperatingSystem.IsWindows()) return await SocketPlace.Open(path, stop);

        var pipe = new NamedPipeClientStream(
            ".", GetName(path), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(stop);
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    private static string GetName(string path) =>
        "Dualsmith.Window." + Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..16];

    private sealed class PipePlace : LinkPlace
    {
        private const int BufferSize = 64 * 1024;

        private readonly string _name;
        private NamedPipeServerStream _next;

        public PipePlace(string name)
        {
            _name = name;
            // Fails if another process has already created it.
            _next = CreatePipe(PipeOptions.FirstPipeInstance);
        }

        private NamedPipeServerStream CreatePipe(PipeOptions more) => new(
            _name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | more, BufferSize, BufferSize);

        public override async Task<Stream> Accept(CancellationToken stop)
        {
            var pipe = _next;
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                return pipe;
            }
            catch (IOException)
            {
                // The client is already gone.
                await pipe.DisposeAsync();
                throw;
            }
            finally
            {
                if (!stop.IsCancellationRequested)
                {
                    _next = CreatePipe(PipeOptions.None);
                }
            }
        }

        public override void Dispose() => _next.Dispose();
    }

    [UnsupportedOSPlatform("windows")]
    private sealed class SocketPlace : LinkPlace
    {
        private readonly string _path;
        private readonly Socket _socket = NewSocket();

        private static Socket NewSocket() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        public SocketPlace(string path)
        {
            _path = path;
            // Left behind by a killed process.
            File.Delete(path);
            try
            {
                _socket.Bind(new UnixDomainSocketEndPoint(path));
                // Set permissions before listening, so that nobody can connect earlier.
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                _socket.Listen();
            }
            catch
            {
                _socket.Dispose();
                throw;
            }
        }

        public override async Task<Stream> Accept(CancellationToken stop) =>
            new NetworkStream(await _socket.AcceptAsync(stop), true);

        public static new async Task<Stream> Open(string path, CancellationToken stop)
        {
            var socket = NewSocket();
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), stop);
                return new NetworkStream(socket, true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        public override void Dispose()
        {
            _socket.Dispose();
            File.Delete(_path);
        }
    }
}
