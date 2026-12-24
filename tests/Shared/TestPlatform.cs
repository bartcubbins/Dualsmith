// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Tests;

/// <summary>
/// Platform without any features, so that tests behave the same on every computer. Tests add what they need.
/// </summary>
internal sealed class TestPlatform : IPlatform, IMouseOutput, IKeyOutput, IPadHiding, IPrograms, ISoundPlatform
{
    [ModuleInitializer]
    internal static void Use()
    {
        AppPlatform.Current = new TestPlatform();

        // On Windows opus.dll is next to the tests, Linux provides its own.
        if (OperatingSystem.IsLinux())
        {
            NativeLibrary.SetDllImportResolver(
                typeof(OpusEncoder).Assembly,
                (name, _, _) =>
                    name == "opus" && NativeLibrary.TryLoad("libopus.so.0", out var library) ? library : 0);
        }
    }

    public IPadSearch SearchPads() => throw new NotSupportedException();
    public bool DisconnectBluetooth(ulong mac) => false;

    public IMouseOutput Mouse => this;
    public IKeyOutput Keys => this;
    public IPadHiding Hiding => this;
    public IPrograms Programs => this;
    public ISoundPlatform Sound => this;

    /// <summary>Returns any key, because actions without one are not offered.</summary>
    public KeyStroke? KeysFor(PadAction action) => new('A', KeyModifiers.Win);

    /// <summary>For emulation tests.</summary>
    public IVirtualPadBackend? Backend { get; init; }

    public IVirtualPadBackend GetBackend(EmulationTarget target) => Backend ?? throw new NotSupportedException();

    public bool CanEmulate(EmulationTarget target, out string error)
    {
        error = "";
        return true;
    }

    public bool GameBarOpensWithPad => false;
    public (string Name, bool IsThere)[] Drivers => [];
    public IUpdateSetup? UpdateSetup => null;
    public bool HasStoreRules => false;
    public bool StartsWithSystem { get; set; }
    public double UsbMilliseconds => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    public Task<string?> Read(Uri address) => Task.FromResult<string?>(null);
    public void Dispose() { }

    public void Move(int dx, int dy) { }
    public void Left(bool down) { }
    public void Right(bool down) { }
    public void Wheel(int delta) { }
    public void WheelSideways(int delta) { }
    public void Key(int code, bool down) { }

    public bool IsAvailable(out string error)
    {
        error = "";
        return false;
    }

    public bool Hide(string instanceId, out string error)
    {
        error = "";
        return false;
    }

    public bool Unhide(string instanceId) => false;

    public FrontProgram GetForeground(IReadOnlyList<GameProfile> games) => default;
    public bool IsRunning(int id) => false;

    /// <summary>For tests that need a running game.</summary>
    public static int? InFront { get; set; } = 0;

    int? IPrograms.InFront => InFront;
    public List<(string Program, string Title, string File)> Open() => [];

    public Task<List<(string Id, string Name)>> Outputs() => Task.FromResult(new List<(string, string)>());

    /// <summary>Audio of a process.</summary>
    public static Func<int, IPcSound>? SoundOf { get; set; }

    public IPcSound Listen(string? output, bool controllersToo) => throw new NotSupportedException();
    public IPcSound ListenTo(int process) => SoundOf?.Invoke(process) ?? throw new NotSupportedException();

    public Task<IMicrophone?> Record(Guid? container) => Task.FromResult<IMicrophone?>(null);
    public Task Play(short[] samples) => Task.CompletedTask;

    public Task<IDisposable?> PlayMelody(AudioLayer audio, AudioPath path, Guid? container) =>
        Task.FromResult<IDisposable?>(null);

    /// <summary>For tests with a wired controller.</summary>
    public static IMotorOutput? Motors { get; set; }

    public IMotorOutput? OpenMotors(Guid container) => Motors;
    public IDisposable RaiseThreadPriority() => new Timer();
    public IPreciseTimer CreateTimer() => new Timer();

    private sealed class Timer : IPreciseTimer
    {
        // Thread.Sleep on Windows may take this much longer.
        private const double Late = 0.016;

        public void Wait(double seconds)
        {
            var clock = Stopwatch.StartNew();
            if (seconds > Late)
            {
                Thread.Sleep(TimeSpan.FromSeconds(seconds - Late));
            }

            while (clock.Elapsed.TotalSeconds < seconds)
            {
                Thread.Yield();
            }
        }

        public void Dispose() { }
    }
}
