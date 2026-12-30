# Space-Marine-1-SMOPPC-Reforged
Explore and extract the archives of Warhammer 40,000: Space Marine — Anniversary Edition (2011) and Master Crafted Edition (2025). A portable Windows & Linux modding companion with selective extraction, original folder recovery and in-app updates. Credits to Santos and Cope for original Tools.


[Download the latest release](https://github.com/ForgesOfTheImperium/Space-Marine-1-SMOPPC-Reforged/releases/latest) · [Report an issue](https://github.com/ForgesOfTheImperium/Space-Marine-1-SMOPPC-Reforged/issues)

## Windows

1. Download the Windows x64 ZIP, extract it, and run **Space Marine 1 - SMOPPC Reforged.exe**. Keep its `.exe.config` beside it.
2. Browse to your game folder. Both `data/packages` and `data/chunks` are scanned automatically. You can also add individual `.oppc` archives or drag them onto the window.
3. Choose an output folder. Use a separate folder for each game edition.
4. Tick the archives you want, then click **Extract**.

Requires **64-bit Windows and .NET Framework 4.8**. No Python or original SMOPPC installation is needed.

## Linux

Download the `-linux.zip` release, extract it, and run `sh launch.sh` (or `python3 smoppc_reforged.py`). Requires Python 3.9+; the GUI also needs Tk, commonly provided by `python3-tk` on Debian/Ubuntu or `python3-tkinter` on Fedora. A graphical desktop is required for the GUI; the CLI works without Tk or a display. No Wine or .NET is needed. The Linux package includes in-tool updates, selective archive/resource extraction, progress, cancellation and reports.

```sh
sh launch.sh
sh launch.sh --extract /path/to/archive.oppc /path/to/output
sh launch.sh --verify /path/to/archive.oppc
```

## Select exactly what you need

Click an archive's name to inspect its contents without changing its extraction checkmark. **Only the checkbox changes the checkmark with the mouse.** Space toggles the focused checkbox for keyboard access. Select all / Select none remain available for bulk selection.

To extract individual resources, enable **Extract selected files from the inspected archive only**, choose the files on the right, and click Extract. The archive Select all / Select none buttons return to batch mode.

Extraction runs in the background, with progress, cancellation and a final `smoppc-report-*.json`. Existing files are skipped unless **Overwrite existing files** is enabled. Skipping checks existence, not identical content. Cancellation keeps completed files and removes the incomplete current output file.

## Updates

**Check for updates** checks this repository's latest stable public release when clicked; no GitHub login is required. If a newer version exists, the tool downloads its portable ZIP and verifies its SHA-256 against the GitHub release asset digest. Confirm Install and Restart to apply it within the tool. A separate temporary helper waits for the app to exit, checks that installed files are writable, replaces them, and restarts it. No old-version backups are kept; temporary updater files are removed after restart. Earlier releases remain available on GitHub. If installation fails, retry or download a fresh release. Extracted game files are never updated. The installation folder must be writable. **Releases** opens the release page for manual downloads or if the API is unavailable.

## Both editions, unchanged resource bytes

Anniversary archives use one flat zlib stream. Master Crafted archives use length-prefixed zlib blocks. The tool detects the format, validates raw sizes and Adler-32 checksums, and streams through a temporary file.

When the game's `data/config/packages.xml.bin` is available, it reconstructs resource folders and linked chunk destinations. Missing mappings use `by-archive` fallback folders. Unknown types are retained as `.type_HASH`. Long output paths are supported. Input archives are opened read-only.

This extracts resources; it does not convert assets or make mods compatible between editions. No game assets, original SMOPPC binaries, or third-party mod assets are distributed.

## Build from source

Run `powershell -ExecutionPolicy Bypass -File .\Source\Build.ps1` on Windows. The built GUI and CLI are placed in `Current Build`. The script uses the Windows .NET Framework C# compiler. No absolute checkout paths are required, so the project folder can be moved or renamed.

Optional CLI examples:

```powershell
& '.\Current Build\Space Marine 1 - SMOPPC Reforged CLI.exe' --extract 'archive.oppc' 'output-folder'
& '.\Current Build\Space Marine 1 - SMOPPC Reforged CLI.exe' --extract 'archive.oppc' 'output-folder' --indices 0,2
& '.\Current Build\Space Marine 1 - SMOPPC Reforged CLI.exe' --verify 'archive.oppc'
& '.\Current Build\Space Marine 1 - SMOPPC Reforged CLI.exe' --scan 'game-data-folder'
```

The Linux implementation is in `Linux/smoppc_reforged.py` and uses only the Python standard library. Run `python3 Linux/test_smoppc.py --gui -v` under a desktop or Xvfb for its tests.

## Validation and limits

The earlier 1.0 implementation scanned indexes and output paths for **5,565 archives** across both editions. Representative package and linked-chunk extraction was checked, including byte-exact resource comparisons. GUI extraction, cancellation, skip/overwrite, long paths, traversal rejection and checksum corruption were tested. Every archive payload has **not** been exhaustively decompressed or compared. See `Validation.md` for this release's checks.

## Credits

**Santos and Cope** are credited for the original SMOPPC and their foundational Space Marine modding tools and format research. This Reforged tool is an independent C# implementation maintained by **ForgesOfTheImperium**. See [CREDITS.md](CREDITS.md).

Unofficial community tool; not affiliated with or endorsed by Games Workshop, SEGA, Relic Entertainment, or the edition developers. Respective game names and marks belong to their owners.

