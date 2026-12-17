// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using AndroidX.Core.Content.Resources;
using Dualsmith.Core;
using Dualsmith.ViewModels;
using Google.Android.Material.BottomSheet;
using Google.Android.Material.Button;
using Google.Android.Material.Color;
using Google.Android.Material.Dialog;
using Google.Android.Material.MaterialSwitch;
using Google.Android.Material.TextField;
using Orientation = Android.Widget.Orientation;

namespace Dualsmith.Droid;

/// <summary>
/// Building blocks for the pages, the counterpart of Ui in the Windows app. Texts are Loc keys. Controls are bound to
/// their Setting in both directions.
/// </summary>
internal static class Ui
{
    private const int Fill = ViewGroup.LayoutParams.MatchParent, Wrap = ViewGroup.LayoutParams.WrapContent;

    public static Activity Context
    {
        get;
        set
        {
            field = value;
            _density = value.Resources!.DisplayMetrics!.Density;
        }
    } = null!;

    // Kept here because Dp is called many times for every frame.
    private static float _density = 1;

    public static int Dp(double v) => (int)Math.Round(v * _density);

    public static Color Color(int attribute) =>
        new(MaterialColors.GetColor(Context, attribute, Android.Graphics.Color.Gray));

    /// <summary>Background of the page and the system bars.</summary>
    public static Color Page => Color(Resource.Attribute.colorSurfaceContainer);
    public static Color Raised => Color(Resource.Attribute.colorSurfaceBright);
    public static Color Chosen => Color(Resource.Attribute.colorSecondaryContainer);
    public static Color OnChosen => Color(Resource.Attribute.colorOnSecondaryContainer);
    public static Color OnSurface => Color(Resource.Attribute.colorOnSurface);
    public static Color Muted => Color(Resource.Attribute.colorOnSurfaceVariant);
    public static Color Accent => Color(Resource.Attribute.colorPrimary);
    public static Color OnAccent => Color(Resource.Attribute.colorOnPrimary);
    public static Color Inset => Color(Resource.Attribute.colorSurfaceContainerHighest);
    // Same values as in the Windows app.
    public static Color Good => new(0x2E, 0xA8, 0x6B);
    public static Color Fair => new(0xE3, 0xA0, 0x2B);
    public static Color Bad => new(0xDE, 0x5B, 0x4B);

    /// <summary>Darkens an accent colour for text on a light background.</summary>
    public static Color ForText(Color c) =>
        MaterialColors.IsColorLight(Page) ? new Color((int)(c.R * 0.65), (int)(c.G * 0.65), (int)(c.B * 0.65)) : c;

    public static Color Faded(Color c, int alpha) => Android.Graphics.Color.Argb(alpha, c.R, c.G, c.B);

    public static string Percent(double v) => $"{v * 100:0}%";
    public static string Times(double v) => $"×{v:0.0}";
    public static string FormatInteger(double v) => $"{v:0}";

    public static LinearLayout Stack(params View[] children) => Stack(12, children);

    public static LinearLayout Stack(int gap, params View[] children)
    {
        var panel = new LinearLayout(Context) { Orientation = Orientation.Vertical };
        foreach (var c in children)
        {
            panel.AddView(
                c, new LinearLayout.LayoutParams(Fill, Wrap) { TopMargin = panel.ChildCount > 0 ? Dp(gap) : 0 });
        }

        return panel;
    }

    /// <summary>Children share the width equally.</summary>
    public static LinearLayout Columns(params View[] children) => Columns(10, children);

    public static LinearLayout Columns(int gap, params View[] children)
    {
        var row = new LinearLayout(Context) { Orientation = Orientation.Horizontal, BaselineAligned = false };
        foreach (var c in children)
        {
            row.AddView(c, new LinearLayout.LayoutParams(0, Wrap, 1) { LeftMargin = row.ChildCount > 0 ? Dp(gap) : 0 });
        }

        return row;
    }

    /// <summary>Rows with a heading.</summary>
    public static View Group(string title, params Segment[] rows) => Group(Caption(title), new Segments(rows));

    public static View Group(string title, Segments rows) => Group(Caption(title), rows);

    public static View Group(View title, params Segment[] rows) => Group(title, new Segments(rows));

    private static LinearLayout Group(View title, Segments rows)
    {
        title.SetPadding(Dp(16), 0, Dp(16), 0);
        return Stack(8, title, rows);
    }

    public static LinearLayout Groups(params View[] groups) => Stack(24, groups);

