using UAssetEditor.Cli;
using UAssetEditor.Core.AssetSources.PakWorker;
using UAssetEditor.Tooling;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintUsage();
    return args.Length == 0 ? 1 : 0;
}

var verb = args[0];

// Console output flushes per line by default; dumping a large asset spent most of its time there.
using var stdout = new StreamWriter(Console.OpenStandardOutput(), bufferSize: 1 << 16) { AutoFlush = false };
Console.SetOut(stdout);

try
{
    var reader = new ArgReader(args[1..]);
    return verb switch
    {
        "exports" => Commands.Exports(reader),
        "imports" => Commands.Imports(reader),
        "tree" => Commands.Tree(reader),
        "dump" => Commands.Dump(reader),
        "search" => Commands.Search(reader),
        "set" => Commands.Set(reader),
        "duplicate" => Commands.Duplicate(reader),
        "remove" => Commands.Remove(reader),
        "add-node" => Commands.AddNode(reader),
        "splice-node" => Commands.SpliceNode(reader),
        "append-clone" => Commands.AppendClone(reader),
        "duplicate-export" => Commands.DuplicateExport(reader),
        "duplicate-row" => Commands.DuplicateRow(reader),
        "set-string" => Commands.SetString(reader),
        "rename-names" => Commands.RenameNames(reader),
        "to-unversioned" => Commands.ToUnversioned(reader),
        "strip-versions" => Commands.StripVersions(reader),
        "script" => Commands.Script(reader),
        "batch" => Commands.Batch(reader),
        "pak-info" => PakCommands.PakInfo(reader),
        "pak-list" => PakCommands.PakList(reader),
        "iostore-list" => PakCommands.IoStoreList(reader),
        "unpack" => PakCommands.Unpack(reader),
        "pack" => PakCommands.Pack(reader),
        "to-legacy" => PakCommands.ToLegacy(reader),
        "repack" => PakCommands.Repack(reader),
        "usmap" => UsmapCommands.Run(reader),
        "game-log" => GameLogCommands.GameLog(reader),
        _ => Unknown(verb),
    };
}
catch (ArgException ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.GetType().Name}: {ex.Message}");
    return 1;
}
finally
{
    stdout.Flush();
    // Every pak-* command above spawns the shared out-of-process pak worker on first use;
    // unlike the app (which disposes it once in App.OnExit), this process exits after one
    // command, so skipping this would leave that worker running as an orphaned process every
    // single invocation. Harmless no-op for a command that never touched it.
    PakWorkerProcess.Shared.Dispose();
}

static int Unknown(string verb)
{
    Console.Error.WriteLine($"Unknown command '{verb}'. Run with --help for usage.");
    return 1;
}

