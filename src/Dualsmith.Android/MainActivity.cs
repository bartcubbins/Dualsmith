// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using AndroidX.Activity;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using AndroidX.Transitions;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Dualsmith.Droid.Pad3D;
using Dualsmith.Pad3D;
using Google.Android.Material.AppBar;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Color;
using Google.Android.Material.Navigation;
using Google.Android.Material.NavigationRail;
using Google.Android.Material.Transition;
using Orientation = Android.Widget.Orientation;

namespace Dualsmith.Droid;

// No backups: the pairing key must not leave the phone.
[Application(
    Label = "Dualsmith",
    Icon = "@mipmap/icon",
    Theme = "@style/AppTheme",
    AllowBackup = false,
    SupportsRtl = false)]
public sealed class App(IntPtr handle, Android.Runtime.JniHandleOwnership transfer) : Application(handle, transfer)
{
    /// <summary>May outlive the activity, see <see cref="WatchService"/>.</summary>
    internal static PcLink Link { get; } = new();

    public override void OnCreate()
    {
        base.OnCreate();
        Loc.Set(Store.Settings.Language);
        DynamicColors.ApplyToActivitiesIfAvailable(this);
    }
}

/// <summary>
/// The only screen: the model on top, the chosen tab below, the tabs at the bottom or at the side of a wide screen.
/// Turning the phone does not restart it, the connection goes on.
/// </summary>
[Activity(
    Name = "dev.cubbins.dualsmith.MainActivity",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden
        | ConfigChanges.Navigation | ConfigChanges.Density)]
[IntentFilter(
    [Android.Content.Intent.ActionView],
    Categories = [Android.Content.Intent.CategoryDefault, Android.Content.Intent.CategoryBrowsable],
    DataScheme = PairingQr.Scheme,
    DataHost = PairingQr.Host)]