    /// <summary>Heading with an element at the end.</summary>
    public static LinearLayout Titled(View title, View end)
    {
        var row = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(title, new LinearLayout.LayoutParams(0, Wrap, 1));
        row.AddView(end, new LinearLayout.LayoutParams(Wrap, Wrap) { LeftMargin = Dp(10) });

        return row;
    }

    public static View Experimental(string title) => Titled(Caption(title), Badge());

    /// <summary>"Experimental" badge, like in the Windows app. Tapping it shows an explanation.</summary>
    public static View Badge()
    {
        var t = Label(
            "common.Experimental",
            Resource.Attribute.textAppearanceLabelMedium,
            Color(Resource.Attribute.colorOnTertiaryContainer));
        var shape = new GradientDrawable();
        shape.SetCornerRadius(Dp(12));
        shape.SetColor(Color(Resource.Attribute.colorTertiaryContainer));
        t.Background = shape;
        t.SetPadding(Dp(10), Dp(4), Dp(10), Dp(4));
        t.Click += (_, _) =>
        {
            var builder = new MaterialAlertDialogBuilder(Context);
            builder.SetTitle(Loc.T("common.Experimental"));
            builder.SetMessage(Loc.T("common.ExperimentalHint"));
            builder.SetPositiveButton(Android.Resource.String.Ok, (_, _) => { });
            builder.Show();
        };

        return t;
    }

    /// <summary>Round icon at the start of a row.</summary>
    public static ImageView Round(int icon, double size = 40) => Round(Context.GetDrawable(icon)!, size);

    private static ImageView Round(Drawable icon, double size)
    {
        var i = Icon(icon, OnChosen, size);
        var inside = Dp(size * 0.22);
        i.SetPadding(inside, inside, inside, inside);
        i.Background = Circle(Chosen);

        return i;
    }

    private static GradientDrawable Circle(Color color)
    {
        var circle = new GradientDrawable();
        circle.SetShape(ShapeType.Oval);
        circle.SetColor(color);

        return circle;
    }

    /// <summary>Row with a name and its current value.</summary>
    /// <param name="icon">0 for none.</param>
    /// <param name="end">Icon at the end, 0 for none.</param>
    public static Segment Row(int icon, string name, out TextView value, int end = 0, Action? click = null)
    {
        value = Note();
        return new Segment(
            Line(icon == 0 ? null : Round(icon), Stack(2, Text(name), value), end == 0 ? null : Icon(end, Muted)),
            click);
    }

    /// <summary>Row that opens a section and shows its state.</summary>
    public static Segment Link(int icon, string name, INotifyPropertyChanged vm, Func<string> state, Action open)
    {
        var row = Row(icon, name, out var value, Resource.Drawable.ic_next, open);
        Bind(vm, () => value.Show(Loc.T(state())));
        return row;
    }

    /// <summary>Highlights the selected row and its texts.</summary>
    public static void Mark(Segment row, CompoundButton radio, TextView name, TextView note, bool isOn)
    {
        row.IsChosen = isOn;
        radio.Checked = isOn;
        radio.ButtonTintList = ColorStateList.ValueOf(isOn ? OnChosen : Muted);
        name.SetTextColor(isOn ? OnChosen : OnSurface);
        note.SetTextColor(isOn ? OnChosen : Muted);
    }

    /// <summary>Half-width tile that opens a page and shows its state.</summary>
    public static Segment Tile(int icon, string name, out TextView state, Action click) =>
        Tile(Context.GetDrawable(icon)!, name, out state, click);

    /// <inheritdoc cref="Tile(int, string, out TextView, Action)"/>
    public static Segment Tile(Drawable icon, string name, out TextView state, Action click)
    {
        var title = Label(name, Resource.Attribute.textAppearanceTitleSmallEmphasized, OnSurface);
        state = Label("", Resource.Attribute.textAppearanceBodySmall, Muted);
        state.SetMaxLines(2);
        // Hyphenate long words instead of breaking them at the edge.
        state.TextLocale = Java.Util.Locale.ForLanguageTag(Loc.Now);
        state.HyphenationFrequency = Android.Text.HyphenationFrequency.Normal;
        title.SetSingleLine(true);
        title.Ellipsize = state.Ellipsize = Android.Text.TextUtils.TruncateAt.End;

        var line = Line(Round(icon, 36), Stack(1, title, state), null);
        ((LinearLayout.LayoutParams)line.GetChildAt(1)!.LayoutParameters!).LeftMargin = Dp(12);
        var tile = new Segment(line, click);
        tile.SetPadding(Dp(12), Dp(10), Dp(12), Dp(10));
        tile.SetMinimumHeight(Dp(68));

        return tile;
    }

