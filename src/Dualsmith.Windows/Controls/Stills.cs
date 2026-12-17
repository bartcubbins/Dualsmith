// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Static pictures of the controller in custom colours.</summary>
internal static class Stills
{
    public static void Start(DispatcherQueue queue) => new StillRenderer(
        work => queue.Post(work),
        async (skin, picture, notice) =>
        {
            StillPicture? drawn = null;
            await Pad3DView.RunWithRenderer(queue, renderer => drawn = new StillPicture(renderer, skin));
            await Task.Run(() => drawn!.Save(picture, notice));
        }).Start();

    /// <summary>Shows the picture of a skin and updates it when a better one is available.</summary>
    /// <returns>Action to call when the skin has changed.</returns>
    public static Action Follow(this Image image, Func<PadSkin> skin, int width)
    {
        var shown = "";

        void Show()
        {
            var file = PadStills.Find(skin());
            if (file == shown) return;

            shown = file;
            image.Source = MainWindow.Picture(file, width);
        }

        void OnChanged() => image.DispatcherQueue.Post(Show);

        image.Loaded += (_, _) =>
        {
            PadStills.Changed -= OnChanged;
            PadStills.Changed += OnChanged;
            Show();
        };
        image.Unloaded += (_, _) => PadStills.Changed -= OnChanged;
        Show();

        return Show;
    }
}
