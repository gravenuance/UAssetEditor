# Changelog

All notable changes to this project are documented here.

## [Unreleased]

## [1.14.0] - 2026-12-26

### Added
- `uacli` and the MCP server run on x64 Linux (glibc 2.34 or newer, zlib), pak and IoStore tools included. Releases carry both in `UAssetEditor-linux-x64.tar.gz` (README, "Command line and Linux"; `docs/adr/0003-cli-and-mcp-server-on-linux.md`). There, `game-log` looks for Marvel Rivals' logs in the game's Proton prefix, and `REPAK_OODLE_DLL` takes a `liboo2corelinux64.so.<n>`.
- `uacli` can be published as a single file, as the MCP server can: `dotnet publish … -p:ToolRuntime=win-x64` or `linux-x64`.

### Changed
- Publishing the MCP server names its platform with `-p:ToolRuntime=win-x64` instead of `-r win-x64`, which changed the lock files of the projects it references.

### Fixed
- On Linux, file paths that differ only in letter case are two files: they no longer share a loaded usmap or a script's ops, and `usmap triage` no longer drops one of them. A stored `.USMAP` is listed there too. A hard link to a file is recognised, so an output cannot overwrite its own source through one.
- A legacy `.pak` is built under a temporary name and moved into place once it is whole, for a pack and a repack, in the app, `uacli` and the MCP server (whose `pack` already did). A failed or cancelled one used to destroy the pak it was to replace, and a source folder linking to that pak could not be packed. An output that is a hard or symbolic link is replaced, and the file it led to is left alone.
- Pack Folder in the app refuses an output inside the source folder, as `uacli pack` does; the next pack would take it in as a mod file. Both, and the MCP `pack`, also refuse a link in the source folder that leads out of it.
- A disk that fills up while the last bytes of a pak are written fails the pack; it could be reported as packed with its end missing.

## [1.13.0] - 2026-12-26

### Added
- Oodle-compressed `.pak` entries (Days Gone, legacy UE4 paks) can be read without supplying a DLL: when neither `REPAK_OODLE_DLL` nor the game has one, Oodle 2.9.10 is downloaded once into the cache folder and checked against a known SHA-256 (README, "Oodle-compressed paks"; `docs/adr/0002-download-oodle-as-a-last-resort.md`).

### Changed
- Rebuilt the bundled retoc from `14d415c`, on repak 0.3.0 (`584db6a`). retoc's code is unchanged since `4c97820`; only its repak dependency moved.

## [1.12.0] - 2026-12-02

### Added
- `UAssetEditor.Mcp`, a local MCP server (stdio, single-file `win-x64` publish) over Core for agents: read tools (`list_exports`, `list_imports`, `get_tree`, `dump_export`, `search_assets`, `preview_edit`, `preview_ruleset`, `pak_info`, `pak_list`, `iostore_list`, `usmap_list`, `game_log_summary`) and write tools (`edit_asset`, `apply_ruleset`, `unpack_pak`, `pack`, `to_legacy`, `repack`, `usmap_add`). Outputs are capped and say when truncated, long operations report progress and cancel, paths must be absolute and local, and nothing replaces an existing file without `overwrite`/`save`. See the README.
- `UASSETEDITOR_CACHE_DIR` moves the app's logs and the native tools it extracts (retoc, the pak worker) to a folder of your choice; without it they stay under `%LOCALAPPDATA%\UAssetEditor` (`$XDG_CACHE_HOME/UAssetEditor` on Linux).
- `uacli usmap add|list|path` keeps each game's usmaps in one store (`%LOCALAPPDATA%\UAssetEditor\Mappings\<game>`, or `UASSETEDITOR_MAPPINGS_DIR`), keyed by the game build in the Dumper-7 file name or `--build`; a rarely patched game can keep one usmap without a build. With `--game` and no `--usmap`, every command (including `pack --kawaii-physics` and `--patch-default-hidden-mats`) uses the newest stored build, and says which on stderr; when none is stored it warns that unversioned assets will read as empty and says where it looked. For Marvel Rivals, a usmap from a different build than the game last ran (read from its newest log) now draws a warning: a patch changes the schema, and mods converted with the old one crash the game.
- `uacli game-log` decodes Marvel Rivals' encrypted logs (`%LOCALAPPDATA%\Marvel\Saved\Logs`). `--summary` shows the engine build, mounted `~mods` containers, both teams' hero ids, the crash block and serialization errors; `--diff <other.log>` lists the mods mounted in one session and not the other; `--json` writes either as JSON. Records that fail to inflate and a log that stops early are reported instead of skipped.
- Stellar Blade as a game (`--game stellarblade`, **Tools → Game**): engine version VER_UE4_27, no AES key, and its own usmap folder in the store.
- After a game patch, `uacli usmap diff --game <g>` lists the classes and structs whose property layout changed between the two newest stored usmaps, and `uacli usmap triage <mod folder> --game <g>` opens each asset under both and says which read differently (`NEW-FAILS`, `MISREAD`) and so need rebuilding, naming the export and the first property that differs. `--from-usmap` and `--usmap` pick other usmaps. On the Marvel Rivals 4008108 patch it flags exactly the 9 Psylocke blueprints that crashed the game.

