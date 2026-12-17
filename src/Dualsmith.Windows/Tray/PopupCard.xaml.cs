// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Tray;

/// <summary>
/// The controller in the popup with its state and the most common settings. Created anew for every controller.
/// </summary>
public sealed partial class PopupCard : UserControl
{
    private readonly DeviceContext _ctx;
    private readonly bool _isSimple = AppServices.Settings.Settings.SimpleMode;
    // Follows the controller, like on the home page.
    private readonly MotionTracker _motion = new();
    private readonly GentleTilt _tilt = new();
    private List<(DualSenseDevice, string)> _known = [];
    private long _lastFrame;

    private PopupViewModel Vm { get; }
    private FloatingPads Others { get; } = new(isNarrow: true);
    private EmulationPicker Picker { get; }

    public bool HasEdits => Vm.HasEdits;

    /// <summary>Raised by the arrows: -1 for the previous controller, 1 for the next one.</summary>
    public event Action<int>? Turned;

    internal PopupCard(DeviceContext ctx, bool showsProfiles)
    {
        _ctx = ctx;
        Vm = new PopupViewModel(ctx, showsProfiles);
        Picker = new EmulationPicker(Vm.Emulation);
        InitializeComponent();
        Pad.Others = Others;
        Pad.Light = Light;
        // Stays within the margin, so that the glow is not clipped.
        Floating.Start(Pad, 3, 5, 0, 7);
        ctx.Device.InputReceived += OnReport;
    }

    /// <summary>Unsubscribes from the input thread. Call when the card is hidden.</summary>
    public void Detach() => _ctx.Device.InputReceived -= OnReport;

    private void OnReport(DualSenseDevice device, InputState s) => _motion.Feed(s, device.Imu);

    /// <param name="known">All controllers with their names.</param>
    public void Update(List<(DualSenseDevice, string)> known)
    {
        if (!known.SequenceEqual(_known))
        {
            // A controller has connected or disconnected, or a colour has become known.
            _known = known;
            Others.Show(known, _ctx.Device);
        }

        Vm.Update(known.Count > 1);
        if (_isSimple)
        {
            // Static picture.
            Pad.Update(_ctx, _ctx.Device.State);
        }
    }

    public void Draw()
    {
        var passed = (float)Math.Min(Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds, 0.1);
        _lastFrame = Stopwatch.GetTimestamp();
        Pad.Update(_ctx, _ctx.Device.State, _tilt.Step(_motion.Relative, passed));
    }

    private void ToPrevious(object sender, RoutedEventArgs e) => Turned?.Invoke(-1);
    private void ToNext(object sender, RoutedEventArgs e) => Turned?.Invoke(1);

    private Button Arrow(int by) => by < 0 ? Previous : Next;

    public bool HasKeyboardOn(int arrow) => Arrow(arrow).FocusState == FocusState.Keyboard;

    public bool FocusArrow(int arrow) => Arrow(arrow).Focus(FocusState.Keyboard);

    private static double Strength(bool isUsed) => isUsed ? 1 : 0.4;
}
