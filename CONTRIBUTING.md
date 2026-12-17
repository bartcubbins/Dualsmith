# Contributing

## A problem or an idea

Open an issue. For a problem, add the text from **Settings, Report a problem**: it has the version, the last errors and facts about the controller, without your serial numbers and names. Problems with security go by mail to <pashadubrova@gmail.com> first, not into an issue.

## A translation

Every language is one file in `src/Dualsmith.Core/Locales`, no code is needed: [how to add or correct one](docs/developing.md#translations). Some texts may be the work of generative AI, so corrections by native speakers are very welcome.

## Code

[Developing](docs/developing.md) tells what to install and what every folder is for. For something big, open an issue first, so that no work is lost.

- Put what does not depend on the system into `Dualsmith.Core`, then Windows and Linux both have it. The look of the 3D model has to be changed [in both places](docs/developing.md#the-code).
- Write like the code around: lines up to 120 columns, short methods, a comment where the reason is not clear from the code.
- The English is British, only names in the code are spelled as in .NET: `Color`, `Center`.
- Texts for the user are keys in all seven languages. The tests tell what is missing.
- New files begin with the two [licence lines](docs/developing.md#licence-lines), with your own name if the file is yours.
- Run the tests, GitHub does it for every pull request too. Try a change that touches the controller with a real one. Say in the pull request which one it was and whether it was connected by cable or Bluetooth.

```powershell
dotnet test tests/Dualsmith.Tests/Dualsmith.Tests.csproj -p:Platform=x64
```

The parts of each app have tests of their own beside these: `Dualsmith.Windows.Tests`, `Dualsmith.Linux.Tests` and `Dualsmith.Android.Tests`.

What you send becomes a part of the app under [its licence](README.md#licence).