- `to-legacy --paks <dir>` resolves a container outside the game's Paks folder (a fresh build) through that folder, as retoc-rivals' `--game-paks-dir` does. Without an enclosing Paks folder or `--paks`, `to-legacy` now warns that imports into the game can't resolve.
- Marvel Rivals' own pak format (its padding of encrypted entries): with `--game rivals` (`uacli`, the MCP tools) or **Tools → Game → Marvel Rivals** (the app's open, **Unpack Pak** and **Pack Folder** header read), a pak written in that format is read correctly, a repack of it is written in the same format and key as the pak it came from, and a pak packed from a folder (`uacli pack`, the MCP `pack`, **Pack Folder**) is written in the game's format. LZ4 is a selectable pak compression.

### Changed
- Moved to .NET 11 (SDK 11.0.100, `net11.0`) and the latest package versions (Microsoft.Extensions.* 11.0.0, ModelContextProtocol 2.4.0, xunit.v3 4.0.3, PostSharp.Patterns.Diagnostics 2026.0.19). Rebuilt the bundled retoc from `4c97820` and `repak_bind.dll` from repak-cs-bindings `09dc525` (both on aes 0.9 and the other latest dependency majors). On a real Black Widow mod retoc's `--game rivals` output (with and without `--obfuscate`) and its output without a game are byte-identical to the previous build.
- Rebuilt the bundled retoc from `67c1bd1`. Without a game selected, `.utoc` output matches stock retoc again: 20-byte chunk hashes, script imports dropped from dependency bundles, and package names split the way Unreal does (retoc `a27a93c`; the fork had kept full hashes and exact names for everyone). `--game rivals` output is unchanged: chunks, manifest and companion `.pak` are identical to the previous build on a real Black Widow mod and on 201 animation blueprints. Its pak library moved to repak `1292815`, which pads encrypted Marvel Rivals entry data to 16 bytes the way the game does and maps legacy compression flag `0x04` to Oodle.
- `to-legacy` (and **Convert IoStore to Legacy**, **Convert selected**) with the default `--layer modded` writes only the `.ubulk`/`.uptnl` files the container ships. A mod that replaces a mesh or texture without its bulk data used to get the base game's bulk file too, which repacking would then add to the mod. A `.pak` output can't be pruned and warns instead.
- A save with a backup (`--backup`, the app's backup option, the MCP tools) keeps two sets: `<file>.bak` is the package as it was before the latest save, and `<file>.orig.bak` (for the `.uasset` and the `.uexp`) the package as it was before its first save, written once and never replaced. Staging copies now get a name of their own, so two saves of one file cannot overwrite each other's copy, and `uacli` warns when a backup could not be put in place instead of saying nothing.
- `uacli` now refuses what the MCP tools refuse. `unpack`, `pack`, `repack` and `to-legacy` no longer replace existing files (a `.ucas` or companion `.pak` of a container, or a folder that already holds files) unless `--overwrite` is passed. `repack` refuses to write over its own source, `to-legacy` refuses a `.pak` output that is one of the container's own files, and it refuses `--layer` or `--paks` together with `--no-paks-resolve`. `script --save` saves nothing when an op was skipped and exits 1. `batch` and `repack` refuse a rule set with no rules. `to-legacy`'s stdout lines now read as the MCP tool's log does (`-- Converted to <output>`, `-- Resolved imports via ...`).
- In the app, the results refresh after a revert, an Apply or a settings reload shows progress and can be canceled. Canceling it clears the results grid and says so; the revert, Apply or reload itself stands.
- The warning for a game with no usmap given or stored now reads the same in `uacli` and the MCP tools, each naming its own way to pass one. The MCP `edit_asset` result names where the backups went.

### Security
- Unpacking a pak (`unpack`, **Unpack Pak**, the MCP `unpack_pak`) no longer writes through a junction or symbolic link inside the destination folder: each entry's folder is resolved and the entry fails when it lands anywhere but where its path says. Before, only the entry name was checked, so a link planted in the destination could redirect files out of it.
- The MCP `repack` refuses an output that is its source under another name (through a link or junction, an 8.3 short name, another letter case, or a hard link), and `pack` refuses an output that reaches its source folder the same way. The MCP `edit_asset` refuses an ops line that names a network, relative or missing donor file or sets its own `--usmap`, `--version` or `--game`, which got round the checks on the tool's own paths. An AES key must be exactly 32 bytes, and the key a call was given is redacted from its errors and logs in whatever shape they repeat it; exceptions are logged through the same redaction.
- Rebuilt the bundled retoc from `dbc705e`: its dependencies lz4_flex (0.11.6), crossbeam-channel (0.5.15), rustls (0.23.46), time (0.3.47), serde_with (3.21.0), rand (0.8.6), tracing-subscriber (0.3.20) and ring (0.17.14) are updated for published security advisories. No code changed.
- The bundled `repak_bind.dll` (rebuilt from the repak fork's `a347bd3`) loads Oodle only from the validated `REPAK_OODLE_DLL` path. It no longer falls back to an `oo2core_9_win64.dll` found beside the pak worker or on `PATH`, so a planted DLL there is never loaded.

### Fixed
- A pak AES key that is not exactly 32 bytes (64 hex digits) is refused up front, with one message, by `uacli`, the app and the MCP server alike. Before, only the MCP server checked the length; elsewhere a short key failed later inside the pak library, and a wrong-length Marvel Rivals key got an error about 4-byte words.
- Marvel Rivals `.pak` files are encrypted with the game key's 4-byte words reversed (IoStore uses it as stored). `--game rivals` now opens the game's own paks without `--aes`, and a `.pak` packed, repacked or written for Rivals is one the game can read; before, our paks only round-tripped through our own reader. Keep typing the profile key for `--aes` and the key field: the reversal is applied for you. A standalone Rivals `.pak` written by an earlier build (with the unreversed key) no longer opens with `--game rivals`; the game could not read it either, so repack it from its source. IoStore mods and their retoc companion `.pak` are not affected.
- Pak entry names with non-ASCII characters are read and written intact: the native bindings marshalled them as ANSI, so a name such as `é.txt` was mangled and the native library aborted on it. A name with an embedded NUL is refused instead of cut short. Pak failures now carry repak's own message (a pak that is not a pak says why; a read of a missing entry names it), and an exception thrown by the stream being read or written is kept as the inner exception.
- Oodle-compressed `.pak` entries (Days Gone, legacy UE4 paks) can be read from the published single-file app, CLI and MCP server when the game's `oo2core_*_win64.dll` is found (`REPAK_OODLE_DLL`, else a copy inside the game's install around the pak; see the README). Before, the pak worker never got the DLL and they failed with "pointer to OodleLZ_Decompress was not provided". Without a DLL the error now says "Oodle DLL not found. Point REPAK_OODLE_DLL at the game's oo2core_*_win64.dll."
- `to-legacy` no longer fails on some mods (e.g. a Hela skin whose lobby mesh was not written): the bundled retoc (`96c2cc4`) panicked when several import slots pointed at the same import. It also keeps the real path of an import whose package ships in no container, instead of writing `/Engine/UnknownPackage.UnknownExport`. `.utoc` output is unchanged, for `--game rivals` and without a game.
- `to-legacy` on a container with no entries of its own under a Paks folder converted with no filter against the whole merged Paks view; it now converts the container alone.
- A long-running host (the MCP server) kept every earlier load of a usmap replaced in place, and warned that a usmap was older than the game only once per process. It now keeps one load per usmap file, and checks again whenever the game's newest log changes, so a patch noticed after the server started still draws the warning.
- A folder search (`uacli search`, `search_assets`) dropped assets it could not open or whose regular expression failed, without a word, so a missing hit looked like no match. It now counts them, names the first few with the reason, and gives a regular expression 3 s per match instead of running without limit. `search_assets` also stops collecting hits at `maxResults` while still counting every match.
- A save killed while it copied a file's first backup could leave a cut-short `<file>.orig.bak` that no later save replaced. The copy is now staged and moved into place, and a later save sweeps a staged copy that duplicates a backup.
- Reading a Marvel Rivals log (`uacli game-log`, `game_log_summary`, the stale-usmap check) no longer fails when the game truncates or rotates the log while it is read; what is left is read. A log cut at the decode limit no longer ends in half a character.
- MCP tool output keeps the zero-width joiners of emoji and scripts such as Persian, and a U+FFFD the text really holds, instead of turning them into spaces.
- A failed or cancelled IoStore pack (`uacli pack` to a `.utoc`, the MCP `pack` tool, the app's **Pack Folder** and repack to IoStore) could leave a partial `.utoc`/`.ucas` and lose the container it was to replace. The container is now built in a `.<name>.<id>.partial` folder beside the output and moved into place only once retoc succeeds. A container file that is a hard link to a file in the source folder is now replaced instead of refused, since the source file is no longer written through it.
- A host that crashed or was killed (the app, `uacli`, the MCP server) left its `UAssetEditor.PakWorker` processes and any running retoc behind. Both now join a kill-on-close job object, so Windows ends them with their host.
- The app's **Convert IoStore to Legacy** let a `.pak` output be one of the container's own files (its `.utoc`, `.ucas` or companion `.pak`), which retoc reads while it writes. It is now refused, by any name or hard link that reaches the file, as `uacli` and MCP already did.
- A to-legacy output that is an existing folder named like a `.pak` (`Mod.pak`) is now refused in the app as well as in `uacli` and MCP; the app tried to write the `.pak` over the folder and failed with an access error. All front ends now ask one check in Core whether an output is a `.pak`.

### Removed
- The vendored `oo2core_9_win64.dll`: Oodle is proprietary, so the repository and releases no longer carry it (`THIRD_PARTY_NOTICES.md`, `docs/adr/0001-oodle-from-the-game-install.md`). It has been in the repository's public history since 84e788b (2026-09-16), and removing it from the tree does not remove it from old commits.
- The stale `repak_bind.so.gz` resource and the Linux library path: it lacked the exports the bindings need, so pak access could not have worked on Linux. The app is Windows-only; a pak call on another OS now throws `PlatformNotSupportedException` saying so.

## [1.11.0] - 2026-10-30

### Added
- `list-tags` and `set-tag` (script ops) read and re-point an animation blueprint's node tags, so tags an older edit
  left on the wrong node can be repaired from the game's copy.

### Fixed
- `graft-nodes` and `splice-node` left node tags (`AnimBlueprintExtension_Tag`) on the wrong node. Tags count from the
  end of the node list, like the cached-pose and asset-player tables these commands already moved. In Marvel Rivals a
  lobby ShowAnimBP finds its linked animation graph by tag, so every one edited this way T-posed.

## [1.10.0] - 2026-10-28

### Added
- `dump` and search print GUID properties (`{XXXXXXXX-...}`); they printed empty. A cooked LayeredBoneBlend's `SkeletonGuid` / `VirtualBoneGuid` is how a game patch's re-cook against a changed skeleton shows.
- `set` takes GUID values in the form `dump` prints, so a blueprint's skeleton GUIDs can be brought up to a game patch's re-cook.

### Fixed
- `set` couldn't fill a GUID or vector that unversioned data stored as an empty struct because it sat at its default (a LayeredBoneBlend's `VirtualBoneGuid`): it reported no property at that path.

### Changed
- Microsoft.Extensions packages 10.0.13 -> 10.0.14, and the .NET SDK 10.0.402 -> 10.0.403.

## [1.9.0] - 2026-10-24

### Added
- `to-unversioned --from-usmap <old.usmap>` re-lays out a package that is already unversioned for an older schema, such as a mesh built before a game patch inserted a field: every later field index shifts, so the game misreads the old data. Values are matched by name; a property the new schema dropped is listed, and one whose type changed stops the run.
- Assets using UE5 optional properties (`OptionalProperty`) open and save, through upstream UAssetAPI's `OptionalPropertyData`. Before, such an asset (a UE 5.7 Grounded 2 DataTable in upstream's tests) failed to open.

