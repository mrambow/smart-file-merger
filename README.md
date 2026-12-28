# SmartFileMerger

[![CI](https://github.com/mrambow/smart-file-merger/actions/workflows/ci.yml/badge.svg)](https://github.com/mrambow/smart-file-merger/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-purple.svg)](https://dotnet.microsoft.com/)

**SmartFileMerger** is a robust, interactive Windows console application built in .NET 10 (C# 14) for safely and cleanly merging two directory trees (`Source / A` into `Target / B`).

Unlike basic file copy tools, SmartFileMerger is designed for real-world scenarios: large messy directory trees, cross-drive moves, file conflicts, active file locks, read-only files, and duplicate file handling without endless prompting.

---

## Key Features

1. **Hierarchy & Structure Preservation**  
   Files are transferred while strictly preserving their relative folder hierarchy from the source root into the target directory.

2. **Non-Blocking Conflict Collection**  
   Files that do not conflict are moved immediately in a fast bulk phase. Files that already exist at the destination are queued in a conflict backlog rather than stopping or interrupting execution.

3. **Automated Duplicate Detection**  
   Files with identical byte size and last-write timestamp (to the second) are automatically recognized as identical duplicates and resolved safely without redundant interactive prompts.

4. **Interactive Conflict Resolution & Diff Table**  
   At the end of the merge phase, all collected conflicts are presented in an interactive [Spectre.Console](https://spectreconsole.net/) review table displaying size and modification timestamp diffs with color coding. Users can choose from 4 resolution strategies:
   - **Overwrite Target**: Replaces the destination file with the source file.
   - **Move & Backup Target**: Renames the existing target file with a timestamp/counter suffix and moves the source in.
   - **Rename Source**: Moves the source file into the destination folder with a modified filename suffix.
   - **Skip**: Leaves both files unchanged.

5. **Windows Filesystem Resilience**  
   - Automatically strips `FileAttributes.ReadOnly` on destination files before overwrite moves to prevent `UnauthorizedAccessException`.
   - Explicitly restores `CreationTimeUtc` and `LastWriteTimeUtc` when moving files across volume or drive boundaries (e.g., local SSD to NAS/USB).
   - Gracefully handles file locks (`IOException` sharing violations) by logging errors and continuing with the next item instead of crashing.

6. **Interactive Wizard & Simulation Mode (`--dry-run`)**  
   Run interactively with path autocomplete and prompts, or pass CLI arguments. The interactive wizard persists the last confirmed source and target directories in `%LocalAppData%\SmartFileMerger\config.json` and suggests them as defaults when still available. With `--dry-run`, test the entire merge operation without writing or moving any files on disk.

7. **GitHub Update Notification**  
   Non-blocking check against GitHub Releases at startup with an unobtrusive notice (including the `winget upgrade` command) when a newer version is available. The application never modifies or replaces itself.

---

## Architecture Overview

SmartFileMerger follows a pragmatic Clean Architecture / Domain-Driven Design pattern:

```text
src/SmartFileMerger/
├── Domain/
│   ├── Models/         # Strongly-typed records: DirectoryRoot, RelativeFilePath, FileConflict, AppSettings, etc.
│   └── Interfaces/     # IFileSystemService, IAppSettingsService, IUserInterface, IConflictResolutionStrategy, etc.
├── Application/        # MergeOrchestrator, ConflictResolutionRunner, Strategy implementations
├── Infrastructure/     # WindowsFileSystemService (System.IO, Win32 calls), JsonAppSettingsService, GitHubUpdateCheckService
└── Presentation/       # SpectreConsoleUserInterface (terminal prompts, tables, formatting)
```

- **Strict Layer Isolation**: The Domain and Application layers contain zero direct calls to `System.IO` or `System.Console`. All I/O is abstracted behind testable interfaces.
- **Strong Typing**: Directory paths and relative file paths are encapsulated in value objects (`DirectoryRoot` and `RelativeFilePath`) with validation and normalization.
- **Ponytail Principle**: Public methods read like a table of contents with early returns, guard clauses at the top, and maximum indentation depth of 2.

---

## Getting Started

### Installation via WinGet (recommended)

SmartFileMerger is distributed as a portable command-line tool through the [Windows Package Manager](https://learn.microsoft.com/windows/package-manager/winget/). WinGet registers the command alias `sfm` on your `PATH`:

```powershell
winget install --id Circularis.SmartFileMerger --exact
```

Upgrade and uninstall are handled by WinGet as well:

```powershell
winget upgrade --id Circularis.SmartFileMerger --exact
winget uninstall --id Circularis.SmartFileMerger --exact
```

Alternatively, download the standalone `SmartFileMerger.exe` (plus its `.sha256` checksum) from [GitHub Releases](https://github.com/mrambow/smart-file-merger/releases) and run it from any folder. No installation step is required.

### Usage

If you downloaded `SmartFileMerger.exe` directly without WinGet, replace `sfm` with `.\SmartFileMerger.exe` (or its full path) in the examples below.

Run in interactive wizard mode:
```powershell
sfm
```

Run with CLI parameters:
```powershell
sfm "C:\Path\To\Source" "D:\Path\To\Target"
```

Run in simulation mode (no disk modifications):
```powershell
sfm "C:\Path\To\Source" "D:\Path\To\Target" --dry-run
```

Run in interactive mode without waiting for a keypress before exiting:
```powershell
sfm --no-wait
```

### Migrating from v1.x (legacy self-installer)

Version 1.x copied itself to `%LocalAppData%\Programs\SmartFileMerger` and created Desktop and Start Menu shortcuts. Since v2.0.0 these artifacts are no longer created, updated, or removed by the application. Clean them up once with the following PowerShell snippets, then install via WinGet.

**1. Preview** which legacy artifacts exist (read-only):
```powershell
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\SmartFileMerger'
$shortcuts  = @(
    (Join-Path ([Environment]::GetFolderPath('Desktop'))  'SmartFileMerger.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'SmartFileMerger.lnk')
)
@($installDir) + $shortcuts | Where-Object { Test-Path -LiteralPath $_ }
```

**2. Remove** the legacy installation (aborts while the legacy copy is still running; a WinGet installation is not touched):
```powershell
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\SmartFileMerger'
$shortcuts  = @(
    (Join-Path ([Environment]::GetFolderPath('Desktop'))  'SmartFileMerger.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'SmartFileMerger.lnk')
)
$running = Get-Process -Name SmartFileMerger -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -like ([WildcardPattern]::Escape($installDir) + '\*') }
if ($running) { throw 'Legacy SmartFileMerger is still running. Close it and retry.' }

foreach ($path in @($installDir) + $shortcuts) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
}
```

**3. Switch** to WinGet:
```powershell
winget install --id Circularis.SmartFileMerger --exact
sfm "C:\Path\To\Source" "D:\Path\To\Target" --dry-run
```

### Building from Source

Prerequisites:

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- Windows 10, Windows 11, or Windows Server 2022+

Clone the repository and run:
```bash
git clone https://github.com/mrambow/smart-file-merger.git
cd smart-file-merger
dotnet run --project src/SmartFileMerger -- "C:\Path\To\Source" "D:\Path\To\Target" --dry-run
```

---

## Development & Testing

Build the solution:
```bash
dotnet build
```

Run the unit and integration test suite:
```bash
dotnet test
```

---

## Governance, Quality Gates & Releases

- **Code Formatting & Standards**: Enforced via [.editorconfig](.editorconfig) and compiler analyzers.
- **Contributor & Agent Guidelines**: Detailed architectural rules (DDD, Ponytail Principle, Windows Filesystem robustness) are specified in [AGENTS.md](AGENTS.md).
- **Automated CI**: GitHub Actions validates builds and runs the test suite across all pull requests and pushes to `main`.
- **Code Review Gatekeeper (CodeRabbit)**: AI-driven code reviews via CodeRabbit ([.coderabbit.yaml](.coderabbit.yaml)), strictly gated by maintainer trigger (opt-in `review` label) to prevent unauthorized token usage.
- **Automated Release Pipeline**: Merging any PR into `main` automatically triggers the release workflow ([.github/workflows/release.yml](.github/workflows/release.yml)), which creates the semantic version tag (starting with `v1.0.0`), compiles the standalone Windows x64 single-file executable (`SmartFileMerger.exe`), computes its SHA256 checksum (`SmartFileMerger.exe.sha256`), publishes the GitHub Release, and submits subsequent versions to WinGet (`Circularis.SmartFileMerger`) via [winget-releaser](https://github.com/vedantmgoyal9/winget-releaser) once the initial package has been manually published to `microsoft/winget-pkgs` and the `WINGET_TOKEN` secret is configured.

---

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.