static void PrintUsage()
{
    Console.WriteLine("""
        uacli - read/edit .uasset files directly through UAssetEditor.Core, no GUI.

        Global options (any command that opens a file): --version <EngineVersion> (default VER_UE4_27), --usmap <path>
        (without it, --game uses that game's newest stored usmap, see 'usmap' below; an explicit --usmap always wins),
        --game <rivals|ff7r|stellarblade> (fills in that game's engine version and, for the pak commands, its AES key; --version and --aes
        still win when given. ff7r also decodes the game's DataObject tables into editable properties: rows are top-level
        structs named by their row tag, so a path reads "M_MAG_001_heal001_01.UniqueID" or "Row.Field_Array[2]". Such a
        table can only be saved with edits that keep every cell the same size: numbers, booleans, names already in the
        package, and text of the same length. Anything else is refused with the row and field named, and nothing is written).
        --export accepts either a 0-based index or a (sub)string match against the export's name.
        A property --path uses the same scheme the app's tree/search use: "Foo.Bar" for a struct field, "Tags[2]" for an array element.

          uacli exports <file> [--members]
              List every export: index, name, export type. --members also lists each class/struct's declared fields.

          uacli imports <file>
              List every import: index, full object path, class.

          uacli tree <file> --export <e> [--path <p>] [--depth <n>]
              Print the Browse-tree shape (struct/array/map nodes only) under an export, or under one property if --path is given.

          uacli dump <file> --export <e> [--path <p>] [--filter <substring>]
              Print every leaf property's value as "Path = Value", optionally scoped to --path and/or filtered by a path substring.

          uacli search <file-or-folder> [--export-name <t>] [--property-name <t>] [--value <t>] [--reference <t>] [--regex]
              Search one asset or every .uasset under a folder. Terms are substring matches unless --regex is given.
              In a folder, assets that cannot be read or searched, or whose regex runs past 3 s, are skipped: the closing line counts
              them and each is named on stderr.

          uacli set <file> --export <e> --path <p> --value <v> [--save] [--backup]
              Set a scalar/string/name/text/enum/vector property's value (vectors as "x,y,z", rotators as "pitch,yaw,roll").
              A field left out because it sits at its default is created from the usmap schema first.

          uacli duplicate <file> --export <e> --path <p> [--save] [--backup]
              Deep-clone the array element at --path, appended as the array's new last element.

          uacli duplicate-row <file> --export <e> --row <name> --as <newName> [--save] [--backup]
              Add a DataTable row as a deep copy of row --row, named --as (appended last). Refuses a name already in the table.

          uacli set-string <file> --export <e> --key <k> --value <v> [--save] [--backup]
              Set a StringTable key's source text, appending the key if absent. Text naming a key the table lacks shows as
              missing in game even when a .locres translates it, so new item names go here.

          uacli remove <file> --export <e> --path <p> [--save] [--backup]
              Remove the array element at --path.

          uacli add-node <file> --export <e> --template <PropertyName> [--save] [--backup]
              Declare a brand-new top-level class property by cloning --template's declaration and CDO value (see ClassPropertyDeclarer).
              Refuses anim-graph nodes: use splice-node, which also adds the node's row, wiring and handler.

          uacli splice-node <file> --export <cdo> --template <NodeName> [--save] [--backup]
              Add a copy of an anim-graph node (e.g. AnimGraphNode_KawaiiPhysics_3) wired in right after it: the copy reads the
              template's pose and whatever read the template now reads the copy. Adds its AnimNodeData row too. Refuses, changing
              nothing, unless the template has one pose input and exactly one reader.

          uacli script ops only: bypass-node --export <cdo> --template <NodeName>
              Take a node out of the pose chain: whatever read it now reads its input. The node stays, unreachable.

          uacli script ops only: graft-nodes --export <cdo> --from-file <donor.uasset> [--from-export <cdo>] --nodes <A,B,...>
              Copy anim-graph nodes from another compiled AnimBP and chain them just before this one's Root, in order,
              with their node-table rows, node types and imports. Refuses, changing nothing, if the node data can't carry over.

          uacli script ops only: list-nodes --export <cdo>
              Print the class's anim-graph nodes in node-index order (what every LinkID counts), comma-separated.

          uacli script ops only: list-tags --export <cdo>
              Print the node tags (AnimBlueprintExtension_Tag) as Tag=Index(Node), comma-separated. Their indices count from
              the END of the node list; a stale one hands the game's lookup by tag the wrong node (a lobby ShowAnimBP T-poses).

          uacli script ops only: set-tag --export <cdo> --tag <Tag> --value <index>
              Point an existing node tag at an end-counted node index. graft-nodes and splice-node keep tags on their nodes;
              this repairs ones older edits left behind, from the game's own copy.

          uacli script ops only: check-graph --export <cdo>
              Confirm every anim-graph node has its node-table row and exposed-value handler; reported as skipped when not.

          uacli append-clone <file> --export <e> --from <sourcePath> [--into <containerPath>] [--from-export <e>] [--save] [--backup]
              Deep-clone the property at --from and append it into --into, which may be an array (appended as the new last
              element - for one with no existing element of its own to 'duplicate' from, e.g. an empty ExcludeBones list) or a
              struct (appended as a new field - for a scalar field omitted because it sits at its engine default, e.g. a
              Kinematic body's unset GravityScale, which 'set' can't find until something adds it). Omit --into to append
              straight onto the export's own top-level property list instead, for when the whole property is missing (e.g. a
              rigid body whose every DefaultInstance field sat at default, omitting the whole struct, not just its fields).
              --from-export resolves --from against a different export than --into's (defaults to the same --export) -
              needed when the template lives on a different top-level object entirely, e.g. cloning one PhysicsAsset body's
              populated DefaultInstance field onto another body's.

          uacli duplicate-export <file> --export <e> [--into-export <e> --into-path <p>] [--save] [--backup]
              Deep-clone the whole export at --export (a top-level object with its own identity, not a PropertyData array
              element within one - e.g. a PhysicsAsset's SkeletalBodySetup/PhysicsConstraintTemplate body/constraint) and
              append it to the asset's own export list. With --into-export/--into-path, also appends an object reference to
              the new export into that array property (must already hold at least one same-typed reference to clone from -
              e.g. a PhysicsAsset's own SkeletalBodySetups/ConstraintSetup array), the object-reference counterpart to
              'append-clone'. Follow up with 'set' to point the clone at its own bone/joint before use.

          uacli rename-names <file> --rename "<from>=<to>[;<from>=<to>...]" [--out <file>] [--save] [--backup]
              Replace whole name-map entries: every reference to them follows. Rename the package path and object name
              and save with --out to clone a cooked asset to a new path; rename an import's package path and object name
              to point it at a different asset. Fails, saving nothing, if a source is missing or a target already exists.

          uacli to-unversioned <file> --usmap <game.usmap> [--from-usmap <old.usmap>] [--out <file>] [--save]
              Rewrite a versioned (tagged) cooked package with unversioned properties laid out by the game's schema.
              Cook versioned in a stock editor, then convert: a stock unversioned cook uses the stock class layouts,
              which a game that changed an engine class misreads. Lists every property the game's schema lacks.
              With --from-usmap the package is already unversioned for that older schema (e.g. built before a game
              patch inserted a field): it is read with it and re-laid out for --usmap. Refuses a property whose type changed.

          uacli strip-versions <file> [--out <file>] [--save]
              Mark a versioned (tagged) cooked package's summary unversioned, keeping its tagged properties, so an
              IoStore packer accepts it. Tagged values load by name even where the game changed engine classes.

          uacli script <file> --ops <opsfile> [--save] [--backup]
              Run several set/duplicate/duplicate-row/set-string/remove/add-node/splice-node/append-clone/duplicate-export ops (one per line, same "--flag value" syntax minus the file/verb)
              against one asset opened once - much faster than one CLI invocation per edit for a multi-step workflow (e.g. splicing in a node).
              Blank lines and lines starting with '#' are skipped; a failing line is reported and skipped, the rest still run.
              With --save, an asset is saved only if no line was skipped; otherwise nothing is written and the exit code is 1.
              Double quotes group a value with spaces; write \" for a literal quote (e.g. a JSON string value).
              Inside quotes, \" before a space or the line end closes the quote, so a quoted path can end in \.
              Example opsfile line: set --export 3 --path Chains[0].PhysicsSettings.Damping --value 0.5
              Every ops line is checked before the asset is opened; an unknown op or option stops the run.

          uacli script --plan <planfile> [--jobs <n>] [--save] [--backup] --version <v> --usmap <path> [--game <g>]
              Many assets in one process: each plan line is "<asset><TAB><opsfile>". Assets run in parallel (--jobs, default
              one per CPU) and share one loaded usmap. Each asset's output prints as a block; exit 1 if any asset failed.

          uacli batch <file-or-folder> --ruleset <ruleset.json> [--apply] [--backup]
              Run a full RuleSet (the same JSON the app's batch-edit tab saves/loads: setValue/numericAdjust/replaceText/removeProperty/
              addTag/removeTag/replaceReference/duplicateElement rules over a search Scope) across one asset or every asset under a folder.
              A rule set with no rules is refused. Defaults to a dry-run preview; --apply actually writes. An asset that can't be opened prints SKIPPED; one whose edit or
              save fails prints FAILED (nothing of it is saved) and makes the run exit 1.

        Usmap store and game logs (switches go after the other arguments: a value-less switch before one would take it as its value).

          uacli usmap add <file.usmap> --game <rivals|ff7r|stellarblade> [--build <n>] [--force]
              Example: uacli usmap add "D:/Downloads/5.3.2-3939753+++depot_marvel+S10.5_release-Marvel.usmap" --game rivals
              Example: uacli usmap add D:/Downloads/StellarBlade.usmap --game stellarblade
              Copy a dumped usmap into the store (one folder per game, under %LOCALAPPDATA%\UAssetEditor\Mappings or the folder in
              UASSETEDITOR_MAPPINGS_DIR). The build comes from a Dumper-7 file name (the digits after the engine version's "-"), or
              --build (a name without it is then stored as "<build>-<name>"). With neither, it is stored as the game's one usmap
              without a build, for a game that is rarely patched; any usmap with a build counts as newer. The file must load as a
              usmap. Adding a build that is already stored, or a second usmap without one, needs --force. Run it after each dump:
              commands with --game then pick the newest build on their own.
              Rivals only: if the usmap in use is not the build the game last ran (read from its newest log), a warning says so.

          uacli usmap list [--game <rivals|ff7r|stellarblade>]
              Example: uacli usmap list --game rivals
              One line per stored usmap, highest build first, then one without a build: game, build ("-" for none), path (tab-separated).

          uacli usmap path --game <rivals|ff7r|stellarblade>
              Example: uacli to-unversioned mesh.uasset --game rivals --usmap "$(uacli usmap path --game rivals)"
              Print the newest stored usmap's path and nothing else; exit 1 with a message when there is none.

          uacli usmap diff --game <g> [--from-usmap <old.usmap>] [--usmap <new.usmap>]
              Example: uacli usmap diff --game rivals        (after adding a new build: what the patch changed)
              Classes and structs whose property layout differs: "CHANGED<TAB>name<TAB>old->new count", then "+ field=type" and
              "- field=type" lines; "REMOVED<TAB>name" for one the new usmap lacks. Counts (with added schemas) go to stderr.
              Without --usmap the new side is the newest stored build; without --from-usmap the old side is the stored build
              before it (the newest stored one when --usmap is outside the store).

          uacli usmap triage <file|folder|->... --game <g> [--from-usmap <old.usmap>] [--usmap <new.usmap>] [--jobs <n>]
              Example: uacli usmap triage D:/Mods/MyMod --game rivals        (after a patch: which assets need a rebuild)
              Opens every .uasset (folders searched recursively, "-" reads paths from stdin) under both usmaps, picked as for
              diff, and compares each export's properties. One line per asset: status, path, detail (tab-separated; the detail
              names each export that differs and how). When exports disagree, the first of these four statuses wins:
                NEW-FAILS  some export parses only under the old usmap
                MISREAD    both read some export, differently (detail: the first property that differs)
                OLD-FAILS  some export parses only under the new usmap (likely built for it already)
                BOTH-FAIL  the rest read the same, but some export parses under neither (often a Blueprint CDO), so is unchecked
                OK-SAME    both read it the same: the patch does not affect it
                TAGGED     versioned properties, read by name: no usmap change misreads them
                ERROR      could not be opened (e.g. no .uexp beside it); the run then exits 1
              Assets built for the old usmap that come out MISREAD or NEW-FAILS crash or misbehave in the patched game.

          uacli game-log [<log>] [--out <file>] [--summary] [--diff <other.log>] [--json]
              Example: uacli game-log --summary        (after a crash: engine build, mounted mods, crash block)
              Example: uacli game-log crashed.log --diff working.log        (mods only in the first are "- name", only in the second "+ name")
              Decode a Marvel Rivals log (they are encrypted) from %LOCALAPPDATA%\Marvel\Saved\Logs (on Linux, in
              the game's Proton prefix); without <log>, the newest one (named on stderr). Default: the decoded text, to stdout or --out. --summary: one "key: value" line per fact (engine,
              build, crashed, allies, enemies, hero ids loaded just before the crash, mod, error, crash). --diff: compare the mods
              mounted under ~mods. --json writes --summary or --diff as JSON, --out redirects any of them to a file.
              Records that fail to inflate and a log that stops early are reported on stderr.

        Pak/IoStore archive commands (mirror the app's Unpack/Pack/Convert dialogs and Repack). All take --aes <hex> for an encrypted pak.
        With --game rivals, --aes is the same key the IoStore containers use (the one --game rivals fills in): a Marvel Rivals pak
        is encrypted with that key's 4-byte words byte-reversed, and uacli does the reversal itself. Never type the reversed form.

          uacli pak-info <pak> [--aes <hex>]
              Print a .pak's mount point and format version.

          uacli pak-list <pak> [--aes <hex>] [--filter <substring>]
              List every entry in a .pak ('*' marks a .uasset).

          uacli unpack <pak> <destFolder> [--aes <hex>] [--filter <substring>] [--overwrite]
              Extract a .pak's entries to a loose folder - every entry, or only those whose path contains
              --filter. Always pass --filter when you want a few specific assets: a real game pak can be
              tens of GB and hundreds of thousands of entries, and the unfiltered run extracts all of it.
              Refuses, writing nothing, if an entry would replace an existing file, unless --overwrite.

          uacli pack <sourceFolder> <output> [--mount <point>] [--pak-version <v>] [--compression <name>] [--version <EngineVersion>] [--aes <hex>] [--overwrite]
              Build a new archive from a loose folder: a legacy .pak if <output> ends in ".pak" (--mount defaults to "../../../<folderName>/",
              --pak-version defaults to V11), or an IoStore .utoc/.ucas pair via retoc if it ends in ".utoc" (needs --version, a UE4.25+ engine version).
              Refuses an output inside the source folder, and one whose files exist (the .ucas, and for rivals the .pak, too) unless --overwrite.
              With --game rivals the .utoc output matches retoc-rivals' pack chunk for chunk, and these switches apply (after the positionals):
                --obfuscate                               encrypt the container's data blocks, as retoc-rivals --obfuscate does
                --kawaii-physics                          port legacy KawaiiPhysics anim nodes to the game's Chains layout (needs --usmap)
                --patch-default-hidden-mats               fill LODInfo.DefaultHiddenMaterials from the mesh's carrier data (needs --usmap)
                --default-hidden-material-bitmaps <list>  instead set them from masks, one per LOD (e.g. 0x5,0x1); with fewer masks
                                                          than LODs the last one repeats, and more masks than LODs is refused
              The patches run on a temporary copy; the source folder is never modified. Each patched asset prints one PATCHED line.

          uacli iostore-list <utoc> [--aes <hex>] [--filter <substring>]
              List every chunk path in a .utoc container via retoc. Use this to find the exact entry path 'to-legacy''s --filter expects.

          uacli to-legacy <utoc> <output> [--aes <hex>] [--filter <path1,path2,...>] [--layer original|modded] [--paks <dir>] [--no-paks-resolve] [--overwrite]
              Convert an IoStore .utoc to legacy format via retoc, into a loose folder or a .pak. Converts every entry by default, or
              only the comma-separated entry paths passed via --filter (e.g. to pull one specific asset out of a large shared chunk
              like pakchunkCharacter-Windows.utoc). Auto-resolves imports through the enclosing "Paks" folder when found; --paks
              names the game's Paks folder for a container outside it, such as a fresh build (pass --no-paks-resolve to convert
              with no wider context). --layer picks which version of <utoc>'s own overridden entries
              that resolution returns: "modded" (default) keeps <utoc>'s own edits; "original" discards them for the base game's
              vanilla content instead - useful for diffing a mod against what it actually changed. "modded" writes only the
              .ubulk/.uptnl files <utoc> ships: base-game bulk files of a package it replaces are removed (not possible for a .pak
              output, which warns instead). An existing .pak or a folder that already holds files is replaced only with
              --overwrite; a .pak output that is one of <utoc>'s own files is always refused, and so are --layer or --paks
              together with --no-paks-resolve.

          uacli repack <pak> <output.pak> [--ruleset <ruleset.json>] [--aes <hex>] [--overwrite]
              Rebuild a .pak, optionally applying a RuleSet's edits first (same JSON as 'batch') - the pak counterpart to editing a loose
              file in place. Never writes over the source pak, and refuses an existing output unless --overwrite. If any asset's edit
              fails, it prints FAILED and nothing is repacked; assets that can't be opened print SKIPPED and are packed unchanged.

        Nothing is written to disk unless --save/--apply is passed (or for a pak-* command, unconditionally, since packing/repacking/converting IS the write);
        --backup copies the original file first ("<file>.bak" for single-file commands: the state before this save), and on the first
        save also keeps "<file>.orig.bak", the state before any save, which later saves never replace.
        """);
}