### Fixed
- A UE5 pak whose index holds non-encoded entries, or marks deleted ones, could not be opened: the bundled repak asserted that the index had none, and a failed assert in the native library ends the pak worker. It now reads them and skips deleted entries (upstream repak `1ef2c6f`, `355b5f6`).
- `set-string` slowed with the square of the table's size: each lookup copied every key. One edit on a 5000-key table allocated 200 MB; it now reads the keys once.
- In `script` ops files, a quoted path ending in a backslash (`--out "D:\my mods\"`) took the closing quote as a literal one and swallowed the rest of the line. Inside quotes, `\"` before a space or the line end now closes the quote and keeps the backslash.

## [1.8.0] - 2026-10-09

### Added
- `uacli set-string` (also a `script` op) sets a StringTable key's source text, adding the key if absent: `--key <k> --value <v>`. New items need their name keys in the table; a .locres alone doesn't make a missing key resolve.
- `script` ops files accept `\"` for a literal double quote, so a string value can hold JSON such as `[{\"Alias\":\"X\"}]`. Quotes were always stripped, so such values couldn't be set from a script.
- `uacli duplicate-row` (also a `script` op) adds a DataTable row as a copy of another under a new name: `--row <name> --as <newName>`. Rows aren't array elements, so `duplicate` couldn't reach them.

