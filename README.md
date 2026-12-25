# Dying Light: The Beast – Alt+Tab mouse fix

Alt+Tab out of the game and sometimes the mouse stays stuck until you click the left and right buttons. This stops that by minimizing the game the moment you leave it, so it lets go of the mouse.

**Windows 10 / 11 · Steam · nothing to download besides this repo**

## Install

1. Close the game.
2. Open **PowerShell** and paste:

```powershell
irm https://raw.githubusercontent.com/flikzzio/dltb-alt-tab-fix/main/install.ps1 | iex
```

That's it. Steam closes and reopens once while the launch option is saved. Start the game as usual.

Prefer clicking? Download the ZIP (**Code → Download ZIP**), extract it and double-click `Install.bat`.

## Why it uses a launch option

The bug is inside the game, so there is no setting that fixes it once and for all. Something has to be there each time you play. The installer adds this to the game's Steam launch options:

```
"%LOCALAPPDATA%\DLTBAltTabFix\DLTBAltTabFix.exe" %command%
```

(with your real folder path). It starts together with the game and closes by itself a few seconds after the game does. Your existing launch options are kept.

## What it does

When the game loses focus, it:

1. Releases the cursor lock.
2. Waits until the Alt+Tab switcher is closed and Alt and the mouse buttons are released.
3. Minimizes the game, without taking focus from the window you picked.

Alt+Tab or click the taskbar icon to go back. Because the game is minimized, it will not stay visible on a second monitor while you use another window.

It sends **no mouse or keyboard input**, so it can't fire your grappling hook or any other action. It does not read or change game memory, game files or saves.

## Uninstall

Double-click `Uninstall.bat`, or paste:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/flikzzio/dltb-alt-tab-fix/main/install.ps1))) -Uninstall
```

## Troubleshooting

| Problem | Try |
| --- | --- |
| Mouse still stuck | Open `%LOCALAPPDATA%\DLTBAltTabFix\fix.log`. Each Alt+Tab should add two lines. Please [open an issue](https://github.com/flikzzio/dltb-alt-tab-fix/issues) with it. |
| Grappling hook fires when you Alt+Tab | The hook is bound to **Alt** by default, so the game sees it before you tab away. Rebind it in the game's **Controls** menu. |
| Installer can't find Steam | It prints the line to paste into **Properties → Launch Options**. |
| Not using Steam | Run `DLTBAltTabFix.exe --watch` after starting the game. |

## Updating

Close the game and run the install command again.

## Notes

The installer builds the program on your PC from [`src/AltTabFix.cs`](src/AltTabFix.cs) using the C# compiler included with Windows, so you can read exactly what runs. A backup of Steam's settings file is saved next to it as `localconfig.vdf.dltbfix.bak`.

Unofficial fan-made tool, not affiliated with or endorsed by Techland. [MIT license](LICENSE).
