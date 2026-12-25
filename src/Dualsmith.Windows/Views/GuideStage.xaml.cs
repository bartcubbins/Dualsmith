// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Dualsmith.Views;

/// <summary>
/// Miniature app window with real pages and a simulated controller, in which guides are played with an animated mouse
/// pointer and camera. Isolated from settings, games and Windows, and not interactive.
/// </summary>
public sealed partial class GuideStage : UserControl
{
    /// <summary>Unscaled width of the miniature window.</summary>
    public const double FullWidth = 1200, FullHeight = 750;

    // In seconds: duration of a mouse movement, and the delay before a click.
    private const double Goes = 0.9, Waits = 0.35;
    // In radians, less than a pixel across the window.
    private const float Tilt = 0.001f;

    private DualSenseDevice? _usb, _bluetooth;
    private (DualSenseDevice Device, DemoPad Pad)? _pad;
    private DeviceContext? _ctx;
    private StepDialog? _dialog;
    private GuideScene? _scene;
    // Incremented for each scene, to detect outdated ones.
    private int _run;

    // Also read on the input thread.
    private double _time, _stepSince;
    private int _step = -1;

    // Current action of the mouse pointer.
    private int _act;
    private double _actTime, _missed;
    private FrameworkElement? _target;
    private bool _done;
    private double _slideFrom;
    private Point _at = new(FullWidth * 0.6, FullHeight * 0.75), _from;
    private double _clicked = 10;

    private readonly GuideCamera _camera = new(FullWidth, FullHeight);

    /// <summary>The page is loaded and the scene can start.</summary>
    public bool IsReady { get; private set; }

    public GuideStage()
    {
        InitializeComponent();
        AppSign.Source = MainWindow.Picture("WindowIcon.ico", 16);
        MainWindow.AddPages(Nav);

        foreach (var page in new[] { "guide", "support" })
        {
            Nav.FooterMenuItems.Add(new NavigationViewItem { Tag = page, Content = MainWindow.GetTitle(page) });
        }

        ActualThemeChanged += (_, _) => DrawItems();
    }

    private void NavIsLoaded(object sender, RoutedEventArgs e) => DrawItems();

    private void RefuseFocus(UIElement sender, GettingFocusEventArgs e) => e.TryCancel();

    private void Fit(object sender, SizeChangedEventArgs e)
    {
        Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        _camera.SkipAnimation();
        UpdateCamera(0);
    }

    private void Begin(object sender, RoutedEventArgs e)
    {
        if (_ctx == null && _scene is { } scene)
        {
            Show(scene);
        }
    }