### Fixed
- Export names now show their number suffix everywhere they are displayed or matched: object references, the `exports` listing, `--export <name>`, search results and `--export-name`, and the app's export list. Sibling objects that differ only by number (behaviour-tree nodes such as `SBBTTask_SbUseSkill_19`) all showed the same bare name, so a tree's wiring couldn't be followed.

## [1.7.3] - 2026-10-08

### Fixed
- `pack --game rivals --kawaii-physics` could throw away a node's tuned physics: when a KawaiiPhysics node had both a `Chains` array and leftover deprecated node-level settings, the first chain was rebuilt from the stale node fields (wrong root bone, default damping). An existing `Chains` array now wins. The same fix landed in retoc-rivals' UAssetAPI (`05c608d`).

## [1.7.2] - 2026-10-07

### Fixed
- `pack --game rivals` could ship a skeletal mesh with stock 40-byte material slots, which the game misreads: the bundled retoc took the first already-padded `FSkeletalMaterial` array it found anywhere in the export, so a large mesh whose vertex data held a one-entry lookalike was "found prepatched" and left alone. It now patches the earliest array, the real one (retoc `d7fd264`).
- `uacli pack` printed none of retoc's output, so the `[MaterialTags]` lines that show where each mesh was patched could not be checked. It now prints retoc's lines as they come. retoc itself dropped its log lines whenever its output was not a terminal, which is how uacli and the app run it (retoc `40fb664`).

