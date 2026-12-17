# Icons of the app

All of them are our own drawings, on a grid of 20 x 20. A file is named after its code in the font and what it shows: `E7FC-gamepad.svg` is the sign `\uE7FC`. White is cut out.

They become one font, `src/Dualsmith.Windows/Assets/Icons.ttf`. After a change, from the root of the repository:

    dotnet run --project tools/IconFontBuilder

The codes are those Windows uses for the same meaning, so a sign that is missing here would come from the font of Windows. A test makes sure that none is missing.

The signs that stand in texts have their usual codes in Unicode: arrows (`2190`-`2193`), the buttons of the controller in their circles (`25A2`, `25B3`, `25CB`, `2715`), a lamp that is on or off (`25CF`, `25EF`) and a warning (`26A0`). Most of them are narrower than 20, and the bottom of the picture is the line the letters stand on. A test looks for signs in the texts that are missing here.

The sign of an info bar is two signs, one on the other: a full circle (`F136`) and the mark on it (`F13C`-`F13F`).

The icons of the menu are in `design/menu-icons`.
