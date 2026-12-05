Pegline for Windows

Pegline is a community Windows port of Tendedero by Alejandro Buján.
This build extends the Pegline project by liuqitao (Git commit c26706b).
https://github.com/2829632740/Pegline
https://github.com/alejandrobujan/tendedero

Extract this ZIP and run Pegline.exe. It lives in the Windows notification
area. No installer is needed. The executable is unsigned. This package was
built and tested on Windows 11 x64. To upgrade, quit Pegline from its tray
menu, then replace the old executable with the new one.

- Move the pointer to the top edge of the screen or press Ctrl+Alt+T to
  reveal the line.
- Win+PrtScn screenshots hang automatically when saved in the Windows
  Screenshots folder. Enable Handle screenshots in the tray menu to also
  catch Win+Shift+S from the clipboard. Ctrl+Alt+S opens the region snipper,
  then a markup editor before hanging the capture.
- Use the tray menu's Hang what you copy submenu to capture images, text,
  and links automatically. Each option starts off. Ctrl+Alt+N hangs the
  current clipboard text on demand.
- Click a card to copy, double-click to open, or drag it to another app.
  Hold a screenshot to edit in Paint. Right-click a card to pin it.
- Shift-click cards to select them. Use Ctrl+C to copy them, Delete to
  take them down, Esc to clear the selection, or drag a selected card to
  drag the group. The right-click menu also offers batch actions.
- Right-click a card and choose Hold above windows. This lifts it off the
  line into a small topmost window. Notes have selectable text. Close the
  window or use Return to line to hang the card again.
- Record with Windows Snipping Tool (Win+Shift+R) or Game Bar. Newly saved
  recordings in the standard Screen Recordings and Captures folders
  appear on the line. Use Hang images or recordings in the tray to import
  other files. Double-click to play or press and hold a video to trim.
  Save trimmed copy writes a separate MP4 and keeps the original. Playback
  uses the media codecs installed on Windows.
- Ctrl+Alt+F searches the line. Press Enter to copy the newest match or
  Esc to close. Screenshot text is read locally using the Windows OCR
  languages installed on your PC. Search also matches filenames and notes.
- Use the tray menu to quit or manage shortcuts. Open at login is optional.

Pegline stores its settings in %APPDATA%\Pegline and captured copies and
notes in %LOCALAPPDATA%\Pegline. Clipboard monitoring honors privacy
markers supplied by apps. Enable automatic clipboard capture only for
sources you want stored on the line. There is no account or upload.

Source build
On Windows, run build.cmd. It uses the Windows .NET Framework compiler and
Windows Runtime metadata and produces build\Pegline.exe. Run test.ps1
from PowerShell for the verification suite. The included LICENSE covers
the source and binary.
