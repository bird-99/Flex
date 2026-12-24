# Flex

A Windows utility that keeps your Surface keyboard working when you tilt your PC sideways.

I kept waiting for Microsoft to stick a "leave the keyboard on" checkbox somewhere in Settings. It's been a few years now and, well... you know Microsoft.

The stupid thing is, the keyboard works just fine over Bluetooth. So to use the keyboard on my Surface, I have to take the keyboard *off* my Surface.

Anyway, one day it pissed me off enough to write this. Figured I wasn't the only one, so here it is.

## How it works

The Surface and the keyboard each report which mode they’re in. When I tilt mine sideways, both switch from laptop mode (`03`) to book mode (`06`). That’s when the keys and trackpad stop responding.

What took me a while to figure out is that those two numbers don’t have to match.

When both report `06`, Flex double-checks the readings right away and asks just the keyboard to go back to `03`. The Surface stays in book mode and I can keep typing.

If you close, fold or detach the keyboard and Flex sees it, it waits until you’re back in laptop mode before it steps in again.

[More on how it works](HOW-IT-WORKS.md)

## Compatibility

I've only tested Flex on my Surface Pro 10 for Business (2079) running Windows 11 x64 with a Surface Pro Flex Keyboard.

It might work on other Surface devices too. [Share your results](https://github.com/bird-99/Flex/issues/new) with your Surface model and keyboard.

## How to use it

1. [Download `Flex.exe` for Windows x64](https://github.com/bird-99/Flex/releases/download/v0.1.0-beta.5/Flex-v0.1.0-beta.5-win-x64.zip), extract the ZIP and open `Flex.exe`. You can also [build it yourself](#build).
2. Click the Flex icon in the system tray to turn it **On** or **Off**. Choose **Yes** for automatic access or **No** for this session only.
3. To quit, right-click the icon and choose **Quit**.

**Turn Flex off before folding the keyboard back.** Flex can’t reliably tell the difference between that and tilting your Surface sideways, so a folded keyboard can still register key presses.

## Build

Open PowerShell in the source folder and run

```powershell
.\build.cmd
```

This builds `Flex.exe` using the .NET Framework compiler that comes with Windows.

## Credits and license

I wrote Flex for my own Surface. Hope it helps with yours too.

Made by [bird-99](https://github.com/bird-99) and released under the [MIT License](LICENSE).
