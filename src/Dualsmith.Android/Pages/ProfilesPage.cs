// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Google.Android.Material.RadioButton;

namespace Dualsmith.Droid;

/// <summary>Profiles of the controller. Tapping one activates it, other actions are in its menu.</summary>
internal sealed class ProfilesPage(RemoteClient client) : Page(client)
{
    private const int LongestName = 40;

    private readonly FrameLayout _place = new(Ui.Context);
    private (RemoteGame[] Games, string On)? _shown;

    protected override bool IsLive => false;

    public override View Build()
    {
        StateChanged();
        return Ui.Groups(
            Ui.Stack(
                _place,
                Ui.Button(
                    "games.Add",
                    () => PromptName("games.Add", "", name => Edit(ProfileChange.Add, "", name)),
                    true,
                    Resource.Drawable.ic_add)),
            Ui.Stack(8, Ui.GroupNote("android.YouChangeTheProfileThatIsOn"), Ui.GroupNote("games.WhatItDoes"),
                Ui.GroupNote("games.WhatIsShared"), Ui.GroupNote("android.GamesAreChosenOnThePc")));
    }

    public override void Refresh() => StateChanged();

    public override void StateChanged()
    {
        RemoteGame[] games = [.. Client.Games];
        if (_shown is { } s && s.On == Client.State.Game && s.Games.SequenceEqual(games)) return;

        _shown = (games, Client.State.Game);
        _place.RemoveAllViews();
        _place.AddView(new Segments([Row(new RemoteGame("", Loc.T("games.Usual"))), .. games.Select(Row)]));
    }

    private Segment Row(RemoteGame game)
    {
        var isUsual = game.Id == "";
        var isOn = game.Id == Client.State.Game;
        var state = isUsual ? isOn ? "games.UsualIsOn" : "games.UsualWhen"
            : game.Programs != "" ? game.Programs
            : "games.ByHand";
        var name = Ui.Text(game.Name);
        var note = Ui.Note(state);

        var more = Ui.Icon(Resource.Drawable.ic_more, isOn ? Ui.OnChosen : Ui.Muted, 44);
        more.SetPadding(Ui.Dp(10), Ui.Dp(10), Ui.Dp(10), Ui.Dp(10));
        more.ContentDescription = $"{Loc.T("android.More")}: {game.Name}";
        more.Background = Ui.Touchable(false);
        more.Click += (_, _) => Menu(more, game);

        var radio = new MaterialRadioButton(Ui.Context) { Clickable = false };
        var row = new Segment(Ui.Line(radio, Ui.Stack(2, name, note), more), () => Client.SwitchGame(game.Id));
        Ui.Mark(row, radio, name, note, isOn);

        return row;
    }

    private void Menu(View at, RemoteGame game)
    {
        var menu = new AndroidX.AppCompat.Widget.PopupMenu(Ui.Context, at);
        var actions = new List<(string Name, Action Run)>
        {
            ("games.MakeACopy", () => Edit(ProfileChange.Copy, game.Id))
        };

        // The default profile cannot be renamed or deleted.
        if (game.Id != "")
        {
            actions.Insert(0, ("android.Rename", () =>
                PromptName("android.Rename", game.Name, name => Edit(ProfileChange.Rename, game.Id, name))));
            actions.Add(("games.Remove", () => Ui.Confirm(
                Loc.F("games.RemoveQuestion", game.Name),
                "games.RemoveText",
                "games.Remove",
                () => Edit(ProfileChange.Remove, game.Id))));
        }

        for (var i = 0; i < actions.Count; i++)
        {
            menu.Menu!.Add(0, i, i, Loc.T(actions[i].Name));
        }

        menu.MenuItemClick += (_, e) => actions[e.Item!.ItemId].Run();
        menu.Show();
    }

    private void Edit(ProfileChange change, string id, string name = "") =>
        Client.Send(new FromPhone { Profiles = new ProfileEdit(change, id, name) });

    // Now: the current name. Empty for a new profile, which the PC names if the user leaves the field empty.
    private static void PromptName(string title, string now, Action<string> named) =>
        Ui.PromptText(title, "games.Name", now, LongestName, named);
}