## [1.7.1] - 2026-10-01

### Fixed
- Name, enum and byte-enum values dropped their number: `E_ARM_3003` (stored as `E_ARM` + number) showed as `E_ARM` in `dump`, `search` and the app, so different ids looked identical. They now show with their suffix, and typing `E_ARM_3003` stores `E_ARM` + number when `E_ARM` is in the name table and `E_ARM_3003` itself is not. That also makes such names editable in FF7R tables, which only accept names already in the table.

## [1.7.0] - 2026-10-01

### Added
- `--game <rivals|ff7r>` (CLI) and **Tools → Game** (app) fill in a game's engine version and AES key: `--version` and `--aes` still win, and the profile wins over the built-in VER_UE4_27. The choice is saved with the session and with each recent source (files saved before it read back as no game). Marvel Rivals and Final Fantasy VII Remake are known; new games are one more `GameProfile` entry.
- With `--game ff7r`, FF7R DataObject tables decode into editable properties: one struct per row (named by its row tag), one property per field, `*_Array` fields as arrays, so `dump`, `set`, `script`, `script --plan`, search and the app's property tree work on them. Tables that do not decode cleanly stay untouched with a warning. Saves accept only same-size edits (no string length or array length changes, no added or removed rows, no names missing from the package's name table); anything else fails naming the row and field, before anything is written.
- With `--game rivals` (or Marvel Rivals chosen under Tools → Game), packing to `.utoc` writes what retoc-rivals' own `pack` writes: the same chunks, hashes, compression and companion `.pak`, checked chunk by chunk on real mods. `uacli pack` also takes retoc-rivals' `--obfuscate`, `--kawaii-physics`, `--patch-default-hidden-mats` and `--default-hidden-material-bitmaps`. The patches run on a temporary copy, so the source folder is never changed, and each patched asset prints a `PATCHED` line. More bitmaps than a mesh has LODs is refused; retoc-rivals drops the extras.

### Changed
- The bundled retoc is now our fork of v0.1.5 (see THIRD_PARTY_NOTICES.md), so `.utoc` output changes even without a game selected: chunks are Oodle-compressed in 128 KiB blocks with full 32-byte hashes, the container is flagged compressed, export names and self-dependencies are kept exactly, script imports stay in dependency bundles, and the companion `.pak` is V11, encrypted when an AES key is given the same way retoc-rivals encrypts it. It also reads obfuscated containers from retoc-rivals, whose plaintext directory index made v0.1.5 crash.

### Fixed
- A batch edit (app, `batch`, `repack --ruleset`) silently skipped any asset that failed to open, edit or save, so a refused save looked like "no changes". A failed edit or save is now reported: `batch` prints a `FAILED` line and exits 1, `repack` stops before building the pak, and the app names the first failure in the status line and logs the rest. Assets that can't be opened are still skipped, but each is listed as `SKIPPED` (app: counted in the status line and logged).
- A save refused before anything was written still left `.bak` copies behind, and replaced any earlier backup. Backups now stay only when the save went through or changed a file before failing. The app's own saves now back up the `.uexp` too, as `uacli` already did.
- FF7R tables left undecoded were reported only in the app's log; opening such an asset now shows the warning in the status line, and `--strict` no longer hides it in the CLI.
- Menu items never showed whether they were checked, so "Back Up Before Saving" gave no sign of its state. Checked items now show a check mark.

## [1.6.0] - 2026-09-27

