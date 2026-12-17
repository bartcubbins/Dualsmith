// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;

// Renders the controller with the renderer of the app:
//   PadPictures <Assets/Pad folder>   static pictures for simple mode and notifications, one per predefined skin,
//                                     their shadow and the map of the parts for the mouse
//   PadPictures --shadow <file>       only the shadow
//   PadPictures --store <file>        the black one without the PlayStation logo, for design/store
using var renderer = new PadRenderer(new PadModel());
switch (args)
{
    case ["--shadow", var file]:
        PadShadow.Save(renderer, file);
        break;
    case ["--store", var file]:
        StorePicture.Save(renderer, file);
        break;
    case [var folder]:
        foreach (var skin in PadStills.Shipped.Select(PadSkin.Find))
        {
            new StillPicture(renderer, skin).Save(
                Path.Combine(folder, $"{skin.Id}.png"), Path.Combine(folder, $"notice-{skin.Id}.png"));
        }

        PadShadow.Save(renderer, Path.Combine(folder, "shadow.png"));
        ZoneMap.Save(renderer, Path.Combine(folder, "zones.bin"));
        break;
    default:
        Console.WriteLine("Usage: PadPictures <folder> | --shadow <file> | --store <file>");
        break;
}
