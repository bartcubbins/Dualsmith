// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>
/// Game profiles: a list on the left and the contents of the selected one on the right. Clicking a group of settings
/// opens its page for editing this profile.
/// </summary>
public sealed partial class GamesPage : DevicePage
{
    private string[] _ids = [];
    private bool _filling;

    private GamesViewModel Vm { get; }

    /// <param name="profile">Id of the profile to select, null for the active one.</param>
    internal GamesPage(PageFrame frame, DeviceContext ctx, string? profile) : base(frame, ctx)
    {
        Vm = ctx.CreateGames(AppServices.Settings.Save);
        if (Vm.All.Any(g => g.Id == profile))
        {
            Vm.Selected = profile!;
        }

        InitializeComponent();
        Vm.PropertyChanged += OnChanged;
        Fill();
        Add.Flyout = Programs((name, program) => Vm.Add(name, program), withEmpty: true);

        SizeChanged += OnResized;
        Loaded += (_, _) =>
        {
            if (Frame.Content is ScrollViewer view)
            {
                view.SizeChanged += OnResized;
            }

            FitList();
            DispatcherQueue.Post(() => Profiles.ScrollIntoView(Profiles.SelectedItem));
        };
    }

    private void OnResized(object sender, SizeChangedEventArgs e) => FitList();

    // A long list scrolls on its own, so that the profile details and the button stay visible.
    private void FitList()
    {
        // Space below the list: button, card padding and page margin.
        const double min = 240, below = 53;
        if (Frame.Content is not ScrollViewer view) return;

        var top = Profiles.TransformToVisual(view).TransformPoint(default).Y + view.VerticalOffset;
        Profiles.MaxHeight = Math.Max(min, view.ActualHeight - top - Add.ActualHeight - below);
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Frame.Page != this || Vm.IsSwitching) return;

        if (e.PropertyName == nameof(Vm.Selected))
        {
            ShowDetails();
        }
        else
        {
            Fill();
        }
    }

    private void Fill()
    {
        var games = Vm.All;
        _filling = true;
        _ids = [.. games.Select(g => g.Id)];
        Profiles.Items.Clear();

        foreach (var game in games)
        {
            Profiles.Items.Add(new ProfileItem(game));
        }

        Profiles.SelectedIndex = Math.Max(0, Array.IndexOf(_ids, Vm.Selected));
        _filling = false;
        Profiles.ScrollIntoView(Profiles.SelectedItem);
        ShowDetails();
    }

    private void Choose(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && Profiles.SelectedIndex >= 0)
        {
            Vm.Selected = _ids[Profiles.SelectedIndex];
        }
    }

    private void ShowDetails()
    {
        // Shares the rows with the list, so that a new name appears there too.
        var shown = Profiles.Items.Cast<ProfileItem>().Select(i => i.Game).ToList();
        Details.Child = new ProfileDetails(this, Vm, shown.Find(g => g.Id == Vm.Selected) ?? shown[0]);
    }

    /// <summary>Opens the page for editing a part of the profile. Does not activate the profile.</summary>
    internal void Open(GameRow game, GamePart part)
    {
        if (!IsDemo)
        {
            EmulationPage.OpenNext(part.Title);
        }

        Frame.Go(part.Page, game.Id);
    }

    internal async void Export(GameRow game)
    {
        try
        {
            var name = string.Concat(game.Name.Value.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
            if (await DataFile.PickSavePath(name == "" ? "Profile" : name, "games.ProfileFile") is not { } path)
            {
                return;
            }

            Vm.Export(game.Id, path, AppServices.Icons);
            Told.ShowMessage(InfoBarSeverity.Success, Loc.T("calibration.TheFileIsSaved") + " " + path);
        }
        catch (Exception ex)
        {
            Told.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    internal void Duplicate(GameRow game)
    {
        try
        {
            Vm.Duplicate(game.Id, AppServices.Icons);
            if (game.Programs.Count > 0)
            {
                Told.ShowMessage(InfoBarSeverity.Success, Loc.T("games.IsCopied"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Told.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    private async void Import()
    {
        try
        {
            if (await DataFile.PickFileToOpen() is not { } path) return;

            var taken = Vm.Import(path, AppServices.Icons);
            Told.ShowMessage(
                InfoBarSeverity.Success,
                Loc.T("games.IsAdded")
                    + (taken.Length == 0 ? "" : " " + Loc.F("games.AreTaken", string.Join(", ", taken))));
        }
        catch (Exception ex)
        {
            Told.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    /// <summary>Menu with running programs and an option to choose a file.</summary>
    internal MenuFlyout Programs(Action<string, string> choose, bool withEmpty)
    {
        var menu = new MenuFlyout();
        if (IsDemo)
        {
            // Do not show the user's real programs in a guide.
            foreach (var (program, title) in new[]
            {
                ("Browser.exe", "Browser"),
                (GuideTopic.Game + ".exe", GuideTopic.Game),
                ("Player.exe", "Player")
            })
            {
                Item($"{title} ({program})", "\uE7FC", () => choose(title, program));
            }

            if (withEmpty)
            {
                Item(Loc.T("games.WithoutAProgram"), "\uE70F", () => choose("", ""));
            }

            return menu;
        }

        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();

            async void Choose(string name, string path)
            {
                await Task.Run(() => GameIcon.SaveIcon(path));
                choose(name, Path.GetFileName(path));
            }

            foreach (var (program, title, file) in AppPlatform.Current.Programs.Open().Take(20))
            {
                var shown = title.Length > 50 ? title[..50] + "..." : title;
                Item($"{shown} ({program})", "\uE7FC", () => Choose(title, file));
            }

            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
            }

            Item(Loc.T("games.ChooseTheFile"), "\uE8E5", async () =>
            {
                if (await DataFile.PickProgram() is { } path)
                {
                    Choose(Path.GetFileNameWithoutExtension(path), path);
                }
            });
            if (!withEmpty) return;

            Item(Loc.T("games.WithoutAProgram"), "\uE70F", () => choose("", ""));
            Item(Loc.T("games.FromFile"), "\uE8B7", Import);
        };
        return menu;

        void Item(string text, string glyph, Action click) =>
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = text,
                Icon = Ui.Icon(glyph),
                Command = new RelayCommand(click)
            });
    }

    /// <summary>A list keeps its selected item alive, and through it the view model and the entire page.</summary>
    protected internal override void OnLeave()
    {
        _filling = true;
        Profiles.SelectedIndex = -1;
    }

    protected internal override void OnFrame(InputState s) => Vm.Update();
}