    /// <summary>Tiles of equal height.</summary>
    public static LinearLayout Tiles(params Segment[] tiles)
    {
        var row = Columns(tiles);
        foreach (var tile in tiles)
        {
            tile.LayoutParameters!.Height = Fill;
        }

        return row;
    }

    /// <summary>Wraps children to new lines when necessary.</summary>
    public static View Flow(params View[] children)
    {
        var flow = new Google.Android.Material.Chip.ChipGroup(Context)
        {
            ChipSpacingHorizontal = Dp(8),
            ChipSpacingVertical = Dp(8),
        };

        foreach (var c in children)
        {
            flow.AddView(c, new ViewGroup.LayoutParams(Wrap, Wrap));
        }

        return flow;
    }

    /// <summary>Label with a rounded background.</summary>
    /// <param name="shape">Background shape, for changing its colour.</param>
    public static TextView Chip(string text, out GradientDrawable shape)
    {
        var t = Label(text, Resource.Attribute.textAppearanceLabelLarge, OnSurface);
        shape = new GradientDrawable();
        shape.SetCornerRadius(Dp(12));
        shape.SetColor(Inset);
        t.Background = new RippleDrawable(ColorStateList.ValueOf(Faded(OnSurface, 40)), shape, null);
        t.Gravity = GravityFlags.Center;
        t.SetPadding(Dp(12), Dp(10), Dp(12), Dp(10));
        t.SetMinWidth(Dp(44));

        return t;
    }

    /// <summary>Ripple background for icon buttons.</summary>
    public static Drawable Touchable(bool filled = true)
    {
        var ripple = ColorStateList.ValueOf(Faded(OnSurface, 40));
        return new RippleDrawable(ripple, filled ? Circle(Chosen) : null, filled ? null : Circle(OnSurface));
    }

    /// <summary>Tab bar.</summary>
    public static View Tabs(string[] names, int chosen, Action<int> choose)
    {
        var tabs = new MaterialButtonToggleGroup(Context) { SingleSelection = true, SelectionRequired = true };
        var ids = new int[names.Length];

        for (var i = 0; i < names.Length; i++)
        {
            var part = i;
            var tab = new MaterialButton(Context, null, Resource.Attribute.materialButtonOutlinedStyle)
            {
                Text = Loc.T(names[i]),
                Id = ids[i] = View.GenerateViewId(),
                Checkable = true,
            };
            tab.SetSingleLine(true);
            tab.SetPadding(Dp(4), 0, Dp(4), 0);
            tab.Click += (_, _) => choose(part);
            tabs.AddView(tab, new LinearLayout.LayoutParams(0, Dp(48), 1));
        }

        tabs.Check(ids[chosen]);
        return tabs;
    }

    /// <summary>Note between rows.</summary>
    public static Segment NoteSegment(string text) => new(Note(text));

    public static LinearLayout Line(View? start, View middle, View? end)
    {
        var line = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
        line.SetGravity(GravityFlags.CenterVertical);

        if (start != null)
        {
            line.AddView(start);
        }

        line.AddView(middle, new LinearLayout.LayoutParams(0, Wrap, 1) { LeftMargin = start == null ? 0 : Dp(16) });

        if (end != null)
        {
            var size = end.LayoutParameters;
            line.AddView(
                end, new LinearLayout.LayoutParams(size?.Width ?? Wrap, size?.Height ?? Wrap) { LeftMargin = Dp(12) });
        }

        return line;
    }

    private static TextView Label(string text, int look, Color color)
    {
        var t = new TextView(Context) { Text = Loc.T(text) };
        t.SetTextAppearance(Themed(look));
        t.SetTextColor(color);

        return t;
    }

    public static TextView Text(string text = "") => Label(text, Resource.Attribute.textAppearanceBodyLarge, OnSurface);

    public static TextView Note(string text = "") => Label(text, Resource.Attribute.textAppearanceBodyMedium, Muted);

    /// <summary>Group heading.</summary>
    public static TextView Caption(string text = "") =>
        Label(text, Resource.Attribute.textAppearanceTitleSmallEmphasized, Accent);

    public static TextView Heading(string text = "") =>
        Label(text, Resource.Attribute.textAppearanceTitleLargeEmphasized, OnSurface);

