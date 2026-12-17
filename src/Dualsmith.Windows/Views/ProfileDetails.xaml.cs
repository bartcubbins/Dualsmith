// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Contents of a profile: icon, name, games and groups of settings.</summary>
public sealed partial class ProfileDetails : UserControl
{
    private readonly GamesPage _page;
    private readonly GamesViewModel _vm;

    private GameRow Game { get; }
    private bool IsOff => !Game.IsOn;
    private string TurnText => Loc.T(Game.IsOn ? "games.TurnOff" : "games.TurnOn");

    public ProfileDetails(GamesPage page, GamesViewModel vm, GameRow game)
    {
        _page = page;
        _vm = vm;
        Game = game;
        InitializeComponent();
        NewName.Text = game.Name.Value;
        Turn.Visibility = VisibleIf.Not(game is { IsUsual: true, IsOn: true });
        NoneYet.Visibility = game.IsUsual && !vm.HasGames ? Visibility.Visible : Visibility.Collapsed;
        OnlyByHand.Visibility = VisibleIf.Not(game.Programs.Count > 0);
        PartsTitle.Text = Loc.T(game.IsUsual ? "games.WhatIsInUsual" : "games.WhatIsInIt");
        PartsNote.Text = Loc.T(game.IsOn ? "games.ClickToChange" : "games.ClickSetsItUp");

        var template = (DataTemplate)Resources["Program"];
        foreach (var program in game.Programs)
        {
            Programs.Children.Insert(Programs.Children.Count - 1, Repeater.CreateElement(template, program));
        }

        AddProgram.Flyout = page.Programs((_, program) => vm.AddProgram(game.Id, program), withEmpty: false);
        ShowSigns();
    }

    // x:Bind functions cannot take the item itself as a parameter.
    private void SetButtonName(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var name = Loc.F("games.Forget", (string)button.DataContext);
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }

    private void Rename(object sender, RoutedEventArgs e)
    {
        var name = NewName.Text.Trim();
        if (name == "")
        {
            NewName.Text = Game.Name.Value;
        }
        else if (name != Game.Name.Value)
        {
            Game.Name.Value = name;
        }
    }

    private async void TurnOnOrOff(object sender, RoutedEventArgs e) => await _vm.Choose(Game.IsOn ? "" : Game.Id);

    private void DuplicateProfile(object sender, RoutedEventArgs e) => _page.Duplicate(Game);

    private void Save(object sender, RoutedEventArgs e) => _page.Export(Game);

    private async void Remove(object sender, RoutedEventArgs e)
    {
        if (!await this.Confirm(Loc.F("games.RemoveQuestion", Game.Name.Value), "games.RemoveText", "games.Remove"))
        {
            return;
        }

        GameIcon.Delete(Game.Icon.Value);
        await _vm.Remove(Game.Id);
    }

    private void RemoveProgram(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is string program)
        {
            _vm.RemoveProgram(Game.Id, program);
        }
    }

    private void OpenPart(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GamePart part)
        {
            _page.Open(Game, part);
        }
    }

    private void ShowSigns()
    {
        for (var i = 0; i < GamesViewModel.Signs.Length; i++)
        {
            var sign = GamesViewModel.Signs[i];
            var one = new Button
            {
                Content = Ui.Icon(GamesViewModel.GetSign(sign)!, 20),
                Width = 44,
                Height = 44,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = Ui.ButtonStyle(Game.Icon.Value == sign),
            };
            AutomationProperties.SetName(one, Loc.F("games.Sign", i + 1));
            one.Click += (_, _) => Choose(sign);
            Signs.Children.Add(one);
        }
    }

    private void Choose(string icon)
    {
        Icons.Hide();
        var before = Game.Icon.Value;
        Game.Icon.Value = icon;

        if (before != icon)
        {
            GameIcon.Delete(before);
        }
    }

    private void ChooseUsualIcon(object sender, RoutedEventArgs e) => Choose("");

    private async void ChoosePicture(object sender, RoutedEventArgs e)
    {
        if (await DataFile.PickPicture() is not { } path) return;

        if (await Task.Run(() => GameIcon.ImportIcon(path)) is { } icon)
        {
            Choose(icon);
        }
        else
        {
            BadPicture.Visibility = Visibility.Visible;
        }
    }
}
