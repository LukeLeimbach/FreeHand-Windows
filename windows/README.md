# Freehand for Windows

A small native WPF client inspired by the Mac beta's light theme. The window, keyboard input, transcript and folder
picker are Windows controls, not a web view. The wordmark and tagline are PNG renderings of the upstream artwork in
`src/freehand/web/`. Microsoft's MIT license is retained at the repository root.

## Run

The CLI and its tool commands run on Windows itself: Windows Python 3.10+ and built-in Windows PowerShell 5.1.
No WSL, Bash, Node or Electron. Git for Windows is recommended for snapshots and diffs.
From this checkout in **PowerShell**, install with the Windows version of `uv`:

```powershell
uv tool install --editable .
uv tool update-shell   # only needed if the tool bin directory is not on PATH; then reopen PowerShell
freehand login         # or: freehand login openai / freehand login anthropic
cd C:\path\to\your-project
freehand               # interactive; !Get-Location runs PowerShell, /quit exits
freehand -p "Summarize the project"   # headless
freehand -c            # continue an interactive session in this folder
```

The desktop app needs the .NET 10 Desktop Runtime and uses `%USERPROFILE%\.local\bin\freehand.exe` by default.
If you use pip or a custom uv bin directory, set `FREEHAND_WINDOWS_CLI` to the full path to your `freehand.exe`.
The app never resolves a launcher from the project folder.

Build from the repository root in PowerShell with the **.NET 10 SDK**:

```powershell
dotnet publish windows/Freehand -c Release -o windows/dist
.\windows\dist\Freehand.Windows.exe
```

Keep the files in `dist` together. For development, `dotnet run --project windows/Freehand` builds and launches.

## Updates

The app looks for new commits in `microsoft/FreeHand` and in the fork you cloned each time it opens, and shows
**Update available** in the sidebar. Click it to update the CLI and the app, or run this with the app closed:

```powershell
.\windows\update.ps1          # -Check only counts the missing commits
```

The new version is merged, tested and built in a temporary copy first. If it conflicts with the Windows changes, fails
a test or does not build, the version you have stays installed and the update says why; merge that one by hand.
Updating needs Git, `uv` and the .NET 10 SDK on `PATH`, and no uncommitted changes in the checkout. It installs from
this checkout and never pushes.

## First conversation

Type a message and press **Enter**; **Shift+Enter** adds a line. By default each chat gets its own working folder.
To work on an existing local project, use **Choose folder…** before sending the first message. Freehand runs with
your Windows account's permissions; a workspace is not a sandbox. Select a conversation to resume it or use **Ctrl+N**
to start another. The app shows the final reply, not a live tool timeline.

The sidebar lists chats started in this app. Its readable local transcripts and default workspaces live under
`%LOCALAPPDATA%\Freehand.Windows`. The Windows CLI keeps its configuration, sign-in and canonical sessions under `%USERPROFILE%\.freehand`
(or `FREEHAND_HOME`). Old WSL transcripts remain readable but cannot be resumed in Windows; start a new chat.
The fork does not migrate credentials or install a background service. The upstream `web` and `acp` services
are still Unix-only; ordinary Windows CLI and WPF conversations do not use them. Persistent stdio MCP
connections use a fresh client on Windows instead of the Unix socket daemon.

## Extend and verify

- `Freehand/MainWindow.xaml` and `App.xaml`: layout and shared button/brush resources.
- `Freehand/MainWindow.xaml.cs`: native user actions. One send runs at a time.
- `Freehand/Core/Harness.cs`: `IHarness` is the boundary for another backend. The native adapter sends text
  via UTF-8 stdin, reads the CLI's JSON result and never stores credentials or raw tool activity.
- `Freehand/Core/Conversation.cs`: transcript model, workspace selection and atomic per-chat JSON saves.

Offline checks (no model calls), from the repository root:

```powershell
dotnet run --project windows/Checks -c Release
.\windows\Checks\smoke.ps1
```

Add `-- --cli` to the first command to also verify the real CLI launcher using `freehand --version`.
The smoke script opens a window, types a draft through Windows UI Automation, starts a new conversation, and exits.

Native CLI integration and interactive console checks (local fixtures, no model API):

```powershell
uv run --isolated --extra dev pytest -q tests/test_windows_cli.py
uv run --isolated --with pywinpty python windows/Checks/terminal_smoke.py
```
