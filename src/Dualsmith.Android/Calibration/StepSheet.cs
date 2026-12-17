// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Android.Graphics.Drawables;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Google.Android.Material.BottomSheet;
using Google.Android.Material.Button;
using Buttons = Dualsmith.Core.DualSense.Buttons;

namespace Dualsmith.Droid;

/// <summary>
/// Base for step-by-step calibrations. Cross and circle on the controller do the same as the buttons on the screen,
/// since the user holds the controller.
/// </summary>
internal abstract class StepSheet
{
    private const string Cross = "✕";

    // Ignore presses right after an automatic step, because they were meant for the previous one.
    private static readonly TimeSpan
        Pause = TimeSpan.FromMilliseconds(400),
        LongPause = TimeSpan.FromMilliseconds(1200);

    private readonly AutoStep _auto = new();
    private readonly TextView _title = Ui.Heading(), _note = Ui.Note();
    private readonly LinearLayout _strip = new(Ui.Context) { Orientation = Orientation.Horizontal };
    private readonly View[] _marks;
    private BottomSheetDialog? _sheet;
    private MaterialButton _next = null!, _other = null!;
    // Ignore buttons that are already held.
    private Buttons _held = (Buttons)~0u;
    private long _shownAt;
    private bool _byItself, _isClosed;

    /// <param name="steps">Number of steps, 0 for none.</param>
    protected StepSheet(int steps)
    {
        _marks = new View[steps];
        for (var i = 0; i < steps; i++)
        {
            var shape = new GradientDrawable();
            shape.SetCornerRadius(Ui.Dp(2));
            _marks[i] = new View(Ui.Context) { Background = shape };
            _strip.AddView(
                _marks[i], new LinearLayout.LayoutParams(0, Ui.Dp(4), 1) { LeftMargin = i > 0 ? Ui.Dp(6) : 0 });
        }

        _strip.Visible(steps > 0);
        // Keeps the position of the picture.
        _note.SetMinLines(3);
    }

    public bool IsOpen => _sheet?.IsShowing == true;

    /// <summary>Animated picture in the middle.</summary>
    protected abstract View Picture { get; }

    public void Open()
    {
        _next = Ui.Button("calibration.Next", Advance, true);
        _other = Ui.Button("calibration.OnceMore", () =>
        {
            RunSecondary();
            Refresh();
        });
        StartStep();
        _sheet = Ui.Sheet(true, _strip, Ui.Stack(4, _title, _note), Picture, Ui.Columns(_other, _next));
        // The phone is not touched during the calibration.
        _sheet.Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        _sheet.DismissEvent += (_, _) => Closed();
        Refresh();
    }

    public void Close()
    {
        // The dismiss event would arrive too late.
        Closed();
        _sheet?.Dismiss();
    }

    private void Closed()
    {
        if (_isClosed) return;

        _isClosed = true;
        Cancel();
    }

    /// <summary>Called for every frame.</summary>
    public void Frame(InputState s)
    {
        if (!IsOpen) return;

        var fresh = s.Buttons & ~_held;
        _held = s.Buttons;

        if (fresh.HasFlag(Buttons.Circle))
        {
            Close();
            return;
        }

        if (fresh != 0)
        {
            Pressed(fresh);
        }

        if (fresh.HasFlag(Buttons.Cross) && _next.Visibility == ViewStates.Visible)
        {
            Advance();
        }
        else if (_auto.Step(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, AdvancesAutomatically && CanGoOn))
        {
            _byItself = true;
            Confirm();
        }

        if (!IsOpen) return;

        Refresh();
        Draw(s);
        _next.Enabled = CanGoOn;
    }

    private void Advance()
    {
        if (Stopwatch.GetElapsedTime(_shownAt) < (_byItself ? LongPause : Pause) || !CanGoOn)
        {
            return;
        }

        _byItself = false;
        Confirm();

        if (IsOpen)
        {
            Refresh();
        }
    }

    protected abstract void StartStep();

    /// <summary>Updates the texts. Calls <see cref="ShowStep"/> when the step has changed.</summary>
    protected abstract void Refresh();

    /// <summary>Draws the animated picture.</summary>
    protected abstract void Draw(InputState s);

    /// <summary>The current step is complete.</summary>
    protected virtual bool CanGoOn => true;

    /// <summary>The step is complete and the next one starts automatically.</summary>
    protected virtual bool AdvancesAutomatically => false;

    protected abstract void Confirm();

    /// <summary>Action of the second button.</summary>
    protected virtual void RunSecondary() { }

    /// <summary>Buttons pressed on the controller.</summary>
    protected virtual void Pressed(Buttons pressed) { }

    /// <summary>Called when the sheet is closed, to stop anything still running.</summary>
    protected abstract void Cancel();

    /// <param name="number">Zero-based, ignored if there are no steps.</param>
    /// <param name="next">Text of the main button, empty if the step continues automatically.</param>
    protected void ShowStep(int number, string title, string note, string next, string other = "")
    {
        _shownAt = Stopwatch.GetTimestamp();
        _auto.Reset();

        for (var i = 0; i < _marks.Length; i++)
        {
            ((GradientDrawable)_marks[i].Background!).SetColor(i <= number ? Ui.Accent : Ui.Inset);
        }

        _title.Show(Loc.T(title));
        _note.Show(Loc.T(note));
        _next.Visible(next != "");
        _next.Text = next == "" ? "" : $"{Cross}  {Loc.T(next)}";
        _next.Enabled = CanGoOn;
        _other.Visible(other != "");
        _other.Text = Loc.T(other);
        // Announced by screen readers.
        _sheet?.SetTitle(Loc.T(title));
    }

    /// <summary>Changes the instruction within a step.</summary>
    protected void ShowTitle(string title) => _title.Show(Loc.T(title));

    protected void ShowNote(string note) => _note.Show(Loc.T(note));

    protected static void ShowHint(TextView text, string what, bool good)
    {
        text.Show(what);
        text.SetTextColor(good ? Ui.ForText(Ui.Good) : Ui.Muted);
    }

    /// <summary>Adds a hint if the result does not reach games yet because emulation is off.</summary>
    protected static string Result(string note, bool works) =>
        works ? Loc.T(note) : $"{Loc.T(note)} {Loc.T("calibration.GamesGetItWithEmulation")}";
}
