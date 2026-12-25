# Dying Light: The Beast – Alt+Tab mouse fix

Alt+Tab out of the game and sometimes the mouse stays stuck until you click the left and right buttons. This does that for you, automatically, the moment you leave the game.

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
3. Sends one right click and one left click into its own tiny invisible window, then puts the cursor back.

The fix only clicks when its own window is under the cursor, so your desktop and browser are not clicked. The game itself can sometimes pick up the click as an in-game attack or aim.

It **does not** read or change game memory, game files or saves, and it does nothing while you are playing.

## Uninstall

Double-click `Uninstall.bat`, or paste:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/flikzzio/dltb-alt-tab-fix/main/install.ps1))) -Uninstall
```

## Troubleshooting

| Problem | Try |
| --- | --- |
| Mouse still stuck | Open `%LOCALAPPDATA%\DLTBAltTabFix\fix.log`. Each Alt+Tab should add a line. Please [open an issue](https://github.com/flikzzio/dltb-alt-tab-fix/issues) with it. |
| Log says the click was not delivered | Don't run the game or Steam as administrator. |
| Grappling hook fires when you Alt+Tab | The hook is bound to **Alt** by default, so the game sees it before you tab away. Rebind it in the game's **Controls** menu. |
| Installer can't find Steam | It prints the line to paste into **Properties → Launch Options**. |
| Not using Steam | Run `DLTBAltTabFix.exe --watch` after starting the game. |

## How it was tested

The focus handling, click and launch option editing were tested on Windows 11 with a stand-in game window. Reports on whether it clears the bug on your PC are welcome.

## Notes

The installer builds the program on your PC from [`src/AltTabFix.cs`](src/AltTabFix.cs) using the C# compiler included with Windows, so you can read exactly what runs. A backup of Steam's settings file is saved next to it as `localconfig.vdf.dltbfix.bak`.

Unofficial fan-made tool, not affiliated with or endorsed by Techland. [MIT license](LICENSE).
