# Repeat Offender

![Repeat Offender icon](src/RepeatOffender/Assets/RepeatOffender.png)

**Copies relentlessly. Leaves no trace.**

A clipboard history for Windows, built with C# / .NET 10 and Avalonia. The successor to
Clips, in the same style as Brain Pending. It keeps what you copy, text and images, and
puts any of it back on the clipboard in a keystroke.

## Install

Download the latest `RepeatOffender-x.y.z-win-x64.zip` from [Releases](../../releases), unzip it
anywhere, and run `RepeatOffender.exe`. Nothing else is needed. It updates itself from then on
(Settings → General → Updates), and **Check for updates** in the menu looks straight away.

## Run in VS Code

Install the .NET 10 SDK and Microsoft's C# extension. Open this folder, select
**Repeat Offender** in Run and Debug, and press **F5**. That run keeps its clips and
settings in `./TestData`, away from your real history.

Or run from a terminal:

```powershell
dotnet run --project src/RepeatOffender -- --data ./TestData
```

## What works

- Watches the clipboard and keeps text and images, newest first. Copying something it
  already has moves it to the top instead of keeping it twice.
- **Ctrl+Alt+V** shows or hides it, opening near the cursor. It also lives in the tray:
  click the icon to show it, right-click for Quit.
- Images show as tiles, as many to a row as fit. Text clips get a row each.
- Hover over a clip to preview it: the whole image or more of the text. Settings, under
  Preview, turns it off or sets where it opens (beside the window or next to the mouse),
  how big it gets, and how long to hover first.
- Just type to search; there's no search box, the title bar shows what you've typed.
  Backspace takes a letter off. `:link` shows links and `:image` shows images. Up/Down
  pick a clip, Enter or a click puts it on the clipboard and hides the window, Escape
  clears the search and then hides the window.
- Right-click a clip to copy it, keep it as a trophy, save it to a file, or delete it
  (Ctrl+K and Delete also work). Trophies are pinned clips: they stay on top and are never pruned
  or destroyed. Drag a trophy to reorder them, or use Ctrl+Up and Ctrl+Down.
- **Note…** on the right-click menu adds a reminder of what a clip is for. It shows at the
  top of the clip's preview, search finds it, and it goes when the clip does. Notes are kept
  in `clips/notes.json`.
- No toolbar. The menu is on the tray icon and on a right-click of the title bar (Alt+Space
  still opens Windows' own window menu).
- **Keep on top** (Ctrl+P) keeps the window on top and stops it hiding when it loses focus.
- **Generate password** puts a random password on the clipboard. It never goes in Windows'
  clipboard history. Repeat Offender doesn't keep it either, unless **Keep generated passwords
  in the history** is on (Settings, Passwords): then it's listed with a timer and deletes
  itself after the time set there, or stays if that's 0. Ctrl+K on it keeps it for good.
  The deadline is saved in `clips/expiring.json`, so closing Repeat Offender doesn't make
  a password permanent. A small toast says it's been copied, since the password hotkey
  usually fires while Repeat Offender is hidden. It never takes the focus.
- **Destroy the evidence** deletes every clip except the trophies.
- Turn off **Monitor clipboard** to stop recording for a while.
- The same colour themes as Brain Pending. With none chosen it follows Windows' light or
  dark setting.
- It starts quietly in the tray. The close button only hides it; Quit in the menu or
  tray ends it. Starting it again shows the copy that's already running. A run with
  `--data` is a separate copy, so a test run works beside the installed one.

## Leaves no trace

Password managers mark what they copy so clipboard tools leave it alone. Repeat Offender
doesn't record anything marked with `ExcludeClipboardContentFromMonitorProcessing`,
`Clipboard Viewer Ignore`, or `CanIncludeInClipboardHistory` set to 0. Its own generated
passwords carry the same marks.

## Settings

**Settings…** in the menu changes them, and they apply as soon as you save:

- **General**: how many clips to keep (trophies don't count), hiding when another window
  is clicked, opening next to the mouse, and starting with Windows. That last one is kept
  in Windows' own startup list for your account, not in `settings.json`; if you move
  Repeat Offender, turn it on again. Also whether it updates itself, and how often it looks.
- **Look**: the clips' font and size, with a sample, and the padding above and below each
  text clip (0 packs them tightest); smaller fits more on the screen. Whether the highlight
  has rounded corners or square ones. And
  whether the window grows and shrinks to fit the clips, up to a share of the screen's
  height (60% to start). Otherwise it keeps the height you drag it to.
- **Hotkeys**: click a box and press the keys; Backspace turns that hotkey off. Letters,
  digits, F1–F24, Space, Insert, Home, End, PageUp, PageDown and `` ` `` work, with at least
  one of Ctrl, Alt, Shift or Win. **Ignore these windows** takes parts of window titles,
  one per line. While one of those has the focus the hotkeys are let go, so that window
  gets the keys (remote desktops, VMs, games).
- **Preview**: on or off, beside the window or next to the mouse, the largest size, and the
  hover time before it opens (0 opens it straight away). **Show Markdown formatted** renders
  text that looks like Markdown (chats, READMEs, GitHub): headings, lists, code, quotes,
  tables, task lists, and bold, italic, code and links in text. Plain text stays plain.
- **Passwords**: length, numbers and symbols, with a sample; whether to keep generated
  passwords in the history, and for how long; and the toast: on or off, next to the mouse
  or in a corner or the centre of the mouse's screen, and for how many seconds.

They're kept in `%LOCALAPPDATA%\RepeatOffender\settings.json`, which can also be edited by
hand while Repeat Offender isn't running. It used to be called Serial Paster: the first run
moves `%LOCALAPPDATA%\SerialPaster` here, and its Start with Windows entry too.

Clips are plain files in `clips`: one `.txt` or `.png` each, named by when they were
copied, plus `pins.json` listing the trophies. **Open evidence locker** opens the folder.

## Portable Windows build

```powershell
dotnet publish src/RepeatOffender -c Release -r win-x64 --self-contained true -o artifacts/RepeatOffender
```

Copy the whole output folder anywhere and run `RepeatOffender.exe`. Local builds are version
`0.0.0-dev` and never update themselves.

## Release

Push a tag such as `v1.2.3`. The Build workflow tests, publishes, zips and creates the GitHub
release, and installed copies pick it up within 24 hours. A tag with a dash, such as
`v1.2.3-test`, makes a pre-release, which the app never installs.

## Tests

```powershell
dotnet test RepeatOffender.slnx
```

Tests cover clip storage (ordering, duplicates, trophies, pruning, reloads), search,
hotkey parsing, password generation and installing updates.

## App icon

A clipboard with angry eyes and red dripping off the paper. It's only paste. Probably.
It's made to read in the tray at 16 pixels, so it's drawn at each size rather than shrunk
from a big one. Regenerate the PNG and multi-size ICO (16–256 px) on Windows with:

```powershell
pwsh -File scripts/Generate-AppIcon.ps1
```

## Source layout

- `src/RepeatOffender`: Avalonia application, tray icon and the Windows clipboard and hotkey hooks.
- `src/RepeatOffender.Core`: clip storage, search, hotkey parsing, password generation and installing updates.
- `src/RepeatOffender.Updater`: a small exe that installs a downloaded update once the app has closed, then restarts it.
- `tests/RepeatOffender.Tests`: tests for the Core project.
