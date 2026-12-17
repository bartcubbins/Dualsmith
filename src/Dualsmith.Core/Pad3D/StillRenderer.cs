// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;

namespace Dualsmith.Pad3D;

/// <summary>Renders missing static pictures one at a time.</summary>
/// <param name="post">Runs an action on the UI thread. This class is only used there.</param>
/// <param name="draw">Renders a skin and saves the large picture and the one for notifications.</param>
public sealed class StillRenderer(Action<Action> post, Func<PadSkin, string, string, Task> draw)
{
    // The colour changes constantly while it is being picked, so wait until it settles.
    private const int CalmMs = 500;

    // By skin id, only the latest version of a custom skin.
    private readonly Dictionary<string, PadSkin> _wanted = [];
    // Do not retry, for example without a graphics card.
    private readonly HashSet<string> _failed = [];
    private int _asked;
    private bool _isBusy;
    private string _drawing = "";

    public void Start() => PadStills.Painter = skin => post(() => Request(skin));

    private async void Request(PadSkin skin)
    {
        // Requested repeatedly until the picture is available.
        var name = PadStills.GetName(skin);
        if (_failed.Contains(name) || _drawing == name || _wanted.GetValueOrDefault(skin.Id) == skin)
        {
            return;
        }

        _wanted[skin.Id] = skin;
        var asked = ++_asked;
        await Task.Delay(CalmMs);

        if (asked == _asked && !_isBusy)
        {
            await DrawAll();
        }
    }

    private async Task DrawAll()
    {
        _isBusy = true;
        while (_wanted.Count > 0)
        {
            var skin = _wanted.Values.First();
            _wanted.Remove(skin.Id);
            _drawing = PadStills.GetName(skin);

            try
            {
                var (picture, notice) = PadStills.FilesFor(skin);
                await draw(skin, picture, notice);
                PadStills.Request(skin);
            }
            catch (Exception ex)
            {
                _failed.Add(_drawing);
                ErrorLog.Once("Picture of a color", ex);
            }
        }

        _drawing = "";
        _isBusy = false;
    }
}