### Added
- `list-nodes` (script op) prints an animation blueprint's nodes in node-index order, the order every pose link counts. A dump can't give it: some nodes aren't named `AnimGraphNode_*`, and a node left at its defaults isn't dumped at all.

## [1.5.0] - 2026-09-27

### Added
- `rename-names` replaces whole name-map entries, and `--out` saves the result as a new file. This clones a cooked asset to a new path, or points its imports at other packages, without re-cooking and without losing fields the engine version doesn't know.
- `strip-versions` drops a cooked package's engine versions but keeps its properties stored by name, the form IoStore packers accept. Textures and materials cooked in a stock editor load this way in games that changed engine classes, such as Marvel Rivals.
- `to-unversioned` rewrites a cooked package's properties in the layout of the game's own usmap, dropping and listing fields the game doesn't have. Meshes cooked in a stock editor load in Marvel Rivals this way.
- `set` accepts soft object references as `/Package/Path.Asset` (optionally `:SubPath`), adding the path to the package's soft path list when it keeps one. Together with `duplicate` this adds an entry to a blueprint's material override array, such as a skin's override for a new mesh slot.

### Fixed
- Adding animation nodes (`splice-node`, `graft-nodes`) left the blueprint's cached-pose and asset-player indices pointing at the wrong nodes, because those two tables count from the end of the node list. The game then ran another node as a cached pose and crashed on loading the character, in the lobby for Marvel Rivals. Both tables now move with every added node, and `check-graph` refuses a cached-pose index that names anything but a cached-pose node, or an asset-player index that the usmap says names no asset player.
- Saving a UE 5.3+ package whose export changed size kept its inline bulk data offsets, so a texture's small mips pointed at the wrong bytes and the game showed its gray default texture. Inline data resources now move with their export.

## [1.4.0] - 2026-09-24

### Added
- `graft-nodes` (script op) copies animation nodes from another animation blueprint and chains them in just before the output, bringing their node-table rows, node types and imports and re-creating every name in the target. This puts physics into blueprints that have none, like the lobby ones.
- `check-graph` (script op) confirms an animation blueprint has a node-table row and an exposed-value handler for every node, the check a build should pass before shipping.
- `bypass-node` (script op) takes a node out of the pose chain without renumbering any other node.
- `imports` lists a file's imports, and `exports --members` lists each class's declared fields.
- `dump` works as a script op, so one `script --plan` run can dump many assets. Dumping 179 physics assets took 10 s this way; separate runs took about 116 s.
- `script --plan` edits many assets in one run: each plan line pairs an asset with its ops file, assets run in parallel, and the usmap loads once. Opening and saving 138 physics assets took 56 s as separate runs and 9 s this way.
- An unknown or misspelled option (for example `--aes-key` instead of `--aes`) is now an error with a suggestion. It used to be silently ignored.
- `set` can set a field that sits at its default, such as a physics node's gravity vector or wind switch. Such fields aren't stored in the file, so `set` used to report them missing; it now adds them first. Misspelled field names are still refused.
- Vector, rotator and quaternion values show as `x,y,z` (or `pitch,yaw,roll`) and can be set the same way; they used to show blank.

### Changed
- Every command starts faster, because loading the usmap got quicker (a small edit run went from about 2.1 s to 1.35 s).
- A `script` checks every ops line before opening the asset, and a refused `splice-node` is reported as skipped instead of ending the run.
- Editing is faster: a `set` or other path lookup follows the path instead of scanning the whole asset. 300 edits in one `script` call on a large physics asset went from about 2.8 s to no measurable cost.
- `splice-node` (command and script op) adds a working copy of an animation node, such as a KawaiiPhysics node, wired into the pose chain right after the original, with its node-table row. It refuses, changing nothing, when the wiring is ambiguous.
- `dump`, `search` and `set` handle 8/16-bit and unsigned integers, such as an animation node's data entries, which used to show as blank.

### Fixed
- `duplicate`, `append-clone`, `splice-node` and `duplicate-export` now make fully separate copies. A copied element that held a list, such as a physics chain's excluded bones, shared that list's entries with the original, so editing the copy silently changed the original too.
- Copying a set now keeps its own list of removed elements. The copy used to take them from the set's values instead, and failed outright when a set had more values than removals.
- Text with format arguments from older games (Unreal 4.17 and earlier, such as Days Gone) now reads and writes. Those games store each argument as plain text with no type marker, and such assets used to fail to open.
- `add-node` refuses animation nodes and points to `splice-node`. A node added that way had no node-table row or handler, which crashes the game the same way. The app's "Add node" action now splices instead, so the new node comes fully wired.
- Nodes added by `splice-node` and `graft-nodes` now get their own entry in the blueprint's exposed-value handler list. The game looks that list up by node index without a range check, so each added node read memory past its end, which crashed the game now and then while characters were loading. Edits to a blueprint whose list already disagrees with its nodes are refused.
- `to-legacy --layer original` no longer returns the mod's own content when the mod sits directly in the Paks folder rather than in `~mods`.
- `add-node` now saves. Adding a physics node used to switch the file to a format it could not write, so every save failed; the file keeps its normal format and the new node is written like any other.
- A cancelled conversion no longer sometimes produces output anyway.

