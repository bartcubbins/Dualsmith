// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dualsmith.Core.Audio;

/// <summary>Application modes of libopus.</summary>
public enum OpusUse { Audio = 2049, LowDelay = 2051 }

/// <summary>Opus encoder with a fixed frame size. Not thread-safe.</summary>
public sealed class OpusEncoder
{
    private const int SetBitrate = 4002, SetVariable = 4006, SetComplexity = 4010;

    private readonly OpusLibrary.Encoder _encoder;
    private readonly int _channels, _frameBytes;

    /// <param name="frameBytes">Size of each 10 ms frame.</param>
    /// <param name="complexity">0-10, higher values sound better but take longer.</param>
    public OpusEncoder(int rate, int channels, OpusUse use, int frameBytes, int complexity)
    {
        _channels = channels;
        _frameBytes = frameBytes;
        _encoder = OpusLibrary.opus_encoder_create(rate, channels, (int)use, out var error);
        OpusLibrary.Check(error);
        OpusLibrary.Check(OpusLibrary.opus_encoder_ctl(_encoder, SetBitrate, frameBytes * 8 * 100));
        OpusLibrary.Check(OpusLibrary.opus_encoder_ctl(_encoder, SetVariable, 0));
        OpusLibrary.Check(OpusLibrary.opus_encoder_ctl(_encoder, SetComplexity, complexity));
    }

    /// <param name="samples">10 ms of interleaved samples.</param>
    public byte[] Encode(ReadOnlySpan<float> samples)
    {
        var frame = new byte[_frameBytes];
        OpusLibrary.Check(OpusLibrary.opus_encode_float(
            _encoder, samples, samples.Length / _channels, frame, frame.Length));
        return frame;
    }
}

/// <summary>Opus decoder. Not thread-safe.</summary>
public sealed class OpusDecoder
{
    private readonly OpusLibrary.Decoder _decoder;
    private readonly int _channels;

    public OpusDecoder(int rate, int channels)
    {
        _channels = channels;
        _decoder = OpusLibrary.opus_decoder_create(rate, channels, out var error);
        OpusLibrary.Check(error);
    }

    /// <returns>Samples per channel, 0 if the frame is corrupted.</returns>
    public int Decode(ReadOnlySpan<byte> frame, Span<short> samples) =>
        frame.IsEmpty
            ? 0
            : Math.Max(
                0, OpusLibrary.opus_decode(_decoder, frame, frame.Length, samples, samples.Length / _channels, 0));
}

/// <summary>Bindings for opus.dll, which is built by tools/OpusBuilder.</summary>
internal static partial class OpusLibrary
{
    private const string Name = "opus";

    internal sealed class Encoder() : SafeHandle(0, true)
    {
        public override bool IsInvalid => handle == 0;

        protected override bool ReleaseHandle()
        {
            opus_encoder_destroy(handle);
            return true;
        }
    }

    internal sealed class Decoder() : SafeHandle(0, true)
    {
        public override bool IsInvalid => handle == 0;

        protected override bool ReleaseHandle()
        {
            opus_decoder_destroy(handle);
            return true;
        }
    }

    /// <param name="result">Negative for an error.</param>
    internal static void Check(int result)
    {
        if (result < 0) throw new InvalidOperationException($"opus.dll: {result}");
    }

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial Encoder opus_encoder_create(int rate, int channels, int application, out int error);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int opus_encoder_ctl(Encoder encoder, int request, int value);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int opus_encode_float(
        Encoder encoder, ReadOnlySpan<float> samples, int count, Span<byte> frame, int length);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void opus_encoder_destroy(nint encoder);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial Decoder opus_decoder_create(int rate, int channels, out int error);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int opus_decode(
        Decoder decoder, ReadOnlySpan<byte> frame, int length, Span<short> samples, int count, int repair);

    [LibraryImport(Name), DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory),
    UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void opus_decoder_destroy(nint decoder);
}