    /// <summary>Note between groups, aligned with the headings.</summary>
    public static TextView GroupNote(string text) => WithInlineIcons(Note(text));

    /// <summary>Aligns text with the group headings.</summary>
    public static TextView WithInlineIcons(TextView text)
    {
        text.SetPadding(Dp(16), 0, Dp(16), 0);
        return text;
    }

    /// <summary>
    /// Updates the text only if it has changed. Safe to call many times per second, as it avoids unnecessary layouts.
    /// </summary>
    public static void Show(this TextView view, string text)
    {
        if (view.Text != text)
        {
            view.Text = text;
        }
    }

    public static void Visible(this View view, bool visible)
    {
        var wanted = visible ? ViewStates.Visible : ViewStates.Gone;
        if (view.Visibility != wanted)
        {
            view.Visibility = wanted;
        }
    }

    public static ImageView Icon(int resource, Color color, double size = 24) =>
        Icon(Context.GetDrawable(resource)!, color, size);

    private static ImageView Icon(Drawable picture, Color color, double size)
    {
        var i = new ImageView(Context) { LayoutParameters = new LinearLayout.LayoutParams(Dp(size), Dp(size)) };
        i.SetImageDrawable(picture);
        i.SetColorFilter(color);
        i.SetMinimumWidth(Dp(size));
        i.SetMinimumHeight(Dp(size));

        return i;
    }

    public static (TextInputLayout Box, TextInputEditText Text) Field(string hint)
    {
        var box = new TextInputLayout(Context, null, Resource.Attribute.textInputOutlinedStyle) { Hint = Loc.T(hint) };
        var text = new TextInputEditText(box.Context!);
        text.SetSingleLine(true);
        box.AddView(text);

        return (box, text);
    }

    /// <param name="main">Primary button. A page has at most one.</param>
    public static MaterialButton Button(string text, Action click, bool main = false, int icon = 0)
    {
        var b = main
            ? new MaterialButton(Context)
            : new MaterialButton(Context, null, Resource.Attribute.materialButtonTonalStyle);
        b.Text = Loc.T(text);
        b.SetMaxLines(2);
        b.SetMinimumHeight(Dp(56));
        b.InsetTop = b.InsetBottom = 0;
        b.Click += (_, _) => click();

        if (icon != 0)
        {
            b.SetIconResource(icon);
            b.IconGravity = MaterialButton.IconGravityTextStart;
        }

        return b;
    }

    public static MaterialButton Button(string text, RelayCommand command) =>
        Button(text, () => command.Execute(null));

    public static Segment Toggle(string text, Setting<bool> setting, string? note = null)
    {
        var s = new MaterialSwitch(Context) { Text = Loc.T(text) };
        s.SetTextAppearance(Themed(Resource.Attribute.textAppearanceBodyLarge));
        s.SetTextColor(OnSurface);
        s.SwitchPadding = Dp(16);

        void Show()
        {
            s.Checked = setting.Value;
            s.ThumbIconDrawable = setting.Value ? Context.GetDrawable(Resource.Drawable.ic_check) : null;
        }

        s.CheckedChange += (_, e) => setting.Value = e.IsChecked;
        Bind(setting, Show);
        return new Segment(note == null ? s : Stack(4, s, Note(note)));
    }

    public static Segment Slider(
        string text, double min, double max, double step, Setting<double> setting, Func<double, string>? format = null)
    {
        format ??= v => v.ToString("0.0");
        var shown = Label("", Resource.Attribute.textAppearanceLabelLargeEmphasized, Accent);
        var usual = shown.Typeface;
        var digits = MonoFont;
        // Uses steps instead of values, because Slider rejects values between steps and 0.05 is not exact.
        var bar = new Google.Android.Material.Slider.Slider(Context)
        {
            ValueFrom = 0,
            ValueTo = (int)Math.Round((max - min) / step),
            StepSize = 1,
            TickVisible = false,
            LabelBehavior = Google.Android.Material.Slider.LabelFormatter.LabelGone,
            ContentDescription = Loc.T(text),
        };

        void Show()
        {
            bar.Value = (float)Math.Clamp(Math.Round((setting.Value - min) / step), 0, bar.ValueTo);
            var text = format(setting.Value);
            shown.SetTypeface(text.Any(char.IsDigit) ? digits : usual, TypefaceStyle.Bold);
            shown.Show(text);
        }

        bar.AddOnChangeListener(new Moved((value, byUser) =>
        {
            if (byUser)
            {
                setting.Value = Math.Round(min + value * step, 6);
            }
        }));
        Bind(setting, Show);
        var all = Stack(0, Titled(Text(text), shown), bar);
        // The track is inset by the size of its thumb, so move it to align it with the text.
        var place = (LinearLayout.LayoutParams)bar.LayoutParameters!;
        place.LeftMargin = place.RightMargin = bar.TrackHeight / 2 - bar.TrackSidePadding;

        return new Segment(all);
    }

