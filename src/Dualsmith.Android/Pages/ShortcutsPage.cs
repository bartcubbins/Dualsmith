// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Button shortcuts in combination with PS.</summary>
internal sealed class ShortcutsPage(RemoteClient client) : Page(client)
{
    private ShortcutsViewModel _vm = null!;

    protected override bool IsLive => false;

    public override View Build()
    {
        var vm = _vm = new ShortcutsViewModel(Profile.Shortcuts, Edited(nameof(Profile.Shortcuts)));
        var rows = Ui.Stack(new Segments([.. vm.Rows.Select(Row)]), Ui.Button("shortcuts.Restore", vm.Restore));

        return Ui.Groups(
            new Segments(Ui.Toggle("shortcuts.TurnOn", vm.Enabled, "shortcuts.HowTheyWork")),
            Ui.ShowWhen(vm.Enabled, () => vm.Enabled.Value, rows),
            Ui.Stack(8, Ui.GroupNote("shortcuts.GamesAndShortcuts"), Ui.GroupNote("shortcuts.GameBarNote")));
    }

    private static Segment Row(ShortcutRow shortcut)
    {
        var actions = ShortcutsViewModel.Actions;

        void Choose() => Ui.Choose(
            shortcut.Title,
            [.. actions.Select(a => Loc.T(a.Item2))],
            Array.FindIndex(actions, a => a.Item1 == shortcut.Action.Value),
            i =>
            {
                shortcut.Action.Value = actions[i].Item1;
                if (shortcut.Action.Value == PadAction.Key)
                {
                    KeySheet.Open(shortcut.Title, shortcut.Key);
                }
            });

        var row = Ui.Row(0, shortcut.Title, out var shown, Resource.Drawable.ic_open, Choose);

        void Show() => shown.Show(shortcut.Action.Value == PadAction.Key
            ? KeyNames.GetName(shortcut.Key.Value)
            : Loc.T(actions.First(a => a.Item1 == shortcut.Action.Value).Item2));

        Ui.Bind(shortcut.Action, Show);
        Ui.Bind(shortcut.Key, Show);
        return row;
    }

    public override void Refresh() => _vm.Refresh();
}
