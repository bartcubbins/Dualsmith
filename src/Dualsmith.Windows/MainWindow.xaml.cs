// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.DualSense;
using Dualsmith.Shell;
using Dualsmith.ViewModels;
using Dualsmith.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using VirtualKey = Windows.System.VirtualKey;
using VirtualKeyModifiers = Windows.System.VirtualKeyModifiers;

namespace Dualsmith;

/// <summary>
/// Navigation and the current page. Header and controller navigation are in the other parts of the class.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly DispatcherQueueTimer _timer;
    private readonly WindowFrame _frame;
    private readonly WindowPosition _position;
    private readonly PageSigns _signs;
    private readonly PageHistory _history = new();
    private readonly TransitionCollection? _entrance;
    private readonly WindowBackdrop _backdrop;
    private bool _inTray;

    public IntPtr Handle => _frame.Handle;
    public bool IsMinimized => _frame.IsMinimized;
    public bool IsInFront => _frame.IsInFront;

    /// <summary>The window is hidden, so <see cref="Screens"/> may end this process.</summary>
    public bool IsInTray => _inTray;

    // Without a tray icon a hidden window could not be opened again.
    private static bool HasTray => WindowSide.Current?.Link.State is { HasTray: true };

    /// <summary>Glow behind the whole window.</summary>
    public PageLight Light { get; } = new() { IsOfWindow = true };

    public MainWindow()
    {
        InitializeComponent();
        Grid.SetRowSpan(Light, 3);
        Root.Children.Insert(0, Light);

        var pictures = Path.Combine(AppContext.BaseDirectory, "Assets");
        _frame = new WindowFrame(this, Path.Combine(pictures, "WindowIcon.ico"), AppTitle);
        _position = new WindowPosition(AppWindow, _frame);
        _signs = new PageSigns(Root, () => DispatcherQueue.Post(DrawItems));
        ApplyTheme(AppServices.Settings.Settings.Theme);
        _backdrop = new WindowBackdrop(this, Root);
        _entrance = PageHost.ContentTransitions;
        ApplySimpleMode();

        Nav.Loaded += (_, _) => FinishMenu();
        Root.ActualThemeChanged += (_, _) => DrawItems();
        Loc.Set(AppServices.Settings.Settings.Language);
        AddPages(Nav);
        SetItemNames();
        Nav.SelectedItem = Nav.MenuItems[0];
        // Disabled until the first-run wizard is finished.
        Nav.IsPaneVisible = !AppServices.Settings.IsNew;

        _timer = StartTimer(500, () =>
        {
            Sight.SetVisible(!_inTray && !IsMinimized);
            RefreshDevices();
        });
        _timer.Start();
        // Only while the window is active.
        _padTimer = StartTimer(15, FollowPad);

        ListenToKeys();
        FollowServices();
        InitializeDesktop();
        Activated += OnActivated;
        AppWindow.Closing += OnClosing;
        Closed += OnClosed;
    }

    /// <summary>Platform-specific setup, implemented for Linux.</summary>
    partial void InitializeDesktop();

    private DispatcherQueueTimer StartTimer(int milliseconds, Action work)
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        timer.Tick += (_, _) => Logged.Run(work);

        return timer;
    }

    private void OnActivated(object sender, WindowActivatedEventArgs e)
    {
        if (e.WindowActivationState != WindowActivationState.Deactivated)
        {
            // Do not wait for the timer.
            Sight.SetVisible(true);
            _padTimer.Start();
        }
        else
        {
            StopPadNavigation();
        }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        e.Cancel = true;
        if (AppServices.Settings.Settings.CloseToTray && HasTray)
        {
            HideToTray();
        }
        else
        {
            App.Quit();
        }
    }

    private void OnClosed(object sender, WindowEventArgs e)
    {
        _timer.Stop();
        StopPadNavigation();
        PageHost.Content = null;
    }

    // Requires the window to be loaded.
    private void FinishMenu()
    {
        SetItemNames();
        DrawItems();
        ShowPane();
        Root.XamlRoot!.Changed += (root, _) =>
        {
            if (root.RasterizationScale == _signScale) return;

            // Moved to another monitor.
            DrawItems();
            _position.LimitSize();
        };

        if (AppServices.Settings.IsNew)
        {
            WelcomeDialog.Open(Root, () => Nav.IsPaneVisible = true);
        }
    }

    private void ListenToKeys()
    {
        // Windows moves the focus with an emulated Xbox controller, unless the user has disabled it.
        Root.PreviewKeyDown += (_, e) => e.Handled |= !AppServices.Settings.Settings.PadControlsApp
            && e.Key is >= VirtualKey.GamepadA and <= VirtualKey.GamepadRightThumbstickLeft;

        // Return from the page to the menu. WinUI maps circle to Escape, so check the original key.
        // Also if the key was already handled, except by a slider, where it ends the adjustment.
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (HasPopup) return;

            if (GetButton(e.OriginalKey) is { } button && !e.KeyStatus.WasKeyDown)
            {
                OpenPage?.OnButtons(button);
            }

            if (e.OriginalKey is >= VirtualKey.A and <= VirtualKey.Z && !e.KeyStatus.WasKeyDown)
            {
                OpenPage?.OnLetter((char)e.OriginalKey);
            }

            var endsSlider = e.Handled && e.OriginalSource is Slider;
            if (e.OriginalKey == VirtualKey.GamepadB && !endsSlider)
            {
                e.Handled = FocusNavigation();
            }
            else if (e.Key == VirtualKey.GoBack)
            {
                e.Handled = GoBack();
            }
        }), true);

        var back = new KeyboardAccelerator { Key = VirtualKey.Left, Modifiers = VirtualKeyModifiers.Menu };
        back.Invoked += (_, e) => e.Handled = !HasPopup && GoBack();
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Root.KeyboardAccelerators.Add(back);

        // Mouse back button.
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.GetCurrentPoint(Root).Properties.IsXButton1Pressed && !HasPopup)
            {
                e.Handled = GoBack();
            }
        }), true);
    }

    // Maps keys to controller buttons. B and A are used by a well-known code instead of circle and cross.
    private static Buttons? GetButton(VirtualKey key) => key switch
    {
        VirtualKey.Up => Buttons.DPadUp,
        VirtualKey.Down => Buttons.DPadDown,
        VirtualKey.Left => Buttons.DPadLeft,
        VirtualKey.Right => Buttons.DPadRight,
        VirtualKey.B => Buttons.Circle,
        VirtualKey.A => Buttons.Cross,
        _ => null
    };

    private void FollowServices()
    {
        AppServices.AppRequested += () => DispatcherQueue.Post(ToggleByPad);
        // Settings changed on a phone, so refresh the open page.
        AppServices.Remote.Edited += pad => DispatcherQueue.Post(() =>
        {
            if (pad.Profile == AppServices.Selected?.Profile)
            {
                OpenPage?.RefreshSettings();
            }
        });
        AppServices.Edited += (ctx, all) => DispatcherQueue.Post(() =>
        {
            if (ctx != AppServices.Selected || OpenPage is not { } page) return;

            if (all && ctx.Draft is { } draft)
            {
                if (draft.Id == ctx.Profile.ActiveGame)
                {
                    // The edited profile was activated.
                    ShowPage();
                }
                else
                {
                    ShowEditing();
                }
            }
            else if (all && page is not GamesPage)
            {
                // A different profile, so everything may have changed.
                ShowPage();
            }
            else
            {
                page.RefreshSettings();
            }
        });
    }

    /// <summary>Disables transparency and page transitions in simple mode.</summary>
    public void ApplySimpleMode()
    {
        var on = AppServices.Settings.Settings.SimpleMode;
        ApplyBackdrop();
        Root.Style = on ? Ui.Style("PopupStyle") : null;
        PageHost.ContentTransitions = on ? null : _entrance;

        if (on)
        {
            Pad3DView.Release();
        }
    }

    /// <summary>Applies the window background, none in simple mode.</summary>
    public void ApplyBackdrop()
    {
        var settings = AppServices.Settings.Settings;
        if (settings.SimpleMode)
        {
            _backdrop.Clear();
        }
        else if (settings.Backdrop == SettingsViewModel.Mica)
        {
            _backdrop.ShowMica();
        }
        else
        {
            _backdrop.ShowAcrylic(settings.AcrylicClarity);
        }
    }

    public void ApplyTheme(string theme)
    {
        var t = Enum.TryParse<ElementTheme>(theme, out var parsed) ? parsed : ElementTheme.Default;
        Root.RequestedTheme = t;
        _frame.Theme = t;
    }

    internal static BitmapImage Picture(string file, int width) =>
        new(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", file)))
        {
            DecodePixelType = DecodePixelType.Logical,
            DecodePixelWidth = width
        };

    /// <summary>Restores the last position.</summary>
    public void ShowFirst() => _position.Show(Activate);

    public void Minimize() => _frame.Minimize();

    /// <summary>Hides the window immediately because the app exits.</summary>
    public void HideNow()
    {
        _timer.Stop();
        _frame.Hide();
    }

    private void HideToTray()
    {
        _inTray = true;
        _frame.Hide();
        Sight.SetVisible(false);
        // Stops 3D rendering.
        PageHost.Content = null;
        MemoryCleanup.CollectSoon(DispatcherQueue);
    }

    public void ShowFromTray()
    {
        if (_inTray)
        {
            _inTray = false;
            ShowPage();
        }

        Sight.SetVisible(true);
        _frame.EndMinimized();
        ShowFirst();
        _frame.BringToFront();
    }

    public static string GetTitle(string? tag) => Loc.T(tag switch
    {
        "home" => "app.Home",
        "tester" => "app.Tester",
        "calibration" => "app.Calibration",
        "lighting" => "app.LightingAndCharging",
        "sound" => "app.Sound",
        "trackpad" => "app.TouchpadAndShortcuts",
        "emulation" => "app.Emulation",
        "games" => "games.Title",
        "info" => "app.AboutTheController",
        "phone" => "app.Phone",
        "overlay" => "app.Overlay",
        "guide" => "guide.Title",
        "support" => "app.Support",
        "paint" => "paint.Title",
        _ => "app.Settings",
    });

    /// <summary>Creates the main menu items, also used by the guides.</summary>
    internal static void AddPages(NavigationView menu)
    {
        foreach (var group in NavSigns.Groups)
        {
            if (menu.MenuItems.Count > 0)
            {
                menu.MenuItems.Add(new NavigationViewItemSeparator());
            }

            foreach (var page in group)
            {
                menu.MenuItems.Add(new NavigationViewItem { Tag = page, Content = GetTitle(page) });
            }
        }
    }

    private void SetItemNames()
    {
        var items = Nav.MenuItems.OfType<NavigationViewItem>().Append(Guide).Append(Support).ToList();
        if (Nav.SettingsItem is NavigationViewItem settings)
        {
            items.Add(settings);
        }

        foreach (var item in items)
        {
            var title = GetTitle(ReferenceEquals(item, Nav.SettingsItem) ? null : (string)item.Tag);
            item.Content = title;
            AutomationProperties.SetName(item, title);
        }

        ToolTipService.SetToolTip(BackButton, Loc.T("app.Back"));
        AutomationProperties.SetName(BackButton, Loc.T("app.Back"));
        HowTo.Content = Loc.T("guide.HowTo");
        ToolTipService.SetToolTip(PadOff, Loc.T("tray.TurnOffTheController"));
        AutomationProperties.SetName(PadOff, Loc.T("tray.TurnOffTheController"));
        BluetoothOff.Content = Loc.T("common.DisconnectBluetooth");
        ToolTipService.SetToolTip(BluetoothOff, Loc.T("app.ConnectedByCableAndBluetooth"));
        ToolTipService.SetToolTip(PadBoth, Loc.T("app.ConnectedByCableAndBluetooth"));
        FindDevice.Content = Loc.T("app.Find");
        ToolTipService.SetToolTip(FindDevice, Loc.T("app.TheSelectedControllerBlinks"));
        ToolTipService.SetToolTip(GameBox, Loc.T("games.WhichToSetUp"));
        DeviceBox.PlaceholderText = Loc.T("common.NoControllerConnected");
        AutomationProperties.SetName(DeviceBox, Loc.T("app.SelectedController"));
        AutomationProperties.SetName(GameBox, Loc.T("games.Profile"));
        _shownGames = [];
    }

    private NavigationViewItem? _chosen;
    private double _signScale;

    /// <summary>Draws the page icons in the configured style.</summary>
    public void DrawItems()
    {
        _chosen = Nav.SelectedItem as NavigationViewItem;
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>().Append(Guide).Append(Support))
        {
            DrawItem(item);
        }

        if (Nav.SettingsItem is NavigationViewItem settings)
        {
            DrawItem(settings);
        }
    }

    private void DrawItem(NavigationViewItem item)
    {
        // The icons are drawn once the window has loaded.
        if (Root.XamlRoot is not { } root) return;

        _signScale = root.RasterizationScale;
        item.Icon = new ImageIcon
        {
            Source = Sign(ReferenceEquals(item, Nav.SettingsItem) ? "settings" : (string)item.Tag, item == _chosen, 20)
        };
    }

    /// <summary>Icon of a page, as in the menu.</summary>
    public SvgImageSource Sign(string page, bool isChosen, double size) => _signs.Draw(page, isChosen, size);

    /// <summary>Applies the configured language and reloads the current page.</summary>
    public void ApplyLanguage()
    {
        Loc.Set(AppServices.Settings.Settings.Language);
        SetItemNames();
        ShowPage();
    }

    /// <summary>Reloads the current page after settings were changed elsewhere.</summary>
    public void ReloadPage() => ShowPage();

    private void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, Support))
        {
            SupportDialog.Open(Support);
        }
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var before = _chosen;
        _chosen = Nav.SelectedItem as NavigationViewItem;

        if (NavSigns.ShowsChoice(AppServices.Settings.Settings.NavLook))
        {
            if (before != null && before != _chosen)
            {
                DrawItem(before);
            }

            if (_chosen != null)
            {
                DrawItem(_chosen);
            }
        }

        Navigate();
    }

    private string GetTag(object item) =>
        ReferenceEquals(item, Nav.SettingsItem) ? "settings" : (string)((NavigationViewItem)item).Tag;

    /// <summary>Navigates to a page by its tag.</summary>
    /// <param name="profile">Id of the profile to edit there, without activating it.</param>
    public void Open(string page, string? profile = null)
    {
        _history.SetNext(new(page, profile));
        Select(page);
    }

    private void Select(string page)
    {
        var item = page == "settings"
            ? Nav.SettingsItem
            : Nav.MenuItems.Append(Guide).OfType<NavigationViewItem>().First(i => (string)i.Tag == page);
        if (ReferenceEquals(Nav.SelectedItem, item))
        {
            Navigate();
        }
        else
        {
            Nav.SelectedItem = item;
        }
    }

    private void Navigate()
    {
        _history.Visit(GetTag(Nav.SelectedItem));
        BackButton.IsEnabled = _history.CanGoBack;
        ShowPage();
    }

    // Returns false if there is no previous page.
    private bool GoBack()
    {
        if (_history.StepBack() is not { } to) return false;

        Select(to.Page);
        return true;
    }

    private void HowTo_Click(object sender, RoutedEventArgs e)
    {
        if (GuidePage.GetTopic(_history.Now.Page) is { } topic)
        {
            GuidePage.Choose(topic);
        }

        Open("guide");
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => GoBack();

    // The home page extends below the header and shows the name and battery itself.
    private bool _isHome;

    // Null if the page does not depend on a controller.
    private DevicePage? OpenPage => (PageHost.Content as PageFrame)?.Page;

    private void ShowPage()
    {
        if (_inTray) return;

        var tag = _history.Now.Page;
        ChooseProfile();
        _isHome = tag == "home";
        // Leave room for the round button of the home page.
        Header.Padding = Header.Padding with { Right = _isHome ? 76 : 24 };

        if (!PageHistory.SetsUpProfile(tag))
        {
            GameBox.Visibility = Visibility.Collapsed;
        }

        PageTitle.Text = _isHome ? "" : GetTitle(tag);
        ArrangeHeader();
        HowTo.Visibility = GuidePage.GetTopic(tag) != null ? Visibility.Visible : Visibility.Collapsed;

        if (_isHome)
        {
            BatteryPill.Visibility = Visibility.Collapsed;
        }

        Grid.SetRow(PageHost, _isHome ? 0 : 2);
        Grid.SetRowSpan(PageHost, _isHome ? 3 : 1);
        PageHost.Content = tag switch
        {
            "phone" => new PhonePage(),
            "overlay" => new OverlayPage(),
            "guide" => new GuidePage(),
            "settings" => new SettingsPage(),
            "paint" => new PaintPage(),
            _ => PadPages.Find(tag, _history.Now.Profile),
        };
        MemoryCleanup.CollectSoon(DispatcherQueue);
    }
}