    private sealed class Moved(Action<float, bool> changed)
        : Java.Lang.Object, Google.Android.Material.Slider.Slider.IOnChangeListener
    {
        public void OnValueChange(Google.Android.Material.Slider.Slider slider, float value, bool fromUser) =>
            changed(value, fromUser);

        public void OnValueChange(Java.Lang.Object slider, float value, bool fromUser) => changed(value, fromUser);
    }

    /// <summary>Dropdown that shows the current value below the name.</summary>
    public static Segment Combo<T>(string text, IReadOnlyList<(T Value, string Text)> items, Setting<T> setting)
    {
        int Index() => items.ToList().FindIndex(i => EqualityComparer<T>.Default.Equals(i.Value, setting.Value));

        var row = Row(0, text, out var shown, Resource.Drawable.ic_open, () => Choose(
            text, [.. items.Select(i => Loc.T(i.Text))], Index(), i => setting.Value = items[i].Value));
        Bind(setting, () => shown.Show(Index() is >= 0 and var i ? Loc.T(items[i].Text) : "-"));

        return row;
    }

    public static void Choose(string title, string[] items, int now, Action<int> chosen)
    {
        Android.App.Dialog? dialog = null;
        var builder = new MaterialAlertDialogBuilder(Context);
        builder.SetTitle(Loc.T(title));
        builder.SetSingleChoiceItems(items, now, (_, e) =>
        {
            chosen(e.Which);
            dialog?.Dismiss();
        });
        dialog = builder.Show();
    }

    /// <summary>The app font for custom drawing.</summary>
    public static Typeface? Font => ResourcesCompat.GetFont(Context, Resource.Font.geist);

    /// <summary>Monospaced font for codes and changing numbers.</summary>
    public static Typeface? MonoFont => ResourcesCompat.GetFont(Context, Resource.Font.geist_mono);

    /// <summary>Icon font shared with the Windows app, see <see cref="IconSign"/>.</summary>
    public static Typeface? IconFont => ResourcesCompat.GetFont(Context, Resource.Font.icons);

    public static int Themed(int attribute)
    {
        using var v = new TypedValue();
        Context.Theme!.ResolveAttribute(attribute, v, true);
        return v.ResourceId;
    }

    private static Color Shown(Rgb c) => Android.Graphics.Color.Rgb(c.R, c.G, c.B);

    private static GradientDrawable Dot(Rgb c)
    {
        var d = Circle(Shown(c));
        d.SetStroke(Dp(1), Faded(Muted, 90));

        return d;
    }

    private static readonly Rgb[] Swatches =
        [
            new(255, 0, 0), new(255, 90, 0), new(255, 200, 0), new(0, 255, 60), new(0, 220, 220), new(0, 80, 255),
            new(140, 0, 255), new(255, 0, 120), new(255, 255, 255)
        ];

    public static Segment ColorPick(string text, Setting<Rgb> setting)
    {
        var dot = new View(Context) { LayoutParameters = new ViewGroup.LayoutParams(Dp(40), Dp(40)) };
        Bind(setting, () => dot.Background = Dot(setting.Value));
        return new Segment(Line(null, Text(text), dot), () => PickColor(text, setting));
    }