## [1.3.0] - 2026-09-19

### Added
- Games whose paks use Unreal's older compression flags - Days Gone among them - can now be opened at all. Their assets are Oodle-compressed, which was being misread as a different codec entirely, so every read failed or produced nothing; Oodle is now supported and those assets extract and parse normally.
- `duplicate-export` (command and script op) deep-clones a whole export - a top-level object with its own identity, like a PhysicsAsset's body or constraint - and can optionally add a reference to the clone into an existing list, the counterpart to `append-clone` for references rather than values.
- `unpack` accepts `--filter` to extract only entries whose path contains the given text. Pulling a single asset out of a large game pak previously extracted the entire archive.
- `--strict` opens an asset without the usual fallback, so a parse failure reports its real cause instead of being silently worked around.

### Fixed
- Reading the same asset or mappings file from several processes at once could fail, and did so by returning nothing rather than reporting an error - so a batch run could report assets as empty when it had actually failed to read them.
- A rebuilt copy of the bundled native pak library was ignored once an older copy had been unpacked, so fixes to it appeared to have no effect.
- Failures inside the pak library were reported as a bare "no result", making an unsupported compression method indistinguishable from a missing file.
- An asset that failed to parse looked identical to one with no properties: no warning, no error, just empty exports. This now says what went wrong, and names a missing or mismatched mappings file or engine version as the usual cause.
- `IntPoint` and plain byte properties read as blank and could not be set; both are now supported, alongside the existing handling for enum-backed bytes.
- Cloning a numbered node could produce a name the save step couldn't match back to the property it declared.

## [1.2.0] - 2026-09-17

