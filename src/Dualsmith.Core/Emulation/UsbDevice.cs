// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace Dualsmith.Core.Emulation;

/// <summary>Speed values used by USB/IP.</summary>
public enum UsbSpeed { Full = 2, High = 3 }

/// <summary>
/// Base of an emulated USB device. Standard requests are answered from the descriptors, everything else by the derived
/// class. Called on the server thread, except for <see cref="Stream"/>.
/// </summary>
/// <param name="about">Device descriptor.</param>
/// <param name="configuration">Configuration descriptor with its interfaces and endpoints.</param>
/// <param name="names">Manufacturer, product and optionally the serial number.</param>
public abstract class UsbDevice(byte[] about, byte[] configuration, params string[] names)
{
    private const byte EndpointType = 5, ToHost = 0x80, KindMask = 3, Interrupt = 3;

    // The endpoint descriptors: address at offset 2, attributes at offset 3.
    private readonly byte[][] _endpoints = [.. Parts(configuration).Where(p => p[1] == EndpointType)];

    private byte _configuration;

    public (ushort Vendor, ushort Product, ushort Release) Id => (
        BinaryPrimitives.ReadUInt16LittleEndian(about.AsSpan(8)),
        BinaryPrimitives.ReadUInt16LittleEndian(about.AsSpan(10)),
        BinaryPrimitives.ReadUInt16LittleEndian(about.AsSpan(12)));

    public int Interfaces => configuration[4];

    public virtual UsbSpeed Speed => UsbSpeed.Full;

    /// <summary>Endpoint for input reports.</summary>
    public int InputEndpoint =>
        _endpoints.First(e => (e[2] & ToHost) != 0 && (e[3] & KindMask) == Interrupt)[2] & ~ToHost;

    /// <summary>The driver sent an output report.</summary>
    public event Action<byte[]>? OutputReceived;

    /// <summary>The device has a message for the host in addition to its input reports.</summary>
    public event Action<byte[]>? MessageReady;

    protected void RaiseMessage(byte[] message) => MessageReady?.Invoke(message);

    protected void RaiseOutput(ReadOnlySpan<byte> output) => OutputReceived?.Invoke(output.ToArray());

    /// <summary>Whether the host may poll this endpoint. It may never have any data.</summary>
    public bool CanSend(int endpoint) => _endpoints.Any(e => e[2] == (endpoint | ToHost));

    protected bool CanReceive(int endpoint) => _endpoints.Any(e => e[2] == endpoint);

    /// <summary>Handles data sent to an endpoint. Returns false for unknown endpoints.</summary>
    public abstract bool Receive(int endpoint, ReadOnlySpan<byte> data);

    /// <summary>
    /// Provides one millisecond of isochronous audio, always on the same thread. Returns the length, or -1 if the
    /// endpoint is closed.
    /// </summary>
    public virtual int Stream(int endpoint, Span<byte> packet) => -1;

    /// <summary>
    /// Handles control requests. The first byte is bmRequestType: direction (0x80 = device to host), type (0x20 =
    /// class, 0x40 = vendor) and recipient (0 device, 1 interface, 2 endpoint).
    /// </summary>
    /// <returns>The response, which may be empty. Null if not supported.</returns>
    public byte[]? Control(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data)
    {
        var low = setup[2];
        var high = setup[3];
        var index = setup[4];

        switch (setup[0], setup[1])
        {
            case (0x80 or 0x81, 6): return Descriptor(high, low);
            // Status: self-powered or not.
            case (0x80, 0): return [(byte)(configuration[7] >> 6 & 1), 0];
            case (0x81 or 0x82, 0): return [0, 0];
            case (0x80, 8): return [_configuration];
            case (0x81, 10): return [GetSetting(index)];
            // Set the configuration.
            case (0x00, 9):
                _configuration = low;
                Start();

                return [];
            // Clear or set a feature.
            case (0x00 or 0x01 or 0x02, 1 or 3): return [];
            case (0x01, 11): return index < Interfaces && Choose(index, low) ? [] : null;
            default: return HandleSpecial(setup, data);
        }
    }

    /// <summary>The host has configured the device.</summary>
    protected virtual void Start() { }

    /// <summary>Current alternate setting of an interface.</summary>
    protected virtual byte GetSetting(byte number) => 0;

    /// <summary>
    /// Selects an alternate setting. Returns false if it does not exist. Most interfaces only have setting 0.
    /// </summary>
    protected virtual bool Choose(byte number, byte setting) => setting == 0;

    /// <summary>Handles class and vendor requests, see <see cref="Control"/>.</summary>
    protected virtual byte[]? HandleSpecial(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data) => null;

    /// <param name="type">1 = device, 2 = configuration, 3 = string.</param>
    protected virtual byte[]? Descriptor(byte type, byte index) => type switch
    {
        1 => about,
        2 when index == 0 => configuration,
        // Language id: English.
        3 when index == 0 => [4, 3, 0x09, 0x04],
        3 when index <= names.Length =>
        [
            (byte)(2 + names[index - 1].Length * 2), 3, .. Encoding.Unicode.GetBytes(names[index - 1])
        ],
        _ => null,
    };

    // Splits a configuration into its descriptors. Each starts with its length and type.
    private static IEnumerable<byte[]> Parts(byte[] configuration)
    {
        for (var at = 0; at < configuration.Length; at += configuration[at])
        {
            yield return configuration[at..(at + configuration[at])];
        }
    }
}