    // Shown at the bottom without dimming the page, because the controller and the model preview the colour.
    private static void PickColor(string text, Setting<Rgb> setting)
    {
        var hsv = new float[3];
        Android.Graphics.Color.ColorToHSV(Shown(setting.Value), hsv);

        static int Hsv(float h, float s, float v) => Android.Graphics.Color.HSVToColor([h, s, v]);

        ColorBar hue = null!, saturation = null!, brightness = null!;

        void Show()
        {
            hue.Set([.. Enumerable.Range(0, 7).Select(i => Hsv(i * 60 % 360, 1, 1))], hsv[0] / 360, Hsv(hsv[0], 1, 1));
            saturation.Set([Hsv(0, 0, hsv[2]), Hsv(hsv[0], 1, hsv[2])], hsv[1], Hsv(hsv[0], hsv[1], hsv[2]));
            brightness.Set([Hsv(0, 0, 0), Hsv(hsv[0], hsv[1], 1)], hsv[2], Hsv(hsv[0], hsv[1], hsv[2]));
        }

        void Apply()
        {
            var c = new Color(Android.Graphics.Color.HSVToColor(hsv));
            setting.Value = new Rgb(c.R, c.G, c.B);
            Show();
        }

        hue = new ColorBar("android.Hue", v => { hsv[0] = Math.Min(v * 360, 359.9f); Apply(); });
        saturation = new ColorBar("android.Saturation", v => { hsv[1] = v; Apply(); });
        brightness = new ColorBar("common.Brightness", v => { hsv[2] = v; Apply(); });
        Show();
        var ready = new LinearLayout(Context) { Orientation = Orientation.Horizontal };

        foreach (var c in Swatches)
        {
            var b = new View(Context) { Background = Dot(c), ContentDescription = $"#{c.R:X2}{c.G:X2}{c.B:X2}" };
            b.Click += (_, _) =>
            {
                Android.Graphics.Color.ColorToHSV(Shown(c), hsv);
                Apply();
            };

            if (ready.ChildCount > 0)
            {
                ready.AddView(new Space(Context), new LinearLayout.LayoutParams(0, 1, 1));
            }

            ready.AddView(b, new LinearLayout.LayoutParams(Dp(32), Dp(32)));
        }

        Sheet(false, Heading(text), hue, saturation, brightness, ready);
    }

    public static BottomSheetDialog Sheet(bool shade, params View[] children)
    {
        var sheet = new BottomSheetDialog(Context);
        var inside = Stack(16, children);
        inside.SetPadding(Dp(24), 0, Dp(24), Dp(32));
        // For landscape.
        var scroll = new AndroidX.Core.Widget.NestedScrollView(Context);
        scroll.AddView(inside);
        sheet.SetContentView(Stack(0, new BottomSheetDragHandleView(Context), scroll));

        if (!shade)
        {
            sheet.Window!.ClearFlags(WindowManagerFlags.DimBehind);
        }

        sheet.Behavior.State = BottomSheetBehavior.StateExpanded;
        sheet.Behavior.SkipCollapsed = true;
        sheet.Show();

        return sheet;
    }

    public static void Confirm(string title, string text, string ok, Action yes)
    {
        var builder = new MaterialAlertDialogBuilder(Context);
        builder.SetTitle(Loc.T(title));
        builder.SetMessage(Loc.T(text));
        builder.SetPositiveButton(Loc.T(ok), (_, _) => yes());
        builder.SetNegativeButton(Android.Resource.String.Cancel, (_, _) => { });
        builder.Show();
    }

    /// <summary>Text input in a bottom sheet.</summary>
    /// <param name="now">Current text. If it is not empty, an empty input is rejected.</param>
    public static void PromptText(string title, string hint, string now, int longest, Action<string> typed)
    {
        var (box, text) = Field(hint);
        text.Text = now;
        text.SetFilters([new Android.Text.InputFilterLengthFilter(longest)]);
        text.SetSelection(text.Text?.Length ?? 0);
        BottomSheetDialog sheet = null!;

        sheet = Sheet(true, Heading(title), box, Button("calibration.Done", () =>
        {
            var name = text.Text?.Trim() ?? "";
            if (name == "" && now != "") return;

            typed(name);
            sheet.Dismiss();
        }, true));
        sheet.Window!.SetSoftInputMode(SoftInput.AdjustResize | SoftInput.StateVisible);
        text.RequestFocus();
    }

    /// <summary>Runs now and after every change of the view model.</summary>
    public static void Bind(INotifyPropertyChanged vm, Action show)
    {
        vm.PropertyChanged += (_, _) => show();
        show();
    }

    /// <summary>Shows the view only while the condition holds.</summary>
    public static T ShowWhen<T>(INotifyPropertyChanged vm, Func<bool> needed, T view) where T : View
    {
        Bind(vm, () => view.Visible(needed()));
        return view;
    }

    /// <summary>Shows several rows under one condition.</summary>
    public static IEnumerable<Segment> ShowAllWhen(
        INotifyPropertyChanged vm, Func<bool> needed, params Segment[] rows) =>
        rows.Select(row => ShowWhen(vm, needed, row));
}
