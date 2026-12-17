# Developing

## Build

All commands start in the root of the repository, everything they make goes to [`out`](#the-folder-out).

### Windows

You need the .NET 11 SDK and Visual Studio with **Desktop development with C++** and **C++ CMake tools for Windows**. The tools are for `opus.dll`: the first build makes it from the official source, that takes half a minute.

```powershell
dotnet build src/Dualsmith.Windows/Dualsmith.Windows.csproj -p:Platform=x64
dotnet test tests/Dualsmith.Tests/Dualsmith.Tests.csproj -p:Platform=x64

# the finished app and its installer
dotnet publish src/Dualsmith.Windows/Dualsmith.Windows.csproj -c Release -p:Platform=x64 -p:Installer=true
```

`-p:Standalone=true` instead of the installer makes a folder that runs without the Windows App Runtime.

### Linux

```bash
dotnet run --project src/Dualsmith.Linux/Dualsmith.Linux.csproj

# the finished app, the .deb and the AppImage: needs clang, zlib1g-dev and squashfs-tools
bash packaging/linux/package.sh
```

On Windows, start the project `Dualsmith.Linux` in Visual Studio: it opens in WSL, which needs the .NET 11 runtime.

### Android

It needs the workload ".NET Multi-platform App UI development" of Visual Studio. "Build Solution" skips this project.

```powershell
dotnet build src/Dualsmith.Android/Dualsmith.Android.csproj -c Release
```

### Everything at once

On Windows, with the .NET 11 SDK and what `package.sh` needs in WSL:

```powershell
packaging/release/build-all.ps1 -SkipTests
```

The app for Android gets the key of a developer. With `-AndroidKey` and a key of your own there is a signed one in `out/release` too.

### The folder `out`

Git does not take it, and it is safe to delete.

- `app`: the finished apps, in `windows`, `linux` and `android`.
- `release/<version>`: what is given to others, so the installer, the zip and the packages.
- `docs`: the web site made of the comments in the code, open `index.html`. `docs.tgz` is the same with the manual, for the website of the app.
- `vendor`: `opus.dll`. If it is gone, the next build makes it again.
- `bin` and `obj`: what .NET and Visual Studio need for the builds.

## The code

- `src/Dualsmith.Core`: everything that does not depend on the system, also the texts, the 3D model and the view models. What it needs from the system it asks for through `IPlatform`.
- `src/Dualsmith.Windows`: WinUI 3. `Views` are the pages, `Controls` their parts, `Platform` answers `IPlatform` and installs the drivers, `Tray` has the notifications too.
- `src/Dualsmith.Linux`: the Linux app. [Uno Platform](https://github.com/unoplatform/uno) shows the pages and controls of the Windows app there, so they are linked from it. Here is only what Linux does in its own way.
- `src/Dualsmith.Android`: the remote for phones.
- `tests`: one project for each of them. Only that of Windows needs Windows. `SameFeaturesTests` fails when a button or a setting is in one app and was forgotten in another.

Both desktop apps run as two processes of the same program:

- `BackgroundApp` has the controllers, the emulation, the sound, the servers, the settings and the tray icon. It never starts WinUI or Uno, so it needs little memory.
- `Dualsmith --window` shows the window, the popup and the notifications, and ends some seconds after nobody sees anything of it.

They talk through a pipe on Windows and a socket in the data folder on Linux, see `src/Dualsmith.Core/Background`. Input and settings are the same on both sides, everything the window wants done goes through `IPadControl` and `WindowOrder`. What must go on without a window belongs into the background process. Visual Studio starts the window, which then starts the other process itself and ends it too.

The other folders:

- `design`: sources of the icons, the 3D model and the pictures. `packaging`: installer, Linux packages, releases. `changelog`: what is new in each version, for the users. `tools`: programs that make what is built into the app.

What is easy to miss:

- The look of the 3D model is written twice: `Pad.hlsl` in `src/Dualsmith.Windows/Controls/Pad3D` for Windows and `src/Dualsmith.Core/Pad3D/Gl` for all others. Change both.
- Releases are native code (Native AOT), where reflection does not work. A new type that is stored as JSON belongs into `src/Dualsmith.Core/AppJson.cs`.
- `DUALSMITH_DATA` gives a test copy its own folder for the settings, `DUALSMITH_STORE=1` with it shows the app as it is in the Store. With `DUALSMITH_DEMO_ONLY=1` it sees only the demo controllers and leaves the real ones alone. On Linux `DUALSMITH_SOFTWARE_GL=1` draws the 3D model without a graphics card.

`tools/Docs/build.ps1 -Serve` makes a web site of the comments in the code and shows it. It fails when a comment names something that is gone. After a release is published, `.github/workflows/docs.yml` adds this site to it, and [the website](https://dualsmith.pages.dev/manual) shows it with the manual.

### Translations

The code holds only keys, the texts are in `src/Dualsmith.Core/Locales`, one file per language. For a new language, copy one, name it with the language code, put the name of the language into `@language` and translate the rest. The texts stand in groups, in the same order in every file. The tests report missing, unused and misplaced keys.

### Licence lines

Every file with code begins with two [SPDX](https://spdx.dev) lines that name the author and the licence, and a test looks after them. Components of other authors have a file each in [licenses/third-party](../licenses/third-party), the app shows them in **About**.

## Icons, fonts and the 3D model

What the tools make is in the repository, so run one only after a change of its source, and commit the result.

**The 3D model** in `design/model` opens in Blender. Keep the names of objects, materials and textures, and export as "glTF Separate" with "Tangents". Then, in this order:

```powershell
dotnet run -c Release --project tools/PadModelBuilder -- design/model/dualsense.gltf src/Dualsmith.Core/Pad3D/Pad.bin # the model itself
dotnet run -c Release --project tools/PadPictures -- src/Dualsmith.Core/Assets/Pad                                    # still pictures, also after a new ready colour
```

**Signs and fonts**: the second one only when an arrow or a button of the controller has changed. It needs Python with fontTools.

```powershell
dotnet run --project tools/IconFontBuilder   # design/app-icons -> Icons.ttf
python3 tools/FontBuilder/build.py           # Geist and Geist Mono as the app needs them
```

**The icon of the app** is drawn by `tools/IconBuilder/AppIcon.cs`:

```powershell
dotnet run -c Release --project tools/IconBuilder -- src/Dualsmith.Windows/Assets
dotnet run -c Release --project tools/IconBuilder -- --design design
dotnet run -c Release --project tools/IconBuilder -- --setup packaging/windows/images
dotnet run -c Release --project tools/IconBuilder -- --android src/Dualsmith.Android/Resources
```
