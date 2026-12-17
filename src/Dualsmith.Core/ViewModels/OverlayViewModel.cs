// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.ViewModels;

/// <summary>Settings of the OBS overlay.</summary>
public sealed class OverlayViewModel : ObservableObject, IDisposable
{
    private readonly IOverlayServer _server;
    private readonly OverlaySettings _settings;
    private readonly Func<IReadOnlyList<PadSkin>> _own;
    private readonly Action<Action> _post;
    private bool _closed;

    public Setting<bool> IsOn { get; }

    /// <summary>The address in OBS has to be updated after changing this.</summary>
    public Setting<int> Port { get; }
    public Setting<OverlayTurn> Turn { get; }
    public Setting<bool> Glow { get; }
    public Setting<bool> Lights { get; }

    /// <summary>Id of the theme, see <see cref="OverlayTheme"/>.</summary>
    public Setting<string> Theme { get; }

    /// <summary>Custom skins first, then the built-in ones.</summary>
    public IEnumerable<PadSkin> Themes => [.. _own(), .. OverlayTheme.All];
    public Setting<OverlayHighlight> Highlight { get; }
    public Setting<Rgb> HighlightColor { get; }

    public static readonly (OverlayHighlight, string)[] Highlights =
        [
            (OverlayHighlight.Usual, "overlay.HighlightUsual"),
            (OverlayHighlight.Lightbar, "overlay.HighlightLightbar"),
            (OverlayHighlight.Own, "overlay.HighlightOwn")
        ];

    public static readonly (OverlayTurn, string)[] Turns =
    [
        (OverlayTurn.Still, "overlay.MovementNone"), (OverlayTurn.Gentle, "overlay.MovementGentle"),
        (OverlayTurn.Full, "overlay.MovementFull"),
    ];

    public string Address => _server.Address;

    /// <summary>Error message, empty if there is none.</summary>
    public string Problem { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>Whether OBS or a browser is currently showing the page.</summary>
    public string Viewers { get; private set => SetProperty(ref field, value); } = "";

    /// <param name="own">Custom skins.</param>
    /// <param name="post">Runs an action on the UI thread. The server raises events on background threads.</param>
    public OverlayViewModel(
        IOverlayServer server, OverlaySettings settings, Func<IReadOnlyList<PadSkin>> own, Action save,
        Action<Action> post)
    {
        _server = server;
        _settings = settings;
        _own = own;
        _post = post;
        IsOn = new(() => settings.Enabled, v =>
        {
            settings.Enabled = v;
            if (v)
            {
                server.Start();
            }
            else
            {
                server.Stop();
            }
        }, () =>
        {
            save();
            Show();
        });
        Port = new(() => settings.Port, v =>
        {
            settings.Port = v;
            if (settings.Enabled)
            {
                server.Stop();
                server.Start();
            }
        }, () =>
        {
            save();
            Show();
        });
        Turn = new(() => settings.Turn, v => settings.Turn = v, save);
        Glow = new(() => settings.Glow, v => settings.Glow = v, save);
        Lights = new(() => settings.Lights, v => settings.Lights = v, save);
        Theme = new(
            () => OverlayTheme.Find(settings.Theme, own())?.Id ?? OverlayTheme.AsInTheApp,
            v => settings.Theme = v,
            save);
        Highlight = new(() => settings.Highlight, v => settings.Highlight = v, save);
        HighlightColor = new(
            () => Rgb.From(settings.HighlightColor), v => settings.HighlightColor = v.Number, save);
        server.Changed += OnChanged;
        Show();
    }

    private void OnChanged() => _post(() =>
    {
        if (_closed) return;

        // The page may be open on the phone and the PC at the same time.
        IsOn.Refresh();
        Turn.Refresh();
        Glow.Refresh();
        Lights.Refresh();
        Theme.Refresh();
        Highlight.Refresh();
        HighlightColor.Refresh();
        Show();
    });

    private void Show()
    {
        OnPropertyChanged(nameof(Address));
        Viewers = _server.Viewers is > 0 and var n ? Loc.F("overlay.IsShown", n) : Loc.T("overlay.IsNotShown");
        Problem = !_settings.Enabled ? "" : _server.State switch
        {
            RemoteServerState.PortIsTaken => Loc.F("overlay.PortIsTaken", _settings.Port),
            RemoteServerState.Failed => Loc.F("overlay.CouldNotStart", _server.Error),
            _ => "",
        };
    }

    public void Dispose()
    {
        _closed = true;
        _server.Changed -= OnChanged;
    }
}
