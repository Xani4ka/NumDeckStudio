<div align="center">

<img src="docs/images/logo.png" width="96" alt="NumDeck Studio logo">

# NumDeck Studio

**Turn a cheap USB numpad into a macro deck for Windows.**

<a href="https://github.com/Xani4ka/NumDeckStudio/releases/latest"><img src="https://img.shields.io/github/v/release/Xani4ka/NumDeckStudio?style=for-the-badge&logo=github&color=4C9AFF" alt="Release"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/releases"><img src="https://img.shields.io/github/downloads/Xani4ka/NumDeckStudio/total?style=for-the-badge&logo=icloud&logoColor=white&color=71DCCB" alt="Downloads"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/stargazers"><img src="https://img.shields.io/github/stars/Xani4ka/NumDeckStudio?style=for-the-badge&logo=starship&logoColor=white&color=F1BD7B" alt="Stars"></a>

<a href="https://github.com/Xani4ka/NumDeckStudio/commits/main"><img src="https://img.shields.io/github/last-commit/Xani4ka/NumDeckStudio?logo=git&logoColor=white" alt="Last commit"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/graphs/commit-activity"><img src="https://img.shields.io/github/commit-activity/m/Xani4ka/NumDeckStudio" alt="Commit activity"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/issues"><img src="https://img.shields.io/github/issues/Xani4ka/NumDeckStudio" alt="Open issues"></a>
<img src="https://img.shields.io/github/repo-size/Xani4ka/NumDeckStudio" alt="Repository size">
<img src="https://img.shields.io/github/languages/top/Xani4ka/NumDeckStudio" alt="Top language">

<a href="https://skillicons.dev"><img src="https://skillicons.dev/icons?i=cs,dotnet,go,powershell,windows" height="40" alt="C#, .NET, Go, PowerShell, Windows"></a>

[Download](https://github.com/Xani4ka/NumDeckStudio/releases/latest) · [Quick start](#quick-start) · [User guide (RU)](docs/GUIDE.md) · [Українською](README.uk.md)

<img src="docs/images/editor.png" width="760" alt="NumDeck editor: key panel, properties and action list">

</div>

NumDeck runs macros from a separate USB numpad. Your main keyboard, including its own number pad, keeps working as usual.

## Features

|  | What it does |
|:---:|---|
| 🚀 | **Launch anything:** programs, files, folders and websites |
| ⌨️ | **Input:** shortcuts, text and media keys for the active window |
| 🧩 | **Scenarios:** steps, delays and conditions on a visual canvas, or on a schedule |
| 👆 | **Tap and hold:** two different actions on one key |
| 🗂️ | **Profiles:** separate key sets for work, games or streaming |
| 💻 | **Scripts:** PowerShell, CMD, Python and JavaScript, confirmed before each run |
| 🔒 | **Macros-only mode:** the numpad stops typing digits into Windows |
| 🌍 | **Languages:** English, Ukrainian and Russian |

<div align="center">
<img src="docs/images/scenario.png" width="760" alt="Scenario canvas with three connected steps">
</div>

## Quick start

1. Download `NumDeckSetup.exe` from [Releases](https://github.com/Xani4ka/NumDeckStudio/releases/latest) and run it.
2. In the setup wizard, press `5` on your main keyboard, then `5` on the USB numpad. This tells NumDeck which one to use.
3. Pick a key in the editor, click an action and press that key on the numpad.

Closing the window keeps NumDeck in the tray. To quit, right-click the tray icon and choose **Exit**.

## Connection modes

Change the mode in **Settings → NumPad connection**.

| Mode | Digits reach Windows | Needs |
|---|---|---|
| Standard mode | Yes | Nothing extra |
| Without WSL | No | [usbipd-win](https://github.com/dorssel/usbipd-win) |
| Through WSL | No | usbipd-win and WSL 2 |

For macros only, start with **Without WSL**: it connects faster and uses less memory. Windows may ask for administrator rights the first time.

## FAQ

<details>
<summary><b>Which numpads work?</b></summary>

NumDeck is developed and tested with the GEMBIRD KPD-01. Other USB numpads should work, but have not been tested. If the numpad shares a USB receiver with a keyboard or mouse, only standard mode is available.
</details>

<details>
<summary><b>The numpad still types digits. Why?</b></summary>

It is in standard mode. Install usbipd-win and choose **Without WSL** in **Settings → NumPad connection**.
</details>

<details>
<summary><b>Where are my settings?</b></summary>

In `%LOCALAPPDATA%\NumDeckStudio`. Updating or uninstalling NumDeck does not delete them.
</details>

<details>
<summary><b>How do I uninstall it?</b></summary>

Use the installed apps list in Windows Settings.
</details>

## Build from source

You need 64-bit Windows, .NET Framework 4.x and [Go](https://go.dev/dl/). Visual Studio is not required.

```powershell
git clone https://github.com/Xani4ka/NumDeckStudio.git
cd NumDeckStudio
powershell -ExecutionPolicy Bypass -File .\tools\Build-Setup.ps1
```

The app and installer appear in `build\current`. To run the tests without WSL:

```powershell
powershell -ExecutionPolicy Bypass -Command "& .\tools\Test-Build.ps1 -SkipWsl"
```

## Contributing

Found a bug or have an idea? [Open an issue](https://github.com/Xani4ka/NumDeckStudio/issues). Project structure and code rules are in [AGENTS.md](AGENTS.md) (in Russian).

## Credits

- [Material Icons](https://github.com/google/material-design-icons) by Google, Apache 2.0
- [usbipd-win](https://github.com/dorssel/usbipd-win), used for macros-only mode

## Contributors

<a href="https://github.com/Xani4ka/NumDeckStudio/graphs/contributors"><img src="https://contrib.rocks/image?repo=Xani4ka/NumDeckStudio" alt="Contributors"></a>

<div align="center">

<a href="#numdeck-studio">Back to top</a>

</div>