### Added
- Object/soft-object reference properties (e.g. a material's texture parameter) can now be set directly to another asset by full path (`/Game/Path/Asset.Asset`), resolved against the file's own existing import table - previously only scalars, strings, names, text and enums were settable.

### Fixed
- Vendored retoc (the underlying IoStore/Zen &lt;-&gt; legacy pak converter) picks up two real upstream fixes: a dependency-bundle bug that silently dropped a genuine cross-export preload dependency when rebuilding a package from legacy format, and completely missing write-side AES encryption support for the small companion `.pak` file some containers require alongside their `.utoc`/`.ucas`.

## [1.1.2] - 2026-09-16

### Fixed
- Some assets using Unreal's `FInstancedStruct` type anywhere in their data failed to parse at all and showed up as raw, unreadable bytes instead of editable properties - fixed by vendoring the underlying parsing library from its latest source instead of an older packaged version that predates its fix for this.
- `append-clone` (CLI/scripting) could only add a property missing from an array, not one missing from a struct or from an export's own top-level property list - it now handles both.

## [1.1.1] - 2026-09-16

### Fixed
- Launching the app while another process (e.g. a second instance) held the log file open crashed the entire app with an unhandled exception on the background logging thread, instead of just dropping that log line.

## [1.1.0] - 2026-09-16

### Added
- A new command-line tool (`UAssetEditor.Cli`) for scripting property edits and pak/IoStore operations without the GUI - useful for batch-editing many files at once.
- Browse tree: right-click "Duplicate Array Element" and "Remove Array Element" on any array element, and "Add AnimGraphNode..." to clone a numbered class member as a genuinely new one.
- Browse tree: "Expand All"/"Collapse All" buttons, and a "name contains" filter that can select every matching item at once.
- Convert IoStore to Legacy: a "layer" picker (original/modded) for resolving a mod's own overridden entries either as its real edits or as the base game's vanilla content.
- Long single-child folder chains in the Browse tree now compact into one row (matches VS Code's "compact folders").

### Fixed
- Resolving a mod's own IoStore overrides through its enclosing Paks folder could silently return the base game's vanilla content instead of the mod's real edits.
- A property or class member with a numbered name (e.g. a second "Foo_1") could display identically to its sibling in the Browse tree and search results, making them indistinguishable.

## [1.0.3] - 2026-09-15

### Fixed
- "Convert Selected..." on a browsed IoStore container always failed with a "does not contain ... ScriptObjects" error for any container that doesn't carry the game's global script-objects chunk (true of most single-mod `.utoc` files) - `to-legacy` no longer tries to extract them, since nothing in this app reads that output anyway.
- "Convert IoStore to Legacy...", "Unpack .pak..." and "Pack Folder into .pak..." (Tools menu) were grayed out while browsing a raw IoStore container, even though each is a standalone dialog that browses for its own source and never needed a workspace open at all.
- "Repack Loaded .pak..." (Tools menu) stayed enabled with no pak loaded (or a non-pak workspace open), only failing with a status message after being clicked, instead of graying out like "Repack to IoStore..." already correctly does.
- "Convert IoStore to Legacy..." always opened with an empty source field even while already browsing a container, unlike "Unpack .pak..."/"Pack Folder..." which do pre-fill from the current context - it now pre-fills with the currently-browsed container's path too.
- Converting an IoStore container could silently produce an empty output folder with no error at all: retoc logs a per-asset conversion failure and keeps going rather than failing outright, so "0 of N assets converted" looked exactly like success. This is now treated as a real failure, with retoc's own reasons carried through to the log.
- A single-mod `.utoc` that only overrides a few of a base game's assets always failed every one of them - it can't resolve imports into whatever container actually owns the rest on its own. "Convert Selected..." and the standalone "Convert IoStore to Legacy..." now resolve such a container against its enclosing `Paks` folder (found automatically) for that wider context, while keeping the actual conversion scoped to exactly the requested entries.

## [1.0.2] - 2026-09-15

### Fixed
- Opening an IoStore container with an AES key (list, or converting to/from legacy) always failed with "unexpected argument '--aes-key' found": retoc treats `--aes-key` as a global option, valid only before the subcommand, but it was being appended after instead.
- A failed retoc call showed its entire command line and stderr dump (often several paragraphs) as the app's status message instead of a short summary; the full detail still goes to the log file, but the UI now shows just retoc's own first error line.

## [1.0.1] - 2026-09-12

### Fixed
- "Detect Mount Point..." in the Pack Folder dialog blocked the UI thread while reading an existing pak's header (spawning/reconnecting to the pak worker process synchronously); it now runs off the UI thread like every other pak operation.
- Canceling an IoStore convert/pack (retoc) left the underlying `retoc.exe` process running in the background instead of stopping it, letting it keep writing to the output the app had just reported as canceled.

## [1.0.0] - 2026-09-03

### Added
- Pack Folder can now pack a loose folder straight into IoStore (`.utoc`/`.ucas`) format, not just a legacy `.pak`.
- Repack to IoStore now works from an open legacy `.pak`, not just a loose-folder workspace.
- A standalone "Convert IoStore to Legacy..." dialog (Tools menu), converting a `.utoc` container to either a loose folder or a `.pak`.
- `.github/dependabot.yml` for NuGet dependency updates.
- CI: every push/PR builds, tests, and runs analyzers.
- `UAssetEditor.App.Tests`: a test project for the app layer, covering session save/load schema versioning and the dialog ViewModels' pure logic.

### Fixed
- A real retoc `to-zen` failure ("Failed to get Package Path from Content/...") for UE4.27-era containers, caused by retoc needing a project-name folder segment in the walked path.
- The results grid's columns reflowing (and visibly scroll-jumping) on every value edit.
- `EmbeddedToolLocator` re-reading and SHA-256-hashing the embedded retoc/worker payload on every call instead of only once.
- Unhandled exceptions and unobserved task failures now get logged to a persistent file instead of vanishing when the window closes.
- A path-traversal vulnerability in `PakUnpacker`: a crafted pak entry path could write outside the chosen destination folder.
- The saved session config had no schema version and wrote non-atomically (a crash mid-save could corrupt it); both fixed.

### Changed
- Test suite migrated from xUnit v2 + VSTest to xUnit v3 on Microsoft.Testing.Platform.
- Release builds now treat warnings as errors.

[Unreleased]: https://github.com/gravenuance/UAssetEditor/compare/v1.14.0...HEAD
[1.14.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.13.0...v1.14.0
[1.13.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.12.0...v1.13.0
[1.12.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.11.0...v1.12.0
[1.11.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.10.0...v1.11.0
[1.10.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.9.0...v1.10.0
[1.9.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.8.0...v1.9.0
[1.5.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.4.0...v1.5.0
[1.4.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.2.0...v1.3.0
[1.2.0]: https://github.com/gravenuance/UAssetEditor/compare/v1.1.2...v1.2.0
[1.0.3]: https://github.com/gravenuance/UAssetEditor/compare/v1.0.2...v1.0.3
[1.0.2]: https://github.com/gravenuance/UAssetEditor/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/gravenuance/UAssetEditor/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/gravenuance/UAssetEditor/releases/tag/v1.0.0
