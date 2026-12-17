// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Views;

/// <summary>
/// Base for the calibration dialogs, with <see cref="StepView"/> as layout. Completed steps advance automatically,
/// because both hands are on the controller. Cross confirms and circle cancels. Reads the controller itself, so it can
/// be opened from any page.
/// </summary>
[ContentProperty(Name = nameof(Picture))]
public abstract partial class StepDialog : ContentDialog
{
    // The same height in every dialog and step, so that the layout does not jump.
    private const double PictureHeight = 372;

    // Glyphs of the controller buttons.
    private const string Cross = "✕", Circle = "○";
    // Ignore keys caused by a controller button that is mapped to a key.
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);
    // Ignore presses right after an automatic step, because they were meant for the previous one.
    private static readonly TimeSpan LongPause = TimeSpan.FromMilliseconds(1200);

    private readonly PressBuffer _presses = new();
    private readonly FrameLimit _limit = new();
    private readonly AutoStep _auto = new();
    private readonly DispatcherQueueTimer _timer;
    private readonly StepView _view = new();
    private readonly bool _simple = AppServices.Settings.Settings.SimpleMode;
    private long _shownAt;
    private bool _byCross, _byItself;

    /// <summary>The dialog handles controller buttons itself, so nothing else in the app should.</summary>
    public static bool IsOpen { get; private set; }

    protected DeviceContext Pad { get; }

    protected TimeSpan SinceShown => Stopwatch.GetElapsedTime(_shownAt);

    /// <summary>Text keys of the steps, separated by commas. Empty for none.</summary>
    public string Steps
    {
        get;
        set
        {
            field = value;
            var names = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Repeater.SetItems(_view.Strip, names.Select((name, i) => new StepName(i + 1, name)));
        }
    } = "";

    /// <summary>Animated picture in the middle.</summary>
    public UIElement? Picture
    {
        get => _view.Picture.Children.FirstOrDefault();
        set
        {
            _view.Picture.Children.Clear();
            if (value != null)
            {
                _view.Picture.Children.Add(value);
            }
        }
    }

    protected StepDialog(DeviceContext pad)
    {
        Pad = pad;
        Resources["ContentDialogMaxWidth"] = 760.0;
        PrimaryButtonStyle = Ui.Style("AccentButtonStyle");
        _view.Picture.Height = PictureHeight;
        Content = _view;

        PrimaryButtonClick += (_, e) =>
        {
            // Closed by Confirm instead.
            e.Cancel = true;
            Advance();
        };
        SecondaryButtonClick += (_, e) =>
        {
            e.Cancel = true;
            RunSecondary();
            Tick();
        };
        Closing += (_, e) => e.Cancel = !MayClose;
        // Windows also sends the buttons of an emulated Xbox controller as keys, so cross would count twice.
        PreviewKeyDown += (_, e) => e.Handled |= e.Key is >= Windows.System.VirtualKey.GamepadA
            and <= Windows.System.VirtualKey.GamepadRightThumbstickLeft;

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(_simple ? 66 : 15);
        // Wait until the dialog is open. Before that WinUI unloads and reloads the content once, which stops timers and
        // the
        // 3D view.
        Opened += (_, _) => Run();
        Closed += (_, _) => Stop();
    }

    private void Run()
    {
        Shown();
        _timer.Tick += OnTick;
        _timer.Start();
        Pad.Device.InputReceived += OnReport;

        if (!_simple)
        {
            CompositionTarget.Rendering += OnRendering;
        }
    }

    private void Stop()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        Pad.Device.InputReceived -= OnReport;
        CompositionTarget.Rendering -= OnRendering;
        Cancel();
    }

    // Replaces the dialog.
    private GuideDialog? _card;

    /// <summary>Selected step, negative if there are none.</summary>
    internal int StepNumber { get; private set; }

    /// <summary>Embeds the dialog in a page with a simulated controller whose buttons are ignored.</summary>
    internal GuideDialog Embed()
    {
        Content = null;
        var card = _card = new GuideDialog(_view, () => Force(), () =>
        {
            RunSecondary();
            Tick();
        });
        StartStep();
        Refresh();
        ShowButtons();

        var runs = false;
        card.Loaded += (_, _) =>
        {
            if (!runs)
            {
                Run();
            }

            runs = true;
        };
        card.Unloaded += (_, _) =>
        {
            if (runs)
            {
                Stop();
            }

            runs = false;
        };

        return card;
    }

    /// <summary>Continues immediately if the step is complete.</summary>
    internal bool Force()
    {
        Refresh();
        if (!CanGoOn) return false;

        Confirm();
        Refresh();
        return true;
    }

    private void ShowButtons()
    {
        _card?.ShowButtons(PrimaryButtonText, SecondaryButtonText, CloseButtonText, IsPrimaryButtonEnabled, _byCross);
        PlaceButtons();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        PlaceButtons();
    }

    // WinUI places the primary button on the left, or on the right if it is the only one. This keeps it on the right.
    // The template uses the columns 0, 2 and 4, and the middle one only with three buttons.
    private void PlaceButtons()
    {
        if (GetTemplateChild("CommandSpace") is not Grid) return;

        var (hasMain, hasSecond) = (PrimaryButtonText != "", SecondaryButtonText != "");
        Place("PrimaryButton", 4);
        Place("SecondaryButton", hasMain ? 2 : 4);
        Place("CloseButton", hasMain || hasSecond ? 0 : 4);

        void Place(string button, int column) => Grid.SetColumn((Button)GetTemplateChild(button), column);
    }

    public async void Open(FrameworkElement page)
    {
        if (page is DevicePage { Frame.TakesDialog: { } take })
        {
            take(this);
            return;
        }

        if (IsOpen || Dialogs.IsOpen) return;

        IsOpen = true;
        XamlRoot = page.XamlRoot;
        RequestedTheme = page.ActualTheme;

        try
        {
            StartStep();
            Refresh();
            await this.ShowAlone();
        }
        finally
        {
            IsOpen = false;
        }
    }

    protected abstract void StartStep();

    /// <summary>Called when the dialog is visible.</summary>
    protected virtual void Shown() { }

    /// <summary>Updates the texts. Calls <see cref="ShowStep"/> when the step has changed.</summary>
    protected abstract void Refresh();

    /// <summary>Draws the animated picture.</summary>
    protected abstract void Draw(InputState s);

    /// <summary>Called on the input thread.</summary>
    protected virtual void Feed(DualSenseDevice device, InputState s) { }

    /// <summary>The current step is complete.</summary>
    protected virtual bool CanGoOn => true;

    /// <summary>
    /// The step is complete and the next one starts automatically. Do not use for steps that need confirmation.
    /// </summary>
    protected virtual bool AdvancesAutomatically => false;

    protected virtual bool MayClose => true;

    /// <summary>Main button or cross.</summary>
    protected abstract void Confirm();

    /// <summary>Action of the second button.</summary>
    protected virtual void RunSecondary() { }

    /// <summary>Called once for each press of any other controller button.</summary>
    protected virtual void Pressed(Buttons pressed) { }

    /// <summary>Called when the dialog is closed, to stop anything still running.</summary>
    protected abstract void Cancel();

    /// <param name="number">
    /// Index of the step, negative if there are none, which leaves more room for the picture.
    /// </param>
    /// <param name="next">Text of the main button, empty if the step continues automatically.</param>
    /// <param name="leave">Text of the button for circle, empty if there is nothing to cancel.</param>
    /// <param name="byCross">False for actions that must not be triggered accidentally.</param>
    protected void ShowStep(
        int number,
        string title,
        string note,
        string next,
        string other = "",
        string leave = "calibration.Cancel",
        bool byCross = true)
    {
        _shownAt = Stopwatch.GetTimestamp();
        _auto.Reset();
        _byCross = byCross && next != "";

        var strip = _view.Strip;
        if (number < 0 && strip.Visibility == Visibility.Visible)
        {
            _view.Picture.Height = PictureHeight + strip.ActualHeight + StepView.Gap;
        }
        else if (number >= 0)
        {
            _view.Picture.Height = PictureHeight;
        }

        strip.Visibility = number < 0 ? Visibility.Collapsed : Visibility.Visible;
        for (var i = 0; i < strip.Children.Count; i++)
        {
            strip.Children[i].Opacity = i == number ? 1 : 0.4;
        }

        _view.Title.Text = Loc.T(title);
        _view.Note.Text = Loc.T(note);
        PrimaryButtonText = next == "" ? ""
            : _byCross ? $"{Cross}  {Loc.T(next)}"
            : Loc.T(next);
        SecondaryButtonText = other == "" ? "" : Loc.T(other);
        CloseButtonText = leave == "" ? "" : $"{Circle}  {Loc.T(leave)}";
        DefaultButton = _byCross ? ContentDialogButton.Primary : ContentDialogButton.None;
        IsPrimaryButtonEnabled = CanGoOn;
        StepNumber = number;
        ShowButtons();
        FocusNext();
    }

    /// <summary>Changes the instruction within a step.</summary>
    protected void ShowTitle(string title)
    {
        if (_view.Title.Text != title)
        {
            _view.Title.Text = title;
        }
    }

    protected void ShowNote(string note)
    {
        if (_view.Note.Text != note)
        {
            _view.Note.Text = note;
        }
    }

    protected static void ShowHint(TextBlock text, string what, bool good)
    {
        if (text.Text == what) return;

        text.Text = what;
        text.Style = Ui.Style(good ? "GoodNoteStyle" : "NoteStyle");
    }

    // A button loses the focus when it is disabled, and Enter would then press another one. Destructive buttons never
    // get the focus, because a key that is still held would press them.
    private void FocusNext()
    {
        if (_card != null) return;

        var button = _byCross ? "PrimaryButton" : "CloseButton";
        if (IsPrimaryButtonEnabled || !_byCross)
        {
            DispatcherQueue.Post(() => (GetTemplateChild(button) as Button)?.Focus(FocusState.Programmatic));
        }
    }

    private void Advance()
    {
        if (SinceShown < (_byItself ? LongPause : Pause) || !CanGoOn) return;

        _byItself = false;
        Confirm();
        Refresh();
    }

    private void OnReport(DualSenseDevice device, InputState s)
    {
        _presses.Feed(s);
        Feed(device, s);
    }

    private void OnRendering(object? sender, object e)
    {
        if (App.Window is not { IsMinimized: true } && _limit.IsDue(0))
        {
            Draw(Pad.Device.State);
        }
    }

    private void OnTick(DispatcherQueueTimer sender, object e) => Logged.Run(() =>
    {
        Tick();
        if (_simple)
        {
            Draw(Pad.Device.State);
        }
    });

    private void Tick()
    {
        if (_card == null && AppServices.Selected != Pad)
        {
            // The controller was disconnected.
            Hide();
            return;
        }

        var pressed = _presses.Drain();
        if (_card != null || App.Window is not { IsInFront: true })
        {
            // A system shortcut.
            pressed = 0;
        }

        if ((pressed & Buttons.Circle) != 0 && CloseButtonText != "")
        {
            Hide();
            return;
        }

        if (pressed != 0)
        {
            Pressed(pressed);
        }

        if ((pressed & Buttons.Cross) != 0 && _byCross)
        {
            Advance();
        }
        else if (_auto.Step(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, AdvancesAutomatically && CanGoOn))
        {
            _byItself = true;
            Confirm();
        }

        Refresh();
        if (IsPrimaryButtonEnabled == CanGoOn) return;

        IsPrimaryButtonEnabled = CanGoOn;
        ShowButtons();
        FocusNext();
    }
}
