# War Thunder Full Unit Name Converter

Replace generic distance labels such as **Medium Tank** with the corresponding tech-tree name, such as **T-34-85 (Aug 1944)**. The converter works with vanilla War Thunder localization, the IFN1 Vehicle Re-Name Mod, infantry and compatible add-ons. It edits local CSV files directly and keeps backups beside them.

## Getting started

1. Use Windows with .NET Framework 4.8 or later. Extract `WTFullUnitNameConverter.exe` anywhere, including in the War Thunder folder or a subfolder. The EXE can run on its own.
2. Prepare your localization. For vanilla, add `testLocalization:b=yes` inside the existing `debug{ ... }` block in `config.blk`, then launch and close the game once to generate `lang\units.csv`. For IFN1, follow the mod's installation instructions and install your add-ons first. The converter does not change `config.blk` or `localization.blk`.
3. Close the game and any editors that have the CSVs open. Launch the converter. It checks its own folder, its parent, the working directory and Steam libraries. Use **Browse** to choose a different War Thunder or `lang` folder for this session.
4. On the **Files** tab, uncheck any files you want to leave alone. Use **Select all** to check or clear the whole list. Only checked files appear in **Preview** or participate in conversion and restore. Searching the preview filters the display only.
5. Click **Convert names**. Only files with changes are written. A second run on unchanged data creates no backups and makes no edits. **Rescan** after installing or updating a mod.

## Choosing files

New files start checked. The **Files** tab shows the checked count and total. Your folder and checkbox choices stay in memory until you close the window. The converter reads Steam's registry entries and library list for automatic detection. It writes no registry entries or settings files. The command line ignores window selections.

- **Automatic detection** checks the top level of `lang` for compatible CSVs regardless of filename. When it finds compatible IFN1 tables, it leaves vanilla `units.csv` alone.
- **Vanilla** selects `units.csv` only.
- **IFN1** checks all `IFN1_*.csv` files, including optional modules. There is no list of supported module numbers.
- **Custom selection** accepts individual files, including tables with only partial name groups. Use **Select files** or drop CSVs onto the window for known unit tables that automatic detection skips.

Folder and wildcard scans look for a shop name paired with a numbered distance label, or a table where at least half the nonempty, non-note IDs form complete `_0`, `_1`, `_2` triplets. Shopless sequences continuing to `_3` are excluded from detection to avoid changing HUD messages, radar bands and similar lists. A plain name paired only with `_shop` does not establish a distance-label table. These checks are heuristic. Review unfamiliar tables in Preview before converting.

## Updates and restore

Each changed file gets an exact backup, for example `units.csv.bak`. If the latest backup already matches the input, it is reused. A different input gets a new generation such as `units.csv.bak.1`, then `.bak.2`. Existing backups stay intact. The converter validates the updated data and stages it in the same folder before replacing the file. An error in one file does not prevent independent files from being processed. Review the **Issues** tab if anything is skipped.

Use **Restore originals** to restore the most recent backup of each selected file. If the current file differs from the expected conversion of its backup, the window warns you before replacing it. This can happen after mod updates, manual edits or conversion by an older release. An approved mismatched restore saves the current file as `<file>.before-restore-<id>.bak` first. Check older backups manually if you want an earlier generation.

After a game update, refresh vanilla localization or install an up-to-date mod before converting again. If internal IDs appear in game, check for missing or stale localization entries. Preserve your mods, personal edits and backups when regenerating vanilla files. Avoid deleting the entire `lang` folder.

## Command line

Run without arguments for the window. Paths containing spaces need double quotes. These examples use Command Prompt in the directory containing the EXE.

```bat
WTFullUnitNameConverter.exe --auto --dry-run
WTFullUnitNameConverter.exe --ifn1 --dir "H:\SteamLibrary\steamapps\common\War Thunder"
WTFullUnitNameConverter.exe --vanilla --silent
WTFullUnitNameConverter.exe "..\lang\units.csv"
WTFullUnitNameConverter.exe "..\lang\IFN1_01*.csv" -silent
WTFullUnitNameConverter.exe "C:\Mods\infantry.csv" "C:\Mods\air.csv" --dry-run
WTFullUnitNameConverter.exe --ifn1 --restore --dry-run
WTFullUnitNameConverter.exe --ifn1 --restore
```

- `--auto`, `--vanilla` and `--ifn1` select a mode. `--dir` accepts either the game directory or its `lang` folder. The default scan mode is automatic.
- Alternatively, supply one or more paths or wildcard patterns (`*` and `?` in filenames). Explicit paths use custom selection. Wildcards use structural detection. The old `IFN1_01*.csv` pattern still limits the scan to those filenames. Switch old batch files to `--ifn1` to include infantry and add-ons.
- `--dry-run` reports per-file counts or restore status without writing.
- `--restore` restores matching backups. Mismatches are skipped and reported unless you also specify `--force`. Review a dry run before forcing an older version over a newer file.
- `--silent` and `-silent` suppress dialogs. Console output is still available. Supply a mode, folder or paths to convert.
- `--help` prints usage. Exit codes are `0` for success or no changes, `1` for missing targets or processing errors (including partial failures), and `2` for invalid arguments.

In PowerShell, use `.\WTFullUnitNameConverter.exe --auto --dry-run | Out-Host` to wait for this Windows application and display its report. Check `$LASTEXITCODE` afterwards.

## Conversion rules

Each file and language is processed independently. The converter matches exact, case-sensitive IDs, groups by the last recognized suffix and uses the first occurrence of a duplicate. Plain means the base ID without a variant suffix.

| Available names | Changes |
| --- | --- |
| `_shop` with or without `_0` | Copy `_shop` to existing plain, `_1` and `_2` names. |
| Plain plus `_0`, `_1` and `_2`, without `_shop` | Copy plain to `_1` and `_2`. |
| Only `_0`, `_1` and `_2` | Copy `_1` to `_2`. |
| Plain and either or both distance labels, without `_0` or `_shop` | Copy plain to each existing distance label. |

Other combinations stay untouched. An add-on containing just `_shop`, `_1` and `_2` supplies both distance labels from its own shop name. No missing row is created and the core file's `_0` is never needed or changed.

Input is UTF-8, with or without a BOM, using semicolons and a War Thunder ID header followed by language columns such as `<English>`. The converter preserves original quoting outside edited fields, multiline text, escaped quotes, line endings, editor notes, empty rows, unnamed and extra fields, `<Comments>` and `<max_chars>`. Empty source values in a named language are copied as in the original converter.

## Development

Build on Windows with a current .NET SDK and the .NET Framework 4.8 targeting pack, or open `WTFullUnitNameConverter.sln` in Visual Studio with the .NET desktop development workload. Both the WinForms project and the console regression suite use SDK-style projects without third-party packages.

```powershell
dotnet build -c Release
.\tests\bin\Release\net48\ConverterTests.exe
.\src\bin\Release\net48\WTFullUnitNameConverter.exe
```

For a new release, update `<Version>` in `src/WTFullUnitNameConverter.csproj` and set the `assemblyIdentity` version in `src/app.manifest` to the same number with a trailing `.0`.

Run `.\Package.ps1` in PowerShell to build, test and create `artifacts\WTFullUnitNameConverter-release.zip`. It includes the EXE and the user section of this README. Build-generated PDB and config files are unnecessary for the portable release.

## In-game example

![In-game example of full unit names](assets/example.jpg)
