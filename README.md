# b3r Hub

One small overlay above Roblox with three pages: **Piano**, **Rhythm** and **Blade Ball**. Only one works at a time.

> [!WARNING]
> **You can lose your Roblox account by using this.** b3r Hub is a macro: it presses keys and moves the mouse for you. Many games forbid that, and players can report you. Blade Ball is the riskiest page, because it is played against other people. Check the rules of the game first, and don't use an account you can't afford to lose.

b3r Hub is not made or approved by Roblox or by any of these games.

## Download

Get `B3RHub.exe` from the [latest release](https://github.com/b3r-rbx/b3r-hub/releases/latest). It needs 64-bit Windows 10 or 11 and nothing else.

**Windows will probably warn you**, because the file isn't signed with a paid certificate. Some antivirus programs also distrust apps that press keys or that were packed with PyInstaller, as the rhythm engine is. To be sure you have the real file:

- Download it only from this page.
- Compare it with `B3RHub.exe.sha256` from the same release. In PowerShell: `Get-FileHash B3RHub.exe`
- Or build it yourself, see below. Each release is built by GitHub from the code you see here, not on somebody's computer.

If you aren't comfortable with the warning, don't run it.

## What it does on your computer

- **Presses keys and moves the mouse.** By default only while the Roblox window is in front. For the piano you can turn that off with "Only play the piano into Roblox" in Settings.
- **Looks at the screen**, only on the Rhythm page while it runs or records. The pictures stay on your computer. They are saved only when you press Record, plus tiny pictures of the accuracy number to check the reading.
- **Watches a few buttons.** F1 to F7 as hotkeys, and on the Blade Ball page the buttons you choose there. It doesn't record what you type.
- **Saves its settings** in `%AppData%\B3RHub`, and unpacks its own parts in `%LocalAppData%\B3RHub` and the temp folder.
- **Goes online for one thing:** when it opens, it asks GitHub whether there is a newer version. You can turn that off in Settings, which every page can open. There are no accounts, ads or statistics.
- **Never needs administrator rights.** If a file that claims to be b3r Hub asks for them, don't allow it.

It doesn't read or change Roblox's files or memory.

## Updates

When a new version is out, a strip in the overlay says so. Nothing is downloaded until you press **Update**. Then b3r Hub gets the file from this repository's releases, compares it with the published checksum, and restarts. If anything doesn't match, it throws the download away and keeps the version you have.

## The pages

| Key | Piano | Rhythm | Blade Ball |
|---|---|---|---|
| F1 | Play / pause | Start / stop | Start / stop |
| F2 / F3 | Back / forward 10 seconds | | |
| F4 | Stop | Stop | Stop |
| F5 | | Marks over the game | |
| F6 | Show / hide overlay | Show / hide overlay | Show / hide overlay |
| F7 | | Record | |

- **Piano** plays your own MIDI files on 61 or 88 keys, with tracks, transpose, speed and a human feel. No songs are included.
- **Rhythm** reads 4 and 5-key boards from the screen. It was tuned on a 1920x1080 screen.
- **Blade Ball** has a delay curve (Mouse 5), a fast curve (left click) and clash (hold Mouse 4). Middle click starts and stops it. You can change these buttons, and turn single angles off, on the page.

The Settings button in the top bar has the panel opacity, the hotkeys, the log and **Quit**.

## Build it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Python 3.12](https://www.python.org/downloads/), then run `build.bat`. The result is `publish\B3RHub.exe`.

- `App` holds the windows, `Core` the logic, and `rhythm` the rhythm engine, which is Python and runs hidden inside the app.
- `dotnet run --project tests` checks the updater and the settings.

### Publish a new version

Raise `<Version>` in `B3RHub.csproj` and push to `main`. GitHub builds it, tests it and publishes the release, and the app then offers it to everyone. A push without a new version number doesn't publish anything.

## License

[MIT](LICENSE). The parts inside the .exe that others made are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