    private void End(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            Close();
        }
    }

    /// <summary>
    /// Exposed to screen readers as a single picture, since the steps contain the same information as text.
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Picture(this);

    private sealed partial class Picture(GuideStage stage) : FrameworkElementAutomationPeer(stage)
    {
        protected override IList<AutomationPeer> GetChildrenCore() => new List<AutomationPeer>();
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    }

    private void DrawItems()
    {
        if (App.Window is not { } window || XamlRoot == null) return;

        foreach (var item in Nav.MenuItems
            .Concat(Nav.FooterMenuItems)
            .Append(Nav.SettingsItem)
            .OfType<NavigationViewItem>())
        {
            var page = item.Tag as string is { } tag && NavSigns.Pages.Contains(tag) ? tag : "settings";
            item.Icon = new ImageIcon { Source = window.Sign(page, ReferenceEquals(item, Nav.SelectedItem), 20) };

            if (page == "settings")
            {
                item.Content = MainWindow.GetTitle(page);
            }
        }
    }

    private NavigationViewItem? GetItem(string page) => page == "settings"
        ? Nav.SettingsItem as NavigationViewItem
        : Nav.MenuItems
            .Concat(Nav.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => (string)i.Tag == page);

    // page: page tag, empty if no controller is connected.
    // profile: id of the edited profile.
    private void NavigateTo(string page, string? profile = null)
    {
        if (_ctx is not { } ctx) return;

        ctx.Draft = profile == null || profile == ctx.Profile.ActiveGame || !PageHistory.SetsUpProfile(page)
            ? null
            : new ProfileDraft(ctx.Profile, profile, () => { });
        ClosePopup();
        _dialog = null;
        Over.Children.Clear();
        Over.Visibility = Visibility.Collapsed;
        Heading.Text = page == "" ? "" : MainWindow.GetTitle(page);
        Nav.SelectedItem = GetItem(page == "" ? "tester" : page);
        DrawItems();
        ShowPad(page == "" ? null : ctx);
        ShowProfiles(page, profile, ctx);
        Place.Content = page switch
        {
            "" => new NoController(),
            // They appear to be on, but no servers are started.
            "phone" => new PhonePage(
                new RemoteServer(new RemotePads(), new(), () => { }, ""), new() { Enabled = true }),
            "overlay" => new OverlayPage(
                new OverlayServer(() => null, new()), new() { Overlay = new() { Enabled = true } }),
            "settings" => new SettingsPage(isShow: true),
            "paint" => new PaintPage(ctx),
            _ => PadPages.Find(page, profile, ctx, ShowDialog, NavigateTo),
        };
    }

    private void ShowPad(DeviceContext? ctx)
    {
        PadPicture.Source = MainWindow.Picture(
            PadStills.Find(ctx == null ? PadSkin.All[0] : AppServices.GetSkin(ctx)), 46);
        PadPicture.Opacity = ctx == null ? 0.4 : 1;
        PadName.Text = ctx == null ? Loc.T("common.NoControllerConnected") : "DualSense";
        PadState.Text = ctx == null ? ""
            : ctx.Device.IsBluetooth ? "Bluetooth"
            : "USB";
        PadState.Visibility = ctx == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // The list of profiles, with the profile bar above the settings of the selected one.
    private void ShowProfiles(string page, string? chosen, DeviceContext ctx)
    {
        Head.Content = null;
        Bar.Content = null;
        if (!PageHistory.SetsUpProfile(page) || ctx.Profile.Games.Count == 0) return;

        string[] ids = ["", .. ctx.Profile.Games.Select(g => g.Id)];
        var now = ctx.Profile.ActiveGame;
        var box = new ComboBox
        {
            MinWidth = 180,
            ItemsSource = ids.Select(id => MainWindow.GetName(ctx.Profile, id) is var name && id == now
                ? Loc.F("games.NameNow", name)
                : name).ToList(),
            SelectedIndex = Array.IndexOf(ids, ctx.Draft?.Id ?? now),
        };
        AutomationProperties.SetName(box, Loc.T("games.Profile"));
        box.SelectionChanged += (_, _) => DispatcherQueue.Post(() => NavigateTo(page, ids[box.SelectedIndex]));
        Head.Content = box;
        if (chosen == null) return;

        Bar.Content = new ProfileBar(ctx.Profile, chosen, () =>
        {
            ctx.Control.SwitchGame(chosen).Wait();
            NavigateTo(page, chosen);
        }, () => NavigateTo("games", chosen));
    }

    // Shows a dialog that was requested by the page.
    private void ShowDialog(StepDialog dialog)
    {
        _dialog = dialog;
        Over.Children.Clear();
        Over.Children.Add(new Border { Style = Ui.Style("GuideSmokeStyle") });
        Over.Children.Add(dialog.Embed());
        Over.Visibility = Visibility.Visible;
    }

    // Shows the content of a drop-down list or flyout inside the stage. The real one would open on top of the app.
    private void OpenPopup(FlyoutBase flyout, FrameworkElement at)
    {
        ClosePopup();
        if (flyout is not (LazyFlyout or MenuFlyout)) return;

        var content = flyout is LazyFlyout lazy ? lazy.Create() : Menu((MenuFlyout)flyout);
        var card = new Border
        {
            Style = Ui.Style("CalloutStyle"),
            Padding = new Thickness(flyout is MenuFlyout ? 4 : 14),
            Child = content
        };
        Popups.Children.Add(card);
        Screen.UpdateLayout();
        var place = at.TransformToVisual(Screen).TransformBounds(new Rect(0, 0, at.ActualWidth, at.ActualHeight));

        Canvas.SetLeft(card, Math.Clamp(place.X, 8, Math.Max(8, FullWidth - card.ActualWidth - 8)));
        var below = place.Bottom + 4;
        Canvas.SetTop(
            card,
            below + card.ActualHeight <= FullHeight - 8
                ? below
                : Math.Max(8, Math.Min(place.Y - card.ActualHeight - 4, FullHeight - card.ActualHeight - 8)));
    }

    private void ClosePopup() => Popups.Children.Clear();

    private static StackPanel Menu(MenuFlyout menu)
    {
        var rows = new StackPanel { MinWidth = 180 };
        foreach (var item in menu.Items.Where(i => i.Visibility == Visibility.Visible))
        {
            if (item is not MenuFlyoutItem { Command: { } command } entry) continue;

            var text = Ui.Text(entry.Text);
            var row = entry.Icon is FontIcon { Glyph: var glyph } ? Ui.Row(Ui.Icon(glyph), text) : Ui.Row(text);
            row.Spacing = 12;
            var button = new Button
            {
                Content = row,
                Command = command,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(11, 7, 16, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(button, entry.Text);
            rows.Children.Add(button);
        }

        return rows;
    }

    /// <summary>Plays a scene from the beginning.</summary>
    public async void Show(GuideScene scene)
    {
        var run = ++_run;
        _scene = scene;
        IsReady = false;
        Screen.Opacity = 0;

        try
        {
            await Prepare(scene, run);
        }
        catch (Exception ex)
        {
            // The text of the guide is still available.
            App.Log(ex);
        }

        if (run == _run)
        {
            IsReady = true;
        }
    }

    private async Task Prepare(GuideScene scene, int run)
    {
        CloseGuide();
        _pad = Connect(scene.IsBluetooth);
        var real = AppServices.Selected?.Profile;
        var profile = new DeviceProfile { BodyColor = real?.BodyColor ?? "", Skin = real?.Skin };
        scene.Setup?.Invoke(profile);
        _time = 0;
        _step = -1;
        _stepSince = 0;
        _pad.Value.Pad.Script = () => GuideMotion.At(scene.Pad, _time, _step, _time - _stepSince);
        _ctx = new DeviceContext(_pad.Value.Device, profile, isShow: true);
        _pad.Value.Device.OutputEnabled = true;
        _act = 0;
        _actTime = 0;
        _missed = 0;
        _target = null;
        _done = false;
        _clicked = 10;
        NavigateTo(scene.Page, scene.IsDraft ? profile.Games[0].Id : null);
        // The page needs to be laid out first.
        await Task.Delay(60);

        foreach (var act in scene.Before)
        {
            for (var tries = 0; tries < 40 && run == _run && !await Perform(act, scene); tries++)
            {
                await Task.Delay(25);
            }

            if (run != _run) return;
        }

        CountSteps();
        _target = null;
        // The scene is not visible yet.
        _camera.SkipAnimation(forget: true);
    }

    // Performs an action before the scene starts, without animation.
    private async Task<bool> Perform(GuideAct act, GuideScene scene)
    {
        if (act is GuideFinish)
        {
            if (_dialog is not { } dialog || _pad is not { } pad) return false;

            var step = dialog.StepNumber;
            const double enough = 8;
            await pad.Pad.Rush(t => GuideMotion.At(scene.Pad, t, step, t), enough);

            return dialog.StepNumber != step || dialog.Force();
        }

        Screen.UpdateLayout();
        if (Find(act) is not { } target) return false;

        CompleteAct(act, target);
        Screen.UpdateLayout();
        return true;
    }

    // The demo script restarts with every step of a calibration.
    private void CountSteps()
    {
        var step = _dialog?.StepNumber ?? -1;
        if (step == _step) return;

        _stepSince = _time;
        _step = step;
    }

    private (DualSenseDevice, DemoPad) Connect(bool isBluetooth)
    {
        if (_pad is { } known && known.Device.IsBluetooth == isBluetooth) return known;

        // Values that demo controllers do not provide.
        var pad = new DemoPad(isBluetooth ? 9 : 8, isBluetooth);
        var device = new DualSenseDevice(pad);

        if (isBluetooth)
        {
            (_bluetooth, _usb) = (device, DisposeDevice(_usb));
        }
        else
        {
            (_usb, _bluetooth) = (device, DisposeDevice(_bluetooth));
        }

        return (device, pad);
    }

    private static DualSenseDevice? DisposeDevice(DualSenseDevice? device)
    {
        if (device != null)
        {
            // Blocks until its threads have exited.
            Task.Run(device.Dispose);
        }

        return null;
    }

    // Unloads the page and its resources.
    private void CloseGuide()
    {
        ClosePopup();
        _dialog = null;
        Over.Children.Clear();
        Place.Content = null;
        _ctx?.Dispose();
        _ctx = null;
    }

    private void Close()
    {
        _run++;
        IsReady = false;
        CloseGuide();
        _pad = null;
        (_usb, _bluetooth) = (DisposeDevice(_usb), DisposeDevice(_bluetooth));
    }

    /// <param name="passed">Seconds since the last frame.</param>
    public void Play(double passed)
    {
        if (!IsReady || _scene is not { } scene) return;

        _time += passed;
        CountSteps();
        Screen.Opacity = Math.Min(1, Screen.Opacity + passed * 5);
        _clicked += passed;

        const double first = 0.5;
        if (_act < scene.Acts.Length && _time >= first)
        {
            Step(scene.Acts[_act], passed);
        }

        UpdateCamera(passed);
    }

    private void Step(GuideAct act, double passed)
    {
        if (_target == null || (!_done && !_target.IsLoaded))
        {
            _target = Find(act);
            if (_target == null)
            {
                // The page may still be loading.
                const double patience = 1.5;
                if ((_missed += passed) < patience) return;

                Debug.WriteLine($"Guide: {_scene!.Page} has no {act}");
#if DEBUG
                App.Log(new InvalidOperationException($"Guide: {_scene.Page} has no {act}"));
#endif
                Next();
                return;
            }

            Reveal(_target);
            _from = _at;
            _actTime = 0;

            if (_target is Slider s)
            {
                _slideFrom = s.Value;
            }
        }

        _actTime += passed;
        if (!_done)
        {
            var to = GetPoint(_target);
            var k = GuideMotion.Soft(_actTime / Goes);
            _at = new Point(_from.X + (to.X - _from.X) * k, _from.Y + (to.Y - _from.Y) * k);
        }

        if (act is GuideSlide slide && _target is Slider slider && _actTime >= Goes + Waits)
        {
            var k = GuideMotion.Soft((_actTime - Goes - Waits) / 1.2);
            slider.Value = _slideFrom + (slide.To - _slideFrom) * k;
            _at = GetPoint(slider);
        }
        else if (!_done && _actTime >= Goes + Waits)
        {
            _done = true;
            if (act is not GuideLook)
            {
                _clicked = 0;
            }

            if (act is not GuideLook)
            {
                CompleteAct(act, _target);
            }
        }

        if (_actTime >= act.Seconds)
        {
            Next();
        }
    }

    private void Next()
    {
        _act++;
        _actTime = 0;
        _missed = 0;
        _target = null;
        _done = false;
    }

    private void CompleteAct(GuideAct act, FrameworkElement target)
    {
        switch (act)
        {
            case GuideGo or GuideConnect:
                NavigateTo(act.Target);
                break;
            case GuidePick pick when target is ComboBox box:
                box.SelectedIndex = box.Items
                    .Select(i => i as string ?? "")
                    .ToList()
                    .FindIndex(i => i == Loc.T(pick.Value));
                break;
            case GuideSlide slide when target is Slider slider:
                slider.Value = slide.To;
                break;
            case GuideClick click:
                var fromPopup = Contains(Popups, target);
                Press(target);

                if (fromPopup && !click.Stays)
                {
                    ClosePopup();
                }

                break;
        }
    }

    private void Press(FrameworkElement target)
    {
        switch (target)
        {
            case SelectorBarItem item when FindAncestor<SelectorBar>(item) is { } bar: bar.SelectedItem = item; break;
            case ListViewItem item: item.IsSelected = true; break;
            case ToggleSwitch toggle: toggle.IsOn = true; break;
            case Expander expander: expander.IsExpanded = true; break;
            case Button { Flyout: { } flyout }: OpenPopup(flyout, target); break;
            case ToggleButton { IsEnabled: true } toggle: new ToggleButtonAutomationPeer(toggle).Toggle(); break;
            case Button { IsEnabled: true } button: new ButtonAutomationPeer(button).Invoke(); break;
        }
    }

    // Only scrolls the page inside the stage, never the guide itself.
    private void Reveal(FrameworkElement target)
    {
        if (FindAncestor<ScrollViewer>(target) is not { Content: UIElement content } view
            || !Contains(Screen, view)) return;

        var y = target.TransformToVisual(content).TransformPoint(default).Y;
        var top = view.VerticalOffset;

        var height = view.ViewportHeight;
        if (y < top + 20 || y + target.ActualHeight > top + height - 20)
        {
            view.ChangeView(null, Math.Max(0, y - Math.Max(20, (height - target.ActualHeight) * 0.35)), null);
        }
    }

    private Point GetPoint(FrameworkElement e)
    {
        var part = e switch
        {
            Slider s => 0.02 + 0.96 * (s.Value - s.Minimum) / (s.Maximum - s.Minimum),
            Expander or ListViewItem => 0.3,
            _ => 0.5,
        };
        var height = e is Expander ? Math.Min(e.ActualHeight, 50) : e.ActualHeight;
        return e.TransformToVisual(Screen).TransformPoint(new Point(e.ActualWidth * part, height * 0.5));
    }

    private FrameworkElement? Find(GuideAct act)
    {
        if (act is GuideGo) return GetItem(act.Target);
        if (act is GuideConnect) return Place;

        var text = Loc.T(act.Target);
        // Search the topmost elements first. Nothing behind a dialog can be clicked.
        UIElement[] places = _dialog != null ? [Popups, Over] : [Popups, Head, Bar, Place];
        return places.Select(p => FindControl(p, text)).FirstOrDefault(c => c != null)
            ?? places.Select(p => FindText(p, text)).FirstOrDefault(c => c != null);
    }

    private static FrameworkElement? FindControl(DependencyObject root, string text) =>
        Search(root, e => e is Control c && IsCalled(c, text));

    private static bool IsCalled(Control c, string text) =>
        GetName(c) is { Length: > 0 } name
            && (name == text
                || name.StartsWith(text + ":", StringComparison.Ordinal)
                || name.StartsWith(text + ",", StringComparison.Ordinal));

    private static FrameworkElement? FindText(DependencyObject root, string text) =>
        Search(root, e => e is TextBlock t && t.Text == text);

    private static string GetName(Control c) => c switch
    {
        SelectorBarItem item => item.Text,
        _ => AutomationProperties.GetName(c) is { Length: > 0 } name
            ? name
            : (c as ContentControl)?.Content as string ?? "",
    };

    private static FrameworkElement? Search(DependencyObject root, Func<FrameworkElement, bool> isIt)
    {
        if (root is UIElement { Visibility: Visibility.Collapsed }) return null;
        if (root is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } e && isIt(e)) return e;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (Search(VisualTreeHelper.GetChild(root, i), isIt) is { } found) return found;
        }

        return null;
    }

    private static T? FindAncestor<T>(DependencyObject e) where T : class
    {
        for (var up = VisualTreeHelper.GetParent(e); up != null; up = VisualTreeHelper.GetParent(up))
        {
            if (up is T found) return found;
        }

        return null;
    }

    private static bool Contains(DependencyObject all, DependencyObject part)
    {
        for (DependencyObject? up = part; up != null; up = VisualTreeHelper.GetParent(up))
        {
            if (ReferenceEquals(up, all)) return true;
        }

        return false;
    }

    // What the camera should focus on, or null while the next target has not been found.
    private GuideView? Subject()
    {
        const double around = 90;
        // Dialogs are large enough without zooming.
        const double aroundDialog = 16;

        GuideView GetView(FrameworkElement e, double room, FrameworkElement? with = null)
        {
            var place = GetPlace(e);
            if (with != null)
            {
                place.Union(GetPlace(with));
            }

            return new(place.X, place.Y, place.Width, place.Height, room);
        }

        var target = _target is { IsLoaded: true } known ? known : null;
        var room = _dialog != null ? aroundDialog : around;
        if (Popups.Children.FirstOrDefault() is FrameworkElement popup) return GetView(popup, room, target);
        if (_dialog != null && Over.Children.LastOrDefault() is FrameworkElement card) return GetView(card, room);

        var isOver = _scene is not { } scene || _act >= scene.Acts.Length;
        if (isOver || target == Place) return new GuideView(0, 0, FullWidth, FullHeight, 0);
        if (target == null) return null;

        // A title refers to the whole card.
        if (target is TextBlock && FindAncestor<Border>(target) is { } whole && whole.ActualHeight < FullHeight * 0.7)
        {
            return GetView(whole, room);
        }

        return GetView(target, room);
    }

    private Rect GetPlace(FrameworkElement e) =>
        e.TransformToVisual(Screen).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));

    private void UpdateCamera(double passed)
    {
        if (ActualWidth < 10 || ActualHeight < 10) return;

        _camera.Update(passed, ActualWidth, ActualHeight, IsReady ? Subject() : null);
        Camera.SetView(Screen, _camera.Scale, _camera.Left, _camera.Top, Tilt);

        var hasMouse = _scene is { Acts.Length: > 0 } && IsReady;
        Mouse.Visibility = hasMouse ? Visibility.Visible : Visibility.Collapsed;
        if (hasMouse)
        {
            ShowMouse(_at.X * _camera.Scale + _camera.Left, _at.Y * _camera.Scale + _camera.Top);
        }
    }

    private void ShowMouse(double x, double y)
    {
        Pointer.Translation = new Vector3((float)x, (float)y, 0);
        Ring.Translation = new Vector3((float)(x - Ring.Width / 2), (float)(y - Ring.Height / 2), 0);

        const double seconds = 0.5;
        var ring = _clicked / seconds;
        Ring.Opacity = ring <= 1 ? 1 - ring : 0;
        RingSize.ScaleX = RingSize.ScaleY = 0.4 + 0.8 * Math.Clamp(ring, 0, 1);
    }
}