public sealed class MainActivity
    : AppCompatActivity, Choreographer.IFrameCallback, NavigationBarView.IOnItemSelectedListener,
        NavigationBarView.IOnItemReselectedListener
{
    internal enum Tab { Pad, Light, Games, Sound, Touchpad }

    private PcLink _link = null!;
    private PadView _pad = null!;
    private LinearLayout _root = null!, _body = null!;
    private FrameLayout _stage = null!, _place = null!;
    private MaterialToolbar _bar = null!;
    private IMenuItem _paint = null!, _settingsItem = null!;
    private TextView _modelNote = null!, _motto = null!;
    private NavigationBarView _tabs = null!, _rail = null!;
    private Back _back = null!;
    private Page? _page;
    private RemoteClient? _client;
    private Tab _tab;
    private bool _visible, _settings;
    private int _bottom;

    // The open sub-page of the tab, or null for the tab itself.
    private string? _part;

    // What is currently shown, to tell a new page from a refresh of the same one.
    private (string What, int Depth, Tab Tab)? _shown;

    private ScrollView? _scroll;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Ui.Context = this;
        _tab = (Tab)(savedInstanceState?.GetInt("tab") ?? 0);
        _link = App.Link;
        Build();
        _back = new Back(GoBack);
        OnBackPressedDispatcher.AddCallback(this, _back);
        _link.Changed += OnLink;
        SettingsPage.LanguageChanged += OnLanguage;
        PhoneUpdates.Updates.Found += OnUpdate;

        if (savedInstanceState == null)
        {
            ReadLink(Intent);
        }
    }

    // The link from the QR code, kept until the network permission is granted.
    private string? _qr;

    private void ReadLink(Android.Content.Intent? intent)
    {
        // The recent apps list delivers the same intent again, long after the code has expired.
        if (intent?.Action == Android.Content.Intent.ActionView
            && !intent.Flags.HasFlag(Android.Content.ActivityFlags.LaunchedFromHistory))
        {
            _qr = intent.DataString;
        }
    }

    protected override void OnNewIntent(Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        ReadLink(intent);

        if (_visible)
        {
            OpenLink();
        }
    }

    private void OpenLink()
    {
        if (_qr is not { } text || _link.State == LinkState.NeedsPermission) return;

        _qr = null;
        ConnectPage.OpenLink(_link, text);
    }

    private sealed class Back(Action pressed) : OnBackPressedCallback(false)
    {
        public override void HandleOnBackPressed() => pressed();
    }

    private void Build()
    {
        CreateBar();
        CreateModel();
        CreateTabs();
        BuildLayout();
        DrawBehindBars();
    }

    private void CreateBar()
    {
        _bar = new MaterialToolbar(this);
        _bar.SetBackgroundColor(Color.Transparent);
        _bar.SetNavigationIconTint(Ui.OnSurface);
        _bar.NavigationContentDescription = GetString(Resource.String.abc_action_bar_up_description);
        _bar.NavigationClick += (_, _) => GoBack();

        _paint = AddAction("paint.Title", Resource.Drawable.ic_brush);
        _settingsItem = AddAction("app.Settings", Resource.Drawable.ic_settings);
        _bar.MenuItemClick += (_, e) =>
        {
            if (e.Item == _paint)
            {
                OpenPart(PadPage.Paint);
            }
            else
            {
                ShowSettings(true);
            }
        };
    }

    private void CreateModel()
    {
        _pad = new PadView(this, Ui.Page, Ui.Accent) { ContentDescription = Loc.T("app.ControllerModel") };
        _modelNote = Ui.Note("app.BuildingTheModel");
        _modelNote.Gravity = GravityFlags.Center;
        _pad.Ready += error =>
        {
            if (error == null)
            {
                _modelNote.Visible(false);
            }
            else
            {
                _modelNote.Text = Loc.F("app.ModelIsUnavailable", error);
            }
        };
        _pad.Chosen += id => _client?.Choose(id);
        _pad.MottoChanged += ShowMotto;
        _motto = Ui.Text();
        _motto.Gravity = GravityFlags.Center;
        _motto.Alpha = 0;
        _stage = new FrameLayout(this);
        _stage.AddView(_pad);
        _stage.AddView(_modelNote);
        _stage.AddView(_motto, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom)
        {
            BottomMargin = Ui.Dp(12)
        });
    }

    // The caption shown while an Easter egg plays.
    private void ShowMotto(string text)
    {
        const int fadeMs = 300;
        if (text != "")
        {
            _motto.Text = Loc.T(text);
        }

        _motto.Animate()!.Alpha(text == "" ? 0 : 1).SetDuration(fadeMs);
    }

    private void CreateTabs()
    {
        _tabs = new BottomNavigationView(this)
        {
            LabelVisibilityMode = NavigationBarView.LabelVisibilityLabeled,
            // In landscape the library places the labels next to the icons and keeps them there after a rotation.
            ItemIconGravity = NavigationBarView.ItemIconGravityTop,
            ItemGravity = NavigationBarView.ItemGravityTopCenter,
        };
        _rail = new NavigationRailView(this) { MenuGravity = (int)GravityFlags.CenterVertical };
        foreach (var tabs in new[] { _tabs, _rail })
        {
            FillTabs(tabs);
            tabs.SetBackgroundColor(Color.Transparent);
            tabs.ItemTextAppearanceActive = Resource.Style.TabText;
            tabs.ItemTextAppearanceInactive = Resource.Style.TabText;
            tabs.SelectedItemId = Item(_tab);
            tabs.SetOnItemSelectedListener(this);
            tabs.SetOnItemReselectedListener(this);
        }
    }

    private void BuildLayout()
    {
        _place = new FrameLayout(this);
        _body = new LinearLayout(this);
        _body.AddView(_stage);
        _body.AddView(_place);

        const int fill = ViewGroup.LayoutParams.MatchParent, wrap = ViewGroup.LayoutParams.WrapContent;
        var middle = new LinearLayout(this) { Orientation = Orientation.Vertical };
        middle.AddView(_bar, new LinearLayout.LayoutParams(fill, wrap));
        middle.AddView(_body, new LinearLayout.LayoutParams(fill, 0, 1));
        middle.AddView(_tabs, new LinearLayout.LayoutParams(fill, wrap));

        _root = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        _root.SetBackgroundColor(Ui.Page);
        _root.AddView(_rail, new LinearLayout.LayoutParams(wrap, fill));
        _root.AddView(middle, new LinearLayout.LayoutParams(0, fill, 1));
        Arrange();
        SetContentView(_root);
    }

    // The app is drawn edge to edge, so apply the system bar insets here.
    private void DrawBehindBars()
    {
        WindowCompat.SetDecorFitsSystemWindows(Window!, false);
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            // No contrasting strip behind the navigation buttons.
            Window!.NavigationBarContrastEnforced = false;
        }

        var light = (Resources!.Configuration!.UiMode & UiMode.NightMask) != UiMode.NightYes;
        var bars = WindowCompat.GetInsetsController(Window!, _root)!;
        bars.AppearanceLightStatusBars = light;
        bars.AppearanceLightNavigationBars = light;
        ViewCompat.SetOnApplyWindowInsetsListener(_root, new Insets(i =>
        {
            // The tab bar handles the bottom inset, or the page if there is none.
            _root.SetPadding(i.Left, i.Top, i.Right, 0);
            _bottom = i.Bottom;
            Arrange();
        }));
    }

    private IMenuItem AddAction(string text, int icon)
    {
        var item = _bar.Menu!.Add(Loc.T(text))!;
        item.SetIcon(icon);
        item.SetIconTintList(ColorStateList.ValueOf(Ui.Muted));
        item.SetShowAsAction(ShowAsAction.Always);

        return item;
    }

    private sealed class Insets(Action<AndroidX.Core.Graphics.Insets> changed)
        : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat? OnApplyWindowInsets(View? v, WindowInsetsCompat? insets)
        {
            changed(insets!.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())!);
            return insets;
        }
    }

    private static int Item(Tab tab) => (int)tab + 1;

    private static void FillTabs(NavigationBarView tabs)
    {
        (string Text, int Icon)[] items =
        [
            ("android.Controller", Resource.Drawable.ic_pad), ("tray.Light", Resource.Drawable.ic_light),
            ("app.Emulation", Resource.Drawable.ic_games),
            ("app.Sound", Resource.Drawable.ic_sound), ("common.Touchpad", Resource.Drawable.ic_touchpad),
        ];
        tabs.Menu!.Clear();

        for (var i = 0; i < items.Length; i++)
        {
            tabs.Menu.Add(0, Item((Tab)i), i, Loc.T(items[i].Text))!.SetIcon(items[i].Icon);
        }
    }

    private bool IsReady => _client is { IsReady: true, Pad: not null };

    // The model gets most of the space on the first tab, and while no controller is connected.
    private bool IsPadItself => !_settings && (!IsReady || (_tab == Tab.Pad && _part == null));

    private bool IsWide => Resources!.Configuration is { } c && c.ScreenWidthDp > c.ScreenHeightDp;

    // Places the model above the page, or to its left on wide screens. On its own tab it fills the remaining space.
    private void Arrange()
    {
        var c = Resources!.Configuration!;
        var wide = IsWide;
        var own = IsPadItself;
        const int fill = ViewGroup.LayoutParams.MatchParent, wrap = ViewGroup.LayoutParams.WrapContent;
        const int smallHeightDp = 700;
        var shown = _stage.Visibility == ViewStates.Visible;
        var hasTabs = _client != null && !_settings;

        _tabs.Visible(hasTabs && !wide);
        _rail.Visible(hasTabs && wide);
        _body.Orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
        _stage.LayoutParameters = wide ? new LinearLayout.LayoutParams(0, fill, own ? 1.4f : 1)
            : own ? new LinearLayout.LayoutParams(fill, 0, 1) : new LinearLayout.LayoutParams(
                fill, Ui.Dp(Math.Min(c.ScreenWidthDp * 0.55, c.ScreenHeightDp * 0.30)));
        // On small phones model and rows get half of the height each, otherwise there is no room for the model.
        _place.LayoutParameters = wide ? new LinearLayout.LayoutParams(0, fill, 1)
            : own && shown && c.ScreenHeightDp >= smallHeightDp ? new LinearLayout.LayoutParams(fill, wrap)
            : new LinearLayout.LayoutParams(fill, 0, 1);
        _scroll?.SetPadding(
            Ui.Dp(16), Ui.Dp(8), Ui.Dp(16), Ui.Dp(16) + (_tabs.Visibility == ViewStates.Visible ? 0 : _bottom));
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        // The density may be another one.
        Ui.Context = this;
        Arrange();
    }

    protected override void OnStart()
    {
        base.OnStart();
        _visible = true;
        _link.EnterForeground();
        OpenLink();
        PhoneUpdates.CheckIfDue();
        Choreographer.Instance!.PostFrameCallback(this);
    }

    private void OnUpdate(Version version) => RunOnUiThread(() =>
    {
        if (_visible)
        {
            PhoneUpdates.ConfirmUpdate(version);
        }
    });

    protected override void OnResume()
    {
        base.OnResume();
        WatchService.Stop(this);
        _pad.OnResume();

        PhoneUpdates.ContinueInstall();

        // The user may return from the system settings after allowing notifications.
        if (SettingsPage.ApplyPendingSetting())
        {
            ShowPage();
        }
    }

    protected override void OnPause()
    {
        WatchService.Start(this);
        _pad.OnPause();
        base.OnPause();
    }

    protected override void OnStop()
    {
        _visible = false;
        ClosePage();
        _client = null;

        if (Store.Settings.Tells && SettingsPage.MayTell && _link.State == LinkState.Connected)
        {
            _link.EnterBackground();
        }
        else
        {
            // The PC does not depend on the phone.
            _link.Stop();
        }

        base.OnStop();
    }

    protected override void OnDestroy()
    {
        SettingsPage.LanguageChanged -= OnLanguage;
        PhoneUpdates.Updates.Found -= OnUpdate;
        _link.Changed -= OnLink;
        base.OnDestroy();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutInt("tab", (int)_tab);
        base.OnSaveInstanceState(outState);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode is not (PcLink.PermissionRequest
            or ConnectPage.CameraRequest
            or SettingsPage.NotificationRequest))
        {
            return;
        }

        if (grantResults is [Permission.Granted, ..])
        {
            if (requestCode == ConnectPage.CameraRequest)
            {
                ConnectPage.Scan(_link);
            }
            else if (requestCode == SettingsPage.NotificationRequest)
            {
                SettingsPage.ApplyPendingSetting();
                ShowPage();
            }
            else
            {
                _link.Start();
                OpenLink();
            }

            return;
        }

        if (requestCode == SettingsPage.NotificationRequest)
        {
            // Resets the toggle.
            ShowPage();
        }

        // Permanently denied: Android shows no more prompts, so open the system settings.
        if (permissions.Length > 0 && !ShouldShowRequestPermissionRationale(permissions[0]) && _refused++ > 0)
        {
            StartActivity(new Android.Content.Intent(
                Android.Provider.Settings.ActionApplicationDetailsSettings,
                Android.Net.Uri.Parse("package:" + PackageName)));
        }
    }

    private int _refused;

    private void OnLink()
    {
        if (_client != _link.Client)
        {
            ClosePage();
            _client = _link.Client;
            _pad.Client = _client;
            _pad.Recenter();
        }

        ShowPage();
    }

    private void OnLanguage()
    {
        FillTabs(_tabs);
        FillTabs(_rail);
        SelectTab(_tab);
        _paint.SetTitle(Loc.T("paint.Title"));
        _settingsItem.SetTitle(Loc.T("app.Settings"));
        ShowPage();
    }

    private void SelectTab(Tab tab)
    {
        _tabs.SelectedItemId = Item(tab);
        _rail.SelectedItemId = Item(tab);
    }

    public bool OnNavigationItemSelected(IMenuItem item)
    {
        var tab = (Tab)(item.ItemId - Item(0));
        if (tab == _tab) return true;

        _tab = tab;
        _part = null;
        // Updates the other bar too.
        SelectTab(tab);
        ShowPage();

        return true;
    }

    /// <summary>Tapping the open tab again returns to its start.</summary>
    public void OnNavigationItemReselected(IMenuItem item)
    {
        if (_part != null)
        {
            GoBack();
        }
        else
        {
            _scroll?.SmoothScrollTo(0, 0);
        }
    }

    private void ShowSettings(bool on)
    {
        _settings = on;
        ShowPage();
    }

    private void OpenPart(string part)
    {
        _part = part;
        ShowPage();
    }

    private void OpenPaint()
    {
        _settings = false;
        _tab = Tab.Pad;
        SelectTab(_tab);
        OpenPart(PadPage.Paint);
    }

    private void GoBack()
    {
        if (_settings)
        {
            _settings = false;
        }
        else
        {
            _part = null;
        }

        ShowPage();
    }

    private void ClosePage()
    {
        _page?.Close();
        _page = null;
    }

    private void ShowPage()
    {
        ClosePage();
        var ready = IsReady;
        View content;
        string what;

        if (_settings)
        {
            content = SettingsPage.Build(_link, OpenPaint);
            what = "settings";
        }
        else if (_client == null)
        {
            content = ConnectPage.Build(_link);
            what = $"{_link.State}";
        }
        else if (ready)
        {
            _page = CreatePage(_client);
            content = _page.Build();
            what = $"{_client.Pad!.Id} {_part}";
        }
        else if (_client.Pads.Count == 0 && _client.KnowsPads)
        {
            content = ConnectPage.Message("android.NoControllerOnThePc", Loc.T("android.ItAppearsHere"));
            what = "none";
        }
        else
        {
            content = ConnectPage.Message("android.GettingTheSettings", "");
            what = "wait";
        }

        var inside = _settings || (ready && _part != null);
        _back.Enabled = inside;
        _bar.NavigationIcon = inside ? GetDrawable(Resource.Drawable.ic_back) : null;
        _settingsItem.SetVisible(!_settings);
        _paint.SetVisible(ready && !inside && _tab == Tab.Pad);

        var wasShown = _stage.Visibility == ViewStates.Visible;

        var paints = (_tab, _part) == (Tab.Pad, PadPage.Paint);
        _stage.Visible(!_settings
            && (IsPadItself || paints || _tab == Tab.Light || (_tab, _part) == (Tab.Pad, PadPage.Tester)));
        _pad.ShowsAll = IsPadItself;
        _pad.IsExact = ready && (_tab, _part) == (Tab.Pad, PadPage.Tester);
        _pad.IsPainted = ready && paints;
        _pad.IsBusy = !ready && _link.State is not (LinkState.NeedsPermission or LinkState.Refused);

        if (!wasShown)
        {
            _pad.RestartEntrance();
        }

        if (_page != null)
        {
            _page.Open();
        }
        else
        {
            _client?.SetWatching(false);
        }

        ShowTitle();
        Replace(content, (what, inside ? 1 : 0, _tab));
        Arrange();

        if (ready && _visible)
        {
            SettingsPage.OfferNotifications(ShowPage);
        }
    }

    private Page CreatePage(RemoteClient client) => (_tab, _part) switch
    {
        (Tab.Light, _) => new LightPage(client),
        (Tab.Games, _) => new GamesPage(client, _part, OpenPart),
        (Tab.Sound, _) => new SoundPage(client),
        (Tab.Touchpad, _) => new TouchpadPage(client),
        (_, PadPage.Health) => new HealthPage(client),
        (_, PadPage.Profiles) => new ProfilesPage(client),
        (_, PadPage.Tester) => new TesterPage(client),
        (_, PadPage.Calibration) => new CalibrationPage(client, SelectTab),
        (_, PadPage.Shortcuts) => new ShortcutsPage(client),
        (_, PadPage.Overlay) => new OverlayPage(client),
        (_, PadPage.Paint) => new PaintPage(client),
        _ => new PadPage(client, OpenPart),
    };

    // Going deeper slides in from the right, going back from the left, and switching tabs fades. A refresh is not
    // animated.
    private void Replace(View content, (string What, int Depth, Tab Tab) shown)
    {
        var before = _shown;
        var isSame = before == shown;
        var at = isSame ? _scroll?.ScrollY ?? 0 : 0;
        _shown = shown;

        if (before is { } b && !isSame && _visible)
        {
            TransitionManager.BeginDelayedTransition(_place, b.Depth != shown.Depth
                ? new MaterialSharedAxis(MaterialSharedAxis.X, shown.Depth > b.Depth)
                : new MaterialFadeThrough());
        }

        _place.RemoveAllViews();
        _scroll = new ScrollView(this) { FillViewport = true };
        _scroll.SetClipToPadding(false);
        _scroll.AddView(content);
        _place.AddView(_scroll);

        if (at > 0)
        {
            var scroll = _scroll;
            scroll.Post(() => scroll.ScrollTo(0, at));
        }
    }

    // Longer titles use a smaller font.
    private const int LongTitle = 26;

    private void ShowTitle()
    {
        var inside = _settings ? "app.Settings"
            : _page != null ? _part
            : null;
        var title = inside != null ? Loc.T(inside) : _client?.Pad?.Name ?? "Dualsmith";
        _bar.Title = title;
        _bar.SetTitleTextAppearance(this, Ui.Themed(title.Length > LongTitle
            ? Resource.Attribute.textAppearanceTitleMediumEmphasized
            : Resource.Attribute.textAppearanceTitleLargeEmphasized));
        _bar.Subtitle = inside != null || _client == null ? null : _client.Pc.Name;
    }

    public void DoFrame(long frameTimeNanos)
    {
        if (!_visible) return;

        Choreographer.Instance!.PostFrameCallback(this);
        // Same clock as Stopwatch on Android, but aligned to frames.
        var now = frameTimeNanos / 1e9;

        if (_client is not { } client)
        {
            FollowPad(null, now);
            return;
        }

        var wasReady = client.IsReady;
        var news = client.Update();
        if (news != RemoteClient.News.None && !_settings)
        {
            if (news.HasFlag(RemoteClient.News.Pad))
            {
                _pad.Recenter();
            }

            if (news.HasFlag(RemoteClient.News.Pad)
                || wasReady != client.IsReady
                || (_page == null && news.HasFlag(RemoteClient.News.Pads))
                || (_page is PadPage && news.HasFlag(RemoteClient.News.Pads)))
            {
                ShowPage();
            }
            else
            {
                if (news.HasFlag(RemoteClient.News.Settings))
                {
                    _page?.Refresh();
                }

                if ((news & (RemoteClient.News.State | RemoteClient.News.Topic)) != 0)
                {
                    _page?.StateChanged();
                }

                if (news.HasFlag(RemoteClient.News.Pads))
                {
                    ShowTitle();
                }
            }
        }

        var live = client.LiveAt(now);
        FollowPad(live, now);

        if (client.IsReady && live != null)
        {
            _page?.Frame(live.Input);
        }
    }

    private void FollowPad(LiveState? live, double now)
    {
        if (_stage.Visibility == ViewStates.Visible)
        {
            _pad.Follow(live, now);
        }
    }
}
