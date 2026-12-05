# Pegline for Windows

Pegline hangs screenshots, clipboard items, and recordings on a clothesline at the top of your screen. It runs in the Windows notification area and uses the media codecs and OCR languages installed on your PC.

[Download the portable Windows build](https://github.com/tomxavier71200-ship-it/Pegline-Windows/releases/latest) · [Windows guide](README-Windows.txt)

Extract the release ZIP and run `Pegline.exe`. Move the pointer to the top edge of the screen or press **Ctrl+Alt+T** to reveal the line. Press **Ctrl+Alt+F** to search.

- Capture screenshots or enable automatic capture of clipboard images, text, and links from the tray.
- Shift-click cards to copy, drag, or remove a batch.
- Right-click a card and choose **Hold above windows** to keep it in view.
- Play screen recordings or save a separate trimmed MP4.

The release was tested on Windows 11 x64. To build it yourself, run `build.cmd` from the repository root. Run `test.ps1` from PowerShell for the verification suite.

This independent build extends [Pegline](https://github.com/2829632740/Pegline) by liuqitao, a Windows port of [Tendedero](https://github.com/alejandrobujan/tendedero) by Alejandro Buján. See the [MIT license and attribution](LICENSE).
