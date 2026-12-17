# StoneForge changes

## 1.0.1 — MSL fixes: native installs, settings and loot tables

### Fixes

- **StoneForge installs on the native branch with MSL packages in `mods`.** Any `.sml` there stopped the game data
  build, so StoneForge couldn't be installed or started. MSL packages are now skipped on the native branch, and the
  Mods window shows each one with why (they need the VM modbranch).
- **Every MSL mod's settings are in Settings > MODS.** With MSL Enhanced and standard MSL packages together, StoneForge
  runs them in two passes, and only the first pass's mods got settings there: the others' were dropped. The last pass
  now builds the tab from both.
- **MSL mods' sliders in Settings > MODS are readable.** A long label ran under the slider's value. Each slider's label
  now has its own line, with the slider under it.
- **MSL mods' loot tables work.** MSL hooks its loot into `o_chest_p`, which the game no longer has, so a package
  using `Msl.AddLootTable` failed to patch (in MSL's own launcher too). StoneForge now hooks chests (`o_chest`),
  containers and units where the game rolls their loot, and writes the tables MSL's scripts read
  (`loot_table.json`, `reference_table.json` beside data.win), with both passes' tables when MSL Enhanced and standard
  packages are mixed. Uninstalling removes them.
- **Mixed MSL Enhanced and standard packages that both add loot no longer stop patching.** The second pass added MSL's
  loot scripts again, because StoneForge looked for them under the wrong name.

## 1.0.0 — A settled API, new enemies and traders, safer installs

StoneForge 1.0 follows semantic versioning: a mod written for 1.0 keeps compiling and working on every 1.x. Minor
releases add things and patch releases fix them; only a major release (2.0) can change the API, and the auto-updater
announces those instead of installing them. Newer parts of the API are marked experimental (`SF0001`) and can still
change in a minor release. See *Compatibility and versions* in the docs for what's covered.

### Breaking changes for mods

- **Two `Instance`s of the same instance are equal however they were got**, by ID (`Instance.FromId`, `Persist`) or
  from the game (a hook's `self`), so one instance is one dictionary key. `Instance.Id` is public.
- **`Draw.Sprite` takes the same arguments for a sprite number as for a game `Sprite`:** frame, then x and y scale,
  colour and alpha. The number overload used to take scale first, so `Draw.Sprite(sprite, x, y, 2)` meant frame 2 for
  one and scale 2 for the other.
- **`GameObject.Instances` is now `AllInstances`.** Inside a `GameObject` subclass the property hid the static
  `Instances` class, so `Instances.All(...)` didn't compile there.
- **Some things that were public for StoneForge's own use are now internal:** `HookConflict` and `HookOverlap`, the
  static `Localization.Get` (StoneForge's own text: a mod's is `context.Localization.Get`), and `MainMenu` /
  `EscMenu.RestoreButtons`, which reset every mod's buttons. `RemoveTickable` stops only the calling mod's own, and
  `MapMarkers.CellSize` is a property instead of a constant.
- **Every registration can be undone.** `OnX` handlers, hooks (`Script.Before` / `After` / `Replace`, `CodeEvent`,
  `OnCode`, `OnScript`), `ContextMenus.Add`, `Traders.Sell`, `Localization.Bind` and dialogue topics return an
  `IDisposable`: disposing it removes just that one. `UIScreen` (from `UI.When`) is disposable too. A mod's are still
  all removed when it's switched off.
- **Handlers with several values take one event object**, so values can be added later without breaking mods:
  `Traders.OnBought` / `OnSold` (`TradeEvent`), `Traders.Buys` (`TradeOffer`), `Units.OnDied` (`DeathEvent`),
  `Inventory.OnEquipped` (`EquipEvent`), `Quests.OnProgress` (`QuestProgressEvent`), `Containers.OnItemAdded` /
  `OnItemRemoved` (`ContainerItemEvent`), `Doors.OnChanged` (`DoorEvent`) and `SaveSlots.OnInfoSaving`
  (`SaveInfoEvent`). `DialogueDefinition.OnClosed` takes the conversation alone: the reason is its `CloseReason`.
- **Menu buttons are handles.** `MainMenu` and `EscMenu`'s `AddButton` / `AddBefore` / `AddAfter` return a
  `MenuButton`: set its `Text`, anchor other buttons to it, dispose it to take it out. Anchoring to a button by its text
  and `RemoveButton(context, string)` are gone; the game's own buttons are still named by `VanillaButton`.
  `EscMenu.AddBefore` / `AddAfter` take translated (`Func<string>`) text too.
- **`Add` returns what it added** (`var blade = context.Items.Add(new Blade())`) for items, consumables, buffs, skills
  and objects. `Dialogues`, `Quests` and `Contracts` have `Add` in place of `Register`. `UnitTypes.Add(context, unit)`
  is gone: use `context.UnitTypes.Add`.
- **`context.X` has everything `X` has** for a mod's own content: `context.Traders.Open` and `Of`,
  `context.UnitTypes.Get<T>()` and `All`, `context.Items.Get<T>()`, `context.Skills.OnUsed` and the quest events.
- **`ModSkill.Cooldown`, `EnergyCost` and `Range` are `int?` with a protected setter.** The skill sets them in its
  constructor, as before; anyone can read them, and `null` means the game skill's value.
- **Experimental APIs** (`SF0001`): dialogue, your own units, traders, your own quests and contracts, `Units`' turn
  and grid helpers, `UnitEffects`, `CharacterLook` / `CharacterSprites`, `ContextMenus`, `Localization.Bind`, `Fx` /
  `Visual` / `Blackout` / `GameDialogs`, the larger UI controls, `Profiler`, `GmlScripts`, `context.Web` / `Clipboard`
  / `OpenUrl`, instance culling and `Steam`. In an editor, using one is an error until the mod's project has
  `<NoWarn>$(NoWarn);SF0001</NoWarn>`. The game compiles mods with them allowed, so no mod stops loading.

### New

- **New enemies and NPCs.** Mods can add their own kinds of unit: `ModEnemy` (enemies and animals) and `ModNpc`
  (people to talk to), each starting as one of the game's mob records under its own name, with its own stats
  (`SetStat("HP", 90)`), name and description (translatable), picture, corpse picture and extra skills.
  `context.UnitTypes.Add(...)` adds one, `Spawn(type, cell)` makes one, `TypeOf(unit)` / `Is(unit)` tell them apart,
  and `OnSpawned` / `OnLoaded` / `OnDied` react to them. An enemy's `SpawnChance` lets the game's own spawns of its
  base be one of these. They're saved with their place and load as themselves; with their mod gone they load as the
  game's, and become the mod's again when it's back.
- **Traders.** `context.Traders.Sell(item, count, at: trader => ...)` puts a mod's (or the game's) items in traders'
  stock each time they restock: saved, priced and sold as the game's own. `OnPrices` changes a trader's selling and
  buying prices as the game works them out, `Buys` decides what a trader will buy, and `OnBought` / `OnSold` report
  the player's trades with the gold that changed hands. `Trader` gives its name, its stock and its gold while its
  window is open; `OpenTrade(npc)` / `CloseTrade()` open and close trading, and a mod's `ModNpc` can be a trader too.
- **StoneForge in every language the game has.** The Mods window, settings, warnings and loading status are translated
  into Russian, Chinese, German, Spanish, French, Italian, Portuguese, Polish, Turkish, Japanese and Korean. These are
  machine translations for now: corrections are welcome.
- **Translated mod names and descriptions.** The Mods window shows `mod.name` and `mod.description` from a mod's
  `Localization\<language>.json` when it has them (even while it's switched off), and mod.json's otherwise.
- **Translated settings that follow the language.** A setting's label, tooltip and a choice's options can be keys in
  the mod's translation files. The settings page looks them up as it's shown, so changing the game's language changes
  them at once.
- **Much faster MSL patching.** Standard MSL now shares one decompile context per mod, as MSL Enhanced does: a full
  re-patch with a couple of MSL mods goes from about a quarter of an hour to a few minutes. MSL's result is kept in
  `dotnet\msl-cache` and reused while the MSL packages and the game are unchanged, so a C# mod's new hooks or a
  StoneForge update don't run MSL again.
- **Faster StoneForge rebuilds.** Mods' object events and the hook stubs now compile in one group each instead of one
  per event or script, which more than halves a rebuild for a mod with many hooks.

### Security and safety

- **The records of mods' items, units and buffs can't be lost to a bad write.** `mod_items.json`, `mod_units.json` and
  `mod_buffs.json` are written whole, with the last good copy kept as `.bak`. An unreadable one is set aside and its
  backup used, instead of being replaced by an empty one, which lost those mods' things in saves.
- **Sandboxed mods can't use `ds_map_secure_save` / `ds_map_secure_load`.** They read and write files, which mods
  only do through `context.Files`.
- **A mod can no longer give itself permissions or full access.** A sandboxed mod could rewrite its own `mod.json`
  (to `"trusted": true`, say) and get that on its next load without being asked. Now mods can't write or delete their
  own `mod.json`, code or libraries, and `mods.json` records what each mod was allowed with (`Granted`): a mod asking
  for more needs allowing again. Mods allowed by an older StoneForge keep what they ask for now.
- **Auto-updates are checked before they're installed**, against the SHA-256 GitHub lists for the release zip.
  Without a match, or with none listed, the update isn't installed.
- **The MSL sandbox no longer turns itself off.** If Windows won't run MSL's helper at low integrity, patching stops
  and says why, instead of running the packages with your full rights. `"Sandbox": false` in `msl-runtime.json` still
  runs them without it.
- **A stopped update can't leave StoneForge half installed.** Every file it replaces is backed up first and replaced
  whole, and the backup is put back if anything fails, or on the next start if the install was killed.
- **Uninstall can't lose the game's own data.win.** It reads data.win to tell whether it's StoneForge's, puts the
  game's copy back whole, and deletes that copy only afterwards. It also leaves less behind.
- **Patching StoneShard.exe can't leave it half-written.** It's patched as a copy and put in place once patched, and
  its backup is written whole.
- **From 1.0, auto-updates install within the same major version** (1.0.0 to 1.2.1). A new major version is only
  announced. A pre-release (1.0.0-rc.1) now updates to its release.

### Fixes

- **A failed game data rebuild no longer leaves `data.win.tmp` (about 160 MB) beside the game.**
- **A mod whose loading fails unexpectedly no longer leaves the loading screen up for good.** It's counted as not
  loaded, with why, and the other mods load.
- **Saves holding a removed mod's consumables load cleanly.** Before, each stack popped up the game's "no stats" box and
  had no weight or price. Now each is removed where it turns up, as weapons and armour already were.
- **Mods' consumables, skills and objects stay known** through a game update and through uninstalling, so saves holding
  them keep loading.
- **A mod's skill, consumable and object can share a key.** Before, one of them got no game object.
- **A switched-off mod is let go.** Its web replies no longer run after it's switched off (or reach its reloaded
  copy), and its code and data no longer stay in memory.
- **`UnitTypes.Spawn` no longer overwrites whoever is on the cell.** It uses the game's own check of the cell and makes
  nothing if it's taken. `Units.Create` still takes the cell as it is.
- **MSL Enhanced packages that replace textures work again.** MSL Enhanced 1.18 ships an UndertaleModLib that doesn't
  match its Magick.NET, so patching stopped at the first texture replacement. StoneForge now replaces textures itself.
- **A game folder with non-English characters in its path** no longer stops StoneForge at start.
- `Rooms.LoadSave` and `Rooms.StartNew` called before the title screen's "press any key" no longer crash the game.

## 0.9.18 — Hot reload, mod permissions, safer saves and asset replacement

- **Permissions for C# mods.** A mod can ask for specific ways out of StoneForge's sandbox in `mod.json`, instead of
  full access: `"permissions": ["network", "clipboard", "browser"]`. Like a trusted mod, it runs only once the player
  allows it in the Mods window, whose page says in plain words what it asks for. Then it can use `context.Web.Get` /
  `Post` (http and https, in the background, answered on the game's thread, 30 s and 8 MB at most),
  `context.Clipboard.Text`, and `context.OpenUrl`. Without the permission each refuses; a trusted mod has them all.

- **Saves remember their mods.** Every save keeps which mods it was made with (C# mods and MSL packages, with their
  versions). Loading one made with a mod that isn't running now keeps a backup of it (never deleted with the other
  backups), logs how many of that mod's things are in the save, and asks whether to go back to the main menu without
  saving, since saving without the mod can lose them for good. A mod at another version is noted in the log and the
  action log. Mods can read the same: `SaveMods.Loaded`, `SaveMods.Running`, `SaveMods.Compare`. (Taking a missing
  mod's things out of a save isn't done yet.)

- **Hot reload for mod developers.** With `"hotReload": true` in `dotnet\stoneforge.json`, a running mod whose files
  change - its C#, `mod.json`, `Assets` or `Localization` - is compiled again in the background and, if it compiles,
  switched off and on with the new code while you play (the mods that require it come back with it). If it doesn't
  compile, the running one is kept and the errors go to the log; either way the game's action log says so. A mod
  switched on that didn't compile when the game started is loaded as soon as it's fixed. Script
  hooks it newly declares, its GML and replaced sounds still need the game started again.

- **Mods can replace the game's own sprites and sounds, and use their own fonts** (`ModContext.Assets`), on par with
  MSL Enhanced's asset loaders.
  - **Sprites**, while the game runs, on both branches: `Assets.ReplaceSprite("s_name", "file.png")`, or simply a file
    `Assets\Replace\Sprites\s_name.png`, applied as the mod loads (a strip of the game's frame count, its origin
    kept). The game's picture comes back when the mod is switched off, and two mods replacing one sprite unwind in
    whatever order they're switched off.
  - **Sounds**: `Assets.Sound("click")` plays `Assets\Sounds\click.ogg`. To replace one of the game's sounds, put
    `Assets\Replace\Sounds\snd_name.ogg` in the mod: the patcher writes it into the game's audio group file (where
    nearly all of its sounds are), from the preserved original, and puts the original back when the file or the mod
    goes. Ogg for the game's compressed sounds, WAV for its uncompressed ones; mods switched off aren't included.
  - **Fonts**: `Assets.Font("font.ttf", 12)` and pixel fonts from a strip of glyphs (`Assets.SpriteFont`), released
    when the mod is switched off.
  - Not shaders: the game on Windows runs them compiled for Direct3D, which needs GameMaker's own shader compiler.

- **MSL mods are patched in StoneForge's own sandbox.** The helper that runs MSL and MSL Enhanced packages' code
  while patching now runs confined by Windows: in a job that allows it no other processes and caps its memory
  (16 GB), with no access to the clipboard or other programs' windows, and at low integrity, so it can write only
  its own work folder - not your files, the game's or Windows'. (It can still read them, and the network isn't cut
  off.) The patch log says what was applied, as `MSL sandbox: job limits on, low integrity on, Defender scan off`;
  where Windows refuses a restriction, patching goes on without it and the log says why. In
  `dotnet/msl-runtime.json`, `"Sandbox": false` turns it off for mods that need more, and `"SandboxMemoryLimitMB"`
  changes the cap. `"DefenderScan": true` (off by default) has Microsoft Defender scan each package before it runs;
  a detection stops patching, naming the package, and the game data isn't touched.

- **MSL Enhanced 1.18.** StoneForge now ships MSLE 1.18 for mods that need MSL Enhanced, with its Magick.NET
  security update and its fix for a decompiler quirk that could turn some loops into endless ones. Mods built for
  1.18 can use its new per-function compile fixes (`FixSelfMethodCalls`, `FixWithBlockMethodCalls` and the rest).
  An `EnhancedDirectory` in `dotnet/msl-runtime.json` may still name the earlier September 17 build. MSLE's own
  Sandbox and data.win backups belong to its launcher and aren't used: StoneForge runs MSL packages in its own
  helper, from its own preserved copy of the game's data.

## 0.9.17 — Long sessions, MSL mods and Chinese text

- **Fixed: Chinese and Japanese text ran off past its width** (#28) - tooltips worst, a whole sentence on one
  line off its frame. `Draw.TextWrapped` and `Draw.TextHeight` used the game's wrapping, which only breaks at spaces.
  In those two languages they now wrap as the game wraps its own hover texts (`scr_stringInsertLineBreaks`): between
  characters, never starting a line with closing punctuation or splitting a number. Other languages are unchanged.

- **Fixed: the game got slower and slower the longer it ran** (StoneshardMP #38), in single player too. Every game
  array or struct handed to C# was kept for the game under a name never used before. StoneForge's own UI passes do
  that several times a frame, and GameMaker keeps every struct member name it has ever seen, so its table of names
  grew all session and slowed everything that used it. Names are now reused as references are let go of.

- **Fixed: the game stopped at start with some MSL mods** ("Variable <unknown_object>.scr_stonemod_draw_gui not set
  before reading it", in `o_stonemod_gui`, #26 - with Firearms). One script in such a mod couldn't be read by the
  patcher's GML compiler, which then lost track of the game's functions, so StoneForge's own calls compiled as
  variable reads. The patcher now reads the functions a script at a time when that happens, skipping only the
  unreadable script (named in the patch log).

## 0.9.16 — Units.At fixed

- **Fixed: `Units.At` never found anyone** (StoneshardMP #48). It checked the position grid was a grid with
  GameMaker's type number for a stack, so it always answered that nobody stood on the cell. A Planar Exchange swap
  the host should have traded was refused, and a host's units were never moved off a cell another player stood on.

## 0.9.15 — Installation selection and fixes

- **Fixed: the log window froze after Ctrl+C > Close log window** (#22). The window now hides while its console
  connection stays alive until the game exits, so logging continues safely.

- **Fixed: snapping or removing a walking unit could leave invisible blocked tiles** (StoneshardMP #37). Clear its
  physical and reserved cells and update snapped grid coordinates, without clearing another live unit's cell.

- **Choose which installation to use.** When several game copies are found, the installer lists their storefronts
  and full paths. Duplicate folders appear once. Automated installs and API builds require an explicit folder when
  discovery is ambiguous.

- **Discover Epic and GOG installations.** The installer and API data generator read Epic launcher manifests and
  GOG registry entries from Galaxy or offline installers. **Epic and GOG runner compatibility remains unverified**;
  finding an installation does not guarantee that YYToolkit supports its executable. Launch and re-patching messages
  no longer assume Steam.

- **Fixed: Chinese, Japanese and Korean mod titles were missing characters.** Use the description font for those
  names in tabs, headings and buttons.

## 0.9.14 — Auto update

- **StoneForge can update itself.** Add `--update` to Steam's launch option (`... StoneForge.Patcher.exe" run --update
  %command%`). As the game starts, it checks GitHub for a newer release, at most once an hour, and installs it if it's
  the same minor version (0.9.x to a later 0.9.x). A new minor version can need mods updated, so it's only announced.
  If anything fails, the game starts with what's installed.

## 0.9.13 — Dialogue hooks without recompiling

- **Fixed: dialogue broke with StoneForge installed** (#21). To make a script hookable, the patcher recompiled the
  whole file the script is in. The game's DialogueFlow file holds dozens of functions, and recompiling it bound its
  calls between them differently. The hook's few instructions now go straight into the function as bytecode, and
  the rest of the file stays exactly as the game shipped it. The hotkey guard goes in the same way.

## 0.9.12 — MSL Enhanced mods first

- **Fixed: RogueShard (and other MSL Enhanced mods) failed beside standard MSL mods** ("GML Compile Error ...
  scr_contattack"). Run second, they read game data standard MSL had written, which decompiles differently from the
  game's own - their edits, written against the game's, no longer compiled. MSL Enhanced's packages now run first, on
  the game's own data, and standard MSL's after; the standard pass keeps MSL's one-time additions from the first
  (its own mods menu entries and credits aren't added).

## 0.9.11 — Mixed MSL passes fixed

- **Fixed: mixing standard and MSL Enhanced mods failed in the second pass** ("Cannot add the event Create_0 in
  o_msl_timer since it already exists"). MSL's one-time additions - its log objects, loot scripts, disclaimer room and
  mods menu - were added again on data the first pass had patched. A later pass now keeps the earlier one's and goes
  on; only the mods themselves are applied again. (A later pass's own loot tables aren't added: the log says so.)

## 0.9.10 — Standard and Enhanced MSL mods together

- **Fixed: a standard MSL mod failed beside one needing MSL Enhanced** ("Could not load type
  'ModShardLauncher.LocalizationWeaponText'" - katana with an MSLE mod). One package needing MSL Enhanced put every
  package on it, and MSL Enhanced lacks some of standard MSL's types. The packages now run in passes: those standard
  MSL can run first, on the game's data, then those needing MSL Enhanced on that output. `msl-runtime.json`'s Mode
  `enhanced` still puts them all on MSL Enhanced, in one pass.

## 0.9.9 — Removed units take their passive skills

- **Fixed: `Units.Remove` left the unit's passive skills behind.** It skips the unit's Destroy event, which is what
  destroys them; left, each reads its owner every turn, and the game stopped on the one that's gone ("REAL argument
  incorrect type undefined" in o_enemy_pass_hive - an orchard's beehive, removed from a StoneshardMP follower's game).
  They're destroyed with it now.

## 0.9.8 — Destroyed nested maps and lists

- **Fixed: `DsMap` / `DsList` read into a nested map or list the game had destroyed under its mark.** The game destroys
  some maps and lists it nests and leaves the key or slot marked as one. `IsMap` / `IsList` / `GetMap` / `GetList` now
  say no for those, and `AssignFrom` (and setting the key or slot) replaces them anew instead of copying into them -
  which was an error in the game inside the call ("Packet receive failed: SEHException ... DsMap.AssignFrom" in
  StoneshardMP, entering the caravan camp), leaving the game's error handling broken.

## 0.9.7 — Start-up without C# mods

- **Fixed: the game crashed on start with no C# mods** - an empty mods folder, or only .sml mods. With no mod folders
  to load, start-up counted as finished at once, and what waits for it (the check on unloaded mods' items, the report
  window) touched the game in its first frames, while the runner was still starting. Start-up now finishes past those
  frames, as it does with mods to load.

## 0.9.6 — Lost array references refused

- **A game array or struct the bridge no longer holds is refused, not passed on as undefined.** A mod's `GmArray` /
  `GmStruct` goes back to the game by an id the bridge keeps; one it had let go of reached the game as `undefined`, and
  a built-in given it - `array_get` - raised an error inside the mod's call ("array_get :: Index [1] out of range [0]").
  That left the game's own error handling broken: the next array access anywhere crashed the game (StoneshardMP's
  crashes on arriving where another player was). The call now fails with a `GameCallException` naming the lost
  reference, and the game is never called with it.
- `dotnet\bridge.log` says when the bridge drops the references it holds (its root, `global.__stoneforge_refs`, gone or
  replaced) and when a lost one is passed in, to track down why.

## 0.9.5 — Number settings

- **Number settings.** `context.Settings.Number(key, label, default, min, max)` is a whole number typed into a text
  box on the mod's page - digits only, kept between its min and max - for values typed exactly, like a port.
  `UITextBox.Accepts` lets any text box take only some characters (typed or pasted).

## 0.9.4 — Save backups

- **Save backups, for every game.** Before the game writes a save over an older one, or deletes one (its oldest, making
  room; one deleted in the save menu), that save is copied to `%LOCALAPPDATA%\StoneShard\StoneForge\save-backups\<character>\<time>_<save>`
  - the newest 20 per character, outside the game's own save folder so neither its save menu nor Steam Cloud sees
  them. A mod's bug or a crash mid-save can no longer take the last good save with it. A backup that fails is only
  logged. `SaveBackups.Keep` keeps a copy that is never deleted.

- **After a mod's error, the save comes first.** The first time any mod's handler throws in a game, the save being
  played (the last one made before it) is kept as a `before-error` backup, and the game asks whether to leave to the
  main menu without saving - the game may be off now, and a save would keep it. Once a game.

- `ModContext.Failed`: a mod is told the first time each of its handlers throws (where, and the exception), after
  StoneForge has logged it and shown its error box - to look after its players' data: warn them, keep a copy of their
  save. A Failed handler that throws is only logged.

## 0.9.3 — Long MSL patches are no longer cut off

- MSL patching no longer gives up after five minutes. Large packages can take an hour, so it now runs as long as the
  MSL helper keeps working (writing output or using CPU) and stops only if it makes no progress for five minutes. The
  patch console shows the elapsed and CPU time while it works quietly.
- The MSL helper now ends with the patcher: closing the patch console (or the patcher ending any other way) no longer
  leaves it running in the background.

## 0.9.2 — MSL Enhanced conflicts no longer block patching

- MSL Enhanced packages that replace the same resource no longer stop patching. As MSL Enhanced's own conflict dialog
  lets you continue with OK, the later package's version is used (packages load in filename order); the conflicts are
  listed in the patch console and `dotnet/msl-patch.log`. Missing required packages and load-order errors still stop it.
- An MSL package's page in the Mods window shows where it comes in the load order - "Loads 2nd of 3: mods loaded later
  win" - with how to change it in its tooltip.

## 0.9.1 — Bug reports, mod loading progress and unfocused UI

- Keep StoneForge UI visible when tabbed out, matching the game's UI. Release pending clicks and text input on focus loss, and retain empty-viewport and invalid-surface safeguards.

- Add an Escape-menu bug reporter for StoneForge and enabled C# mods with a `github` repository in mod.json. Submit titles, multiline descriptions, optional recent managed console logs, versions, OS and display details through BugDrop. Preserve drafts on errors and add persistent cooldown, duplicate and hourly/daily submission limits.

- Show the loading screen when enabling or reloading C# mods from the Mods window, including Enable all. Present each mod before loading it, report batch progress and failures, and return to the existing Mods window afterward.

## 0.9.0 — Dialogue editing, localization, quests and contracts

- Support MSL Enhanced packages using a bundled, separate runtime alongside standard MSL support.
- Add mod localization catalogs with live file refresh, language-change notifications, and localized Escape-menu controls.
- Add native NPC dialogue APIs and an in-game editor. Enable development for a mod from its Mods tab, then right-click NPC text or responses to edit text in place, add or remove responses, reorder options, restore original dialogue, and assign code triggers or conditions. Edits are saved per NPC in that mod's Dialogue folder.
- Preview localization for the whole dialogue window from its language dropdown. Keep edited templates and their dynamic text arguments live, and expose the active conversation to mods.
- Register static dialogue actions with `[DialogOption]` and conditions with `[DialogCondition]`. Conditions return `Hidden`, `Visible`, or `Enabled`; use these instead of `VisibleWhen` and `EnabledWhen`.
- Add custom saved quests, native dungeon contracts, and NPC dialogue integration for accepting jobs, handing over supplies, and claiming rewards.
- Restrict Dev controls to Steam accounts listed in a mod's `Contributors` array. Expose the same eligibility check as `ModContext.IsContributor`, and support the game's Steamworks extension when reading account identity.
- Fix borderless fullscreen UI scaling and mouse alignment. Refit open windows after resolution changes without rebuilding their controls, and check clipping render targets and lost surfaces.
- Reject release packaging with CI stub game data and rebuild the generated API when switching between stub and real game data.

- Align HUD drawing with full-window mouse coordinates so party-frame toggles and other HUD controls have matching hitboxes with frame margins and window offsets.

- Remove the redundant System.Drawing.Common package reference and its unused bundled notices, avoid copying the MSL helper twice during packaging, and document MSL's default metadata placeholder.

## 0.8.0 — MSL mod support

- **MSL mods are now supported alongside StoneForge mods on the VM modbranch.** Drop `.sml` packages directly into the game's `mods` folder; they are enabled by default and can be switched off in the Mods window. No separate ModShardLauncher installation is required. Only install packages you trust: they execute unrestricted C# while patching.

- Include applied MSL packages in loading-screen and main-menu mod counts. Separate mod details, description, status, warnings and MSL settings into labeled sections.
- Stream MSL helper output into the patching console, show preparation and saving stages, and report elapsed time during silent work; keep the full diagnostic log.
- Keep MSL parent scripts and their nested functions together before serialization, preventing invalid bytecode pointers when mods insert children ahead of their parent.
- Keep long tab names inside their buttons and scroll selected names with pauses at either end. Show MSL-provided names, authors, versions and descriptions; retain matching cached details for disabled packages.
- Include all pinned MSL DLLs in source checkouts, correct the launcher binary's source revision/checksum, and check/document the .NET 10 Windows Desktop Runtime required by the DLL-based helper.

- VM-only `.sml` packages appear in the Mods window with an unrestricted-code warning. Adding, changing, disabling or removing packages takes effect after restarting; MSL packages cannot be hot-reloaded and do not support the native branch.
- Bundled headless MSL 0.13.2.0 helper applies packages in filename order before StoneForge, using separate legacy dependencies. Package content hashes invalidate preparation; removing packages rebuilds from the preserved base. Failed helper runs do not replace game data.
- MSL launcher UI and scripting-server integrations are unsupported. Compatibility requires validation per mod and game version.

## 0.7.1 — Branding

- StoneForge's branding: the loading screen shows its splash art (logo and title) behind the progress bar, and
  the README its banner. The art is in `branding/`.
- On the native build a mod skill's icon gets its base icon's other events again (what some game skills check before
  they can be used, and what they show): the game skill's icon's events run in place of `o_skill_ico`'s for it.

## 0.7.0 — The game's native build

- **StoneForge starts on the game's native (YYC) branch - the first part of moving off the VM branch.** On the native
  build the game's GML is compiled into the exe, so nothing can be added as GML; StoneForge works with it instead:
  - The bridge finds every compiled `gml_*` function by name in the exe's own table of them, and tells the loader which
    build it's on (`Game.IsNative`). Bridge API version 6.
  - **Any script can be hooked**, by detouring its compiled function: no `[assembly: HookScript]`, no patching, no
    restart. Before and after hooks, replacing a call, `CallOriginal` and conflicts work as they do on the VM build.
  - The patcher adds the loader's objects to the native `data.win` with no code: each runs its events from a parent of
    the game's (`o_stonemod_gui` under `o_cursorController`, `o_stonemod_hud` under `o_disclaimer`,
    `o_stonemod_modal` under `o_presset_town_encounter`), and the loader hooks those events for its own instances. So
    the Draw GUI and HUD passes, mod windows and Escape on them all work there.
  - The UI's scaling and clipping are done in C# on both builds (they were GML).
  - Everything else the loader did in GML now works there too:
    - **Mods' game objects** are added with no code under their parent, or under the game's unused `o_GMLiveDebug` if
      they have none, and each C# event is hooked on the nearest ancestor that has it. An event that no ancestor has
      can't run there, and the log says which.
    - **Items, consumables and skills** are defined into the game's tables by C# (`scr_stonemod_item_define`,
      `_consum_define`, `_item_give`, `_item_sprite`, `_skill_define` and `_skill_category_setup` are gone, on both
      builds). On the native build, mod skills' Create events and their page's layout run in C# too, using the game's
      own `new` for its skill points. A mod skill's icon there doesn't get its base icon's other events.
    - **Buffs and visual effects** run their parents' events, hooked for them. An effect played once is removed as its
      animation ends.
    - **Combat damage** (`Combat.Damage`) is C# on both builds, through the game's `o_damage_dealer`.
    - **Game hotkeys** are held off while a mod's text box is typed in. The bridge detours the game's key checks, so
      nothing crosses into C# for them.
  - **A mod with GML of its own isn't loaded** on the native build, and its page says why.
  - **Installing works there as it does on the VM branch**: `install`, `run` and `uninstall` back up, patch and put back
    the native exe and data.win, and the game data step adds only the code-less objects.
  - Building StoneForge against the native build's data works too: its API is still generated from the VM build's data
    (the native data has no GML to read it from), using the last VM dump kept in `%LOCALAPPDATA%\StoneForge\GameData`.
- **Mods can need other mods, and use them.** In mod.json, `"requires": ["othermod"]` names mods that must be there, and `"after": ["othermod"]` names mods to load after if they're there. Mods still load in folder order, except that each one waits for the mods it names.
  - A mod whose required mod isn't running is switched off, and that's saved for the next start. The log and its page in the Mods window say which mod it needs and why it isn't running: not installed, didn't load, switched off, or not allowed yet. It comes back on when that mod is switched on. Switching it on yourself switches on what it requires, or it goes back off and says why. Requires that form a loop are refused. An "after" that forms a loop is ignored, with a warning.
  - A mod is compiled against the mods it requires, so it can use their public types as its own. It's loaded with the copy of each that is running.
  - Switching off a required mod switches off the mods that require it too, and they come back when it's switched on again. Switching on a mod switches on what it requires. Both are saved for the next start.
  - The Mods window shows what a mod requires. It warns on a mod's page when other running mods require it and would be switched off with it, and it says when a mod was switched off along with one it requires. It refreshes as mods switch on and off.
- **`context.Mods`: find another running mod.** `Get("othermod")` returns its mod class as an `IStoneMod`, or `Get<OtherMod>("othermod")` returns it as its own type, from a mod you require. `Get<T>()` finds one by its class. There are also `IsLoaded`, `Manifest(id)` and `All`, the mods loaded so far, in load order. `ModManifest` has `Requires` and `After`.
- **`ModData`: a mod's own values in what the game keeps, under keys only that mod uses**, so two mods' `"kills"` are two values and neither touches the game's. `item.ModData(context)["kills"]` on an `InventoryItem`, `Item` or `GroundItem` (in the item's data: kept and saved with it wherever it goes), `SaveData.ModData(context)` (saved with the game), and `instance.ModData(context)` (variables on any instance). It has `Has`, `Remove`, `Keys` (the mod's own) and `GameKey` ("mymod:kills" in a map, "mymod__kills" as a variable). `SetData` with a hand-made prefix still works.
- **A loot table takes any number of items.** The game's roll reads nine item slots. With those taken,
  `LootTable.Add` now puts an item in one of StoneForge's own, kept in the table's row as `slot10` onward, where the
  game doesn't read. StoneForge rolls them just after the game's own roll (an after-hook on scr_loot_from_tables), by
  the same script, for the same container and tier: nine at a time, from a copy of the table with those in its nine
  slots and no equipment. Chances, counts, kinds, tags, gold and drop-once items all go as for the game's own slots.
  `Add` never fails now (it returned null once nine were taken). `Slots` lists the extra slots after the game's nine,
  and `LootSlot.IsExtra` tells which is which.
- **Hook conflicts aren't silent any more.** When two mods' before hooks both replace the same call, StoneForge logs
  it once, naming both mods and the script or code entry, and shows it on both mods' pages in the Mods window. That's a
  script both replace (the game's code is skipped and the later hook's result is used) or a code entry both skip. It's
  found as it happens: a hook that only sometimes replaces isn't a conflict until it does. A mod's own hooks never
  conflict with each other.
- **Hook order: when a hook runs among every mod's on the same call.** It's an `order` number, lower first, then load
  order within the same number. It's an optional last parameter on `Script.Before` / `After` / `Replace`, on code
  events' `Before` / `After`, and on `ModContext.OnScript` / `OnCode`. `HookOrder` names some values: `First` (-200),
  `Early` (-100), `Normal` (0, the default), `Late` (100) and `Last` (200). Any number between works too, such as
  `HookOrder.Late + 10` for just after the Late ones. A mod that must have the last word on a script hooks it `Last`
  (its result's the one used), and one that only watches hooks it `First`.
- **Where mods might conflict, before they do.** Two or more mods with before hooks on the same script or code entry at
  the same `HookOrder` (so which runs first is only load order) are logged once the mods have loaded, a line for each
  pair of mods ("Possible hook conflicts"). Each mod's page in the Mods window gets a Possible Conflicts section at the
  bottom, under its settings and only when there's something in it. It has a line for each other mod: yellow for calls
  both replaced, grey for calls both hook at the same order. The tooltips list the calls, so the page isn't flooded.
  Moving a hook to another order ends it.
- **`LootTables`: the game's loot tables**, what containers in the world roll as they're first opened (its `drop_table`). `Names`, `Get(name)`, and `Edit(context, name, table => ...)` / `EditAll(context, which, ...)`, which wait for the game to load its tables when called from a mod's Load. A `LootTable` has nine `Slots` (an item, a kind of item such as "gem", or several to choose from, with a chance, a count range and tags) and five `EquipmentSlots` (kinds, tags, rarities, a durability range and a chance), read and set, `Clear()`ed, or filled with `Add("wine", 33, 1, 2)` / `Add(myConsumable, ...)`. Changes last for the rest of the game's run. `Containers.SetLootTable(chest, key, tier)` and `LootTableOf(chest)` choose the table a container rolls from, before it's first opened.

## 0.6.0 — Events, containers and crash reports

- **Fixed: `Game.CallBuiltin` with a name that isn't a built-in function crashed the game.** For a script's name, YYToolkit fetches the script as it looks the name up, and that faults on this GameMaker version. The bridge checks the name with the game's own lookup first (once a name): one that isn't a built-in is a `GameCallException` ("no built-in function named ...: a script's name? Game.CallScript"). Putting an item in a closed container hit it (`ds_map_clone` is one of the game's scripts).
- **More events:**
  - `Player.OnDying(() => bool)`: the player is about to die, before the game's death. Return true to stop it; bringing them back is the mod's. `Player.OnLevelUp(level)`: a level-up in play, not a level a save loads with.
  - **`Inventory`: what the player carries** (the items the player's inventory owns, worn and in hand included, as the game's save counts them): `Items()`, with `OnAdded(item)`, `OnRemoved(item)` and `OnEquipped(item, on)`, compared once a frame so every way an item comes or goes counts. A game loaded starts afresh. An `InventoryItem` has its `Slot`, `Name`, `IsEquipped`, `Stack` and `Owner`. What's in a bag isn't in it: a bag's contents are saved in the bag while it's closed (`Containers`).
  - `Skills.OnUsed(cast)`: any skill used, the player's or a unit's, the game's or a mod's, after its energy is spent and its cooldown started. Not the plain actions that are skills in name only (moving, throwing, crafting...).
  - **`Containers`**: chests, barrels and the like in the world, and the player's bags. A container holds its items three ways, as the game keeps them: not at all until first opened (its loot rolled then, from a seed of its place), as item slots in its window while open, and saved in it while closed. `Open()` and `IsOpen`, `OnOpened(open)` and `OnClosed(container)`, `OnItemAdded` / `OnItemRemoved(open, item)` while it's open, `HasBeenOpened`, and a closed one's items read and set in the game's own save format (`ContentsJson`, `SetContents`; setting a never-opened one's makes them all it has, instead of rolling). Items are put in and taken out as the game does: `Containers.AddItem(container, name, stack, quality)` and `RemoveItem(container, name, count)` for one open or closed (a closed one's saved as the game's save does, put in its first free cell as it opens; a never-opened one stays unopened, its loot rolled as it first opens and the items joining it then), `OpenContainer.Add` / `Remove`, and `Inventory.Add` / `Remove` for the player. Names are those of `Items.Give`: one of the game's items by its o_inv_ name less "o_inv_" ("wine"), or a weapon or armour by its name. An item that doesn't fit in an open one is dropped on the ground, as the game does. A mod's own items go in by type or instance: `Inventory.Add<MyBlade>()`, `Containers.AddItem<MyBlade>(chest)`, `RemoveItem<MyBlade>`, `OpenContainer.Add<MyBlade>()`, and `Add(myConsumable, stack)` / `Remove(myConsumable, count)` (`AddItem` / `RemoveItem` for containers) for consumables. `Items.Get<T>()` is the mod item of a type that was added. Each item has its own data, kept and saved with it wherever it goes: an `InventoryItem` has `Durability` (settable), `MaxDurability`, `DurabilityPercent`, `Quality`, `IsIdentified` (settable), and `Data(key)` / `SetData(key, value)` for a mod's own values (name them for the mod: `"mymod:kills"`). Every `Add` takes a `setup` that sets an item's values as it's made, a closed container's before it's saved: `Containers.AddItem<MyBlade>(chest, setup: blade => blade.Durability = 50)`. An `OpenContainer` has its `Window`, the `Container` it belongs to and its `Items()`.
  - **`Quests`**: `IsStarted`, `IsCompleted` and `IsFailed`, and `OnStarted(quest)`, `OnProgress(quest, task, value)`, `OnCompleted(quest)` and `OnFailed(quest)`, told only when something changed. The patcher makes the quest scripts hookable itself.
- **Fixed: a hooked script run as an instance on its way out failed.** The game runs some scripts as an instance in its own Destroy event (a thrown item's world turn, say), when it already counts the instance gone. Calling the game's own script for the after hooks, and `Script.CallOriginal`, looked the instance up by id and threw. That paused the mod after a few throws: for StoneshardMP, the other players lost the game. The original is called with the very instance the game lent for the call now.
- **YYToolkit's console window ("YYToolkit Log") no longer opens with the game.** It opens only on request: a file named `yytoolkit-console.on` in the game's `dotnet` folder. `YYToolkit.log` in the game folder is written either way. (Part of `lib\YYToolkit\stoneforge.patch`.)
- **Fixed: every GML error crashed the game instead of showing its error.** YYToolkit's hook on GameMaker's error function walks the game's scripts to name its stack trace, and that walk faults on this GameMaker version, before anything is logged. StoneForge's YYToolkit is built with a patch now (`lib\YYToolkit\stoneforge.patch`, shipped in `LICENSES`) that leaves the names out: a GML error shows the game's own error message (the script and what went wrong), and YYToolkit.log gets the details.
- `WorldMap.Save()` writes the world map's fog and paper into the save data, as the game's save does. The save data holds them as of the last save otherwise (a new world's not at all), so call it before handing the save data to anything that will load it.
- **Events for what happens in the game**, each registered as `Area.OnSomething(context, handler)` like `ContextMenus.OnOpen`: a mod's handlers go with it, and an exception in one is that mod's.
  - `Doors.OnChanged(door, open)`: a door starts opening or closing, whoever does it (the player, NPCs and enemies, the game's scripts, `Doors.SetOpen`). Crypt doors too.
  - `Rooms.OnEntered(room)`, on the room's first frame, once its instances are set up; `Rooms.OnLeaving(room)`, as the game leaves it. A dungeon's floors count, since each is the same room started again.
  - `Turns.OnTurn()`: a world turn has passed (`scr_global_turn`).
  - `Locations.OnSaved(preset)`: the game has saved the place the player is leaving.
  - `GroundItems.OnAdded(item)`, on the frame after it's made, and `GroundItems.OnRemoved(item)`, while it can still be read: an item comes onto the ground in play (dropped, thrown, a kill's loot, a mod's) or leaves it (picked up, destroyed). Not the items a place has as it loads.
  - `Units.OnSpawned(unit)`, on the frame after it's made; `Units.OnDied(unit, killer)`, before it's destroyed (its loot and corpse to come), with its last attacker. Not the units a place has as it loads.
  - `Combat.OnAttack(attack)` for every attack resolved (hit, crit, block, dodge, fumble, its damage dealt) and `Combat.OnHit(attack)` for those that strike. The `Attack` keeps its attacker and target by id.
  - `SaveData.OnLoaded(save)`, once a save has been read, before the game sets itself up from it; `SaveData.OnSaving(save)`, before one is written, when a mod can still change the save data.
  - The patcher makes `scr_global_turn`, `scr_slotLoad` and `scr_slotSaveUpdate` hookable itself for these: no `[assembly: HookScript]` needed.
- **`MapMarkers`: the markers players put on the world map.** `All()` reads them, whether the map is open or closed: the save's list, or the open map's own markers. `Set(markers)` makes them those, `Add` and `Remove` change one. With the map open, its markers are made again on the spot, as the game places one. A `MapMarker` is its sprite's name, which image, and its `Position` in world-map pixels (`MapMarkers.CellSize`, 52 to a cell), with the `Tile` it's on. `MapMarkers.Sprites` are the 12 the map's menu offers. `MapMarkers.OnPlaced(context, marker => ...)` and `OnRemoved` run as the player places a marker on the map or takes one off (right-clicking it, or placing another over it), after the change; not for markers a mod sets.
- **Crash windows with stack traces.**
  - **The game crashes:** a window shows the GML that was running (innermost first, each code entry with the instance running it), the game's own GML call stack (each script and line, from `debug_get_callstack`) and the native stack (module and offset). The full report goes to `dotnet\crash-report.txt`, with the last 512 code entries the game ran. The bridge traces code entries as they start and end for this, always on and cheap.
  - **C# crashes the game** (an exception nothing caught): a window shows its stack trace, and it's written to the same report.
  - **A mod's handler throws** (StoneForge catches it and the game goes on): a window shows its stack trace, the first time for each mod and place, without stopping the game. A mod that keeps failing is paused as before.
  - `"errorWindows": false` in `dotnet\stoneforge.json` turns the C# windows off. The game's own crash window always shows.
- `Units.ReturnToTurns(units)` gives units back their own turns - their AI on, and in the player's list of units to run each turn again - after another game ran them (`RemoveFromTurns`). Their references to units that are gone (a target they fought meanwhile) are cleared first.
- **Fixed: a room instance handed to the game while its pointer was lent (a callback's `self`) went as that pointer, not its id.** The game kept it as given: `Factions.Join(self)` put a raw pointer in the faction's list of units. Once the instance was destroyed, a unit looking through that list for enemies read freed memory and the game crashed, and `Factions.Leave` by id never found it to take it out. A room instance always goes as its id now, as the game's own code keeps one; only a struct or the global scope goes as its pointer.
- **Fixed: a crash after `Units.Remove`.** Other units still named the removed one as their target (or as who last hit them...), and their AI read it once it was gone. `Remove` clears those references now. It also takes the unit out of its faction's list, as o_unit's Destroy event (which `Remove` skips) does: the units hostile to that faction looked for enemies there and read the removed unit once it was gone.
- **`Doors`: the doors in a room that open and close** (the game's o_door_parent and its kinds). `Doors.All()` finds them (off-screen ones too with `includeCulled`), `IsOpen` and `IsLocked` read them, and `SetOpen(door, open)` opens or closes one as the game does - its own animation, sound and noise, its collision following - unlocking a locked one it opens unless `unlock: false`. The ways out of a place (an entrance, stairs, a map edge), which were `Doors`, are `Exits` now.
- **`Cell` and `Point` instead of `(x, y)` tuples.** A `Cell` is a cell of the room's grid (`X`, `Y`), with its `Center` and `Corner` as `Point`s, `DistanceTo` (the game's tile distance, diagonals counting one), `IsNextTo`, `Neighbours`, `Offset` and `+` / `-`; `Cell.At(x, y)` is the cell a room position is in, and `Cell.Size` its 26 pixels. A `Point` is a position or offset in pixels, with `DistanceTo` and `+` / `-` / `*`. Both deconstruct (`var (x, y) = cell`).
  - `Units`, `Mouse.Cell`, `Player.WalkTo` and `Exits.Nearest` take and give them, in place of `(int X, int Y)` tuples and `x, y` pairs. `Units.CellSize`, `CellOf(position)` and `PositionOf(cell)` are gone: `Cell.Size`, `Cell.At` and `Center`.
  - **Changed from 0.4.0:** `WorldMap.PlayerCell` is a `WorldTile?` (the world map's cells are `WorldTile`s), `Draw.SpriteOrigin` a `Point`, and a `LookLayer`'s `SpriteOrigin` / `MaskOrigin` `Point`s. A mod comparing them with a tuple (`== (12, 7)`) compares with a `WorldTile` / `Point` instead; deconstructing them still works.
- **`"stoneforge": "latest"` for a mod in development.** In mod.json, it means the mod is built against StoneForge
  as it is now. Any StoneForge loads it; the version check is skipped, and the log says "development build". Its
  release names the StoneForge it was built against. `ModManifest.InDevelopment` tells which a mod is.
- **`Units`: the room's units on the game's grid.**
  - `CellOf(unit)` gives the cell it stands on, and `At(cell)` who stands there (the game's position grid).
  - `CanTake(unit, cell)` checks a unit may take a cell. `Move(unit, cell)` moves it as its own movement does, through the collision grid, the position grid and a big unit's extra cells. `NearestFreeCell(unit, cell)` finds the nearest free cell.
  - `Remove(unit)` takes a unit out quietly, with no loot or corpse, together with the effects on it. `Create(obj, x, y)` spawns one as the game does. `SetRecord(unit, "Caravan Dummy")` gives it a mob record.
  - Also `IsPlayer`, `EndTurn(unit)`, and the player's list of units to run each turn (`TurnsCount`, `RemoveFromTurns`).
- **`UnitEffects`: the game's effects on any unit.**
  - `On(unit)` lists them as `GameEffect`s: name, object, turns left, whether shown, whether harmful.
  - `Create(effect, target, turns, owner, stage)` and `Refresh(...)` put one on as the game does, with immunities and fortitude.
  - `Has`, `IconOf`, and `RemoveAll(unit)`, which takes them all off before a unit goes without its Destroy event. Left behind, they crash the game.
- **`Player`: the player's character.**
  - `Attribute(name)` (scr_atr), `Level`, `HealthCap` / `EnergyCap` (its thresholds), `InCombat`, and `IsHuntedBy(unit)`.
  - `GiveXp(xp, killed)` gives XP as the game does, logged as a kill. `KillXp(unit)` is what a unit's death is worth.
  - `WalkTo(cell)` walks there as a click does, and `CrossAreaEdge()` crosses into the next area. `AddStat` and `ChangePsyche` change its stats and psyche.
- **Combat:** `Combat.Attack(attacker, target, forced)` (scr_attack), `Combat.Hit(target, amount, source)` (plain damage), `DamageShare` / `AddDamageShare` (a unit's damage list, for kills), and `Factions.Join` / `Leave`.
- **`Draw`:** `Circle`, `Triangle`, `Line`, `SpriteExt` (scale, angle, tint, alpha), `Text` in a `GameFont` (`Default` or `Digits`), `PlainText` (the current font with a shadow, for the world), `SpriteExists` / `SpriteName` / `SpriteOrigin`, and `Frame(..., alpha)`.
- **`Blackout`:** the screen held black, with a line of text, until `Hide()` or the next room change.
- **`GameDialogs.Confirm(context, text, onYes, onNo)`:** the game's own confirmation panel asking a mod's question. Yes runs C#.
- **`Journal`** (its task lists, `AddTask` / `RemoveTask`, the diary page), **`Contracts.Delete` / `DeleteQuestItems`**, **`ActionsLog.NameOf` / `Write`**, **`Steam.PersonaName`**, **`Exits.Nearest` / `Use`** (ways out, used as a click), and **`Turns.PassWorld` / `RunUnits`** (the game's turns, run by hand).
- **Smaller additions:**
  - `Instance.Of(value)`: the instance a reference or id names.
  - `Instances.Count` and `Instances.Nearest`, by object index.
  - `WorldTile.SetDungeonValue` / `SetDungeonMap` / `SetDungeonList`, and `WorldMap.DungeonFloor`.
  - `Locations.TagAt` and `Locations.Exists`.
  - `SaveData.Save(kind)` runs the game's save step, and `SaveData.WriteTo(save)` writes the save data over a save.
  - `Gm.IrandomRange`.
- `Rooms.ToMainMenu(save: true)` runs the game's own Save and Exit (scr_smoothSaveExit), so a mod hooking it sees it.
- `Mouse.Unit` uses `Units.At`.

- **`Mouse` in the world, and what it's over.** Alongside its screen position, buttons and wheel:
  - `Mouse.WorldX` / `WorldY` are the mouse in the room's coordinates (the game's mouse_x / mouse_y, its camera taken into account), and `Mouse.Cell` the grid cell under it (`Mouse.World` and `Mouse.Position` give the room and screen positions as a `Point`).
  - `Mouse.Unit` is the unit standing on that cell, as the game finds who stands where (its position grid): an enemy, an NPC, the player, another mod's unit. It's none for an empty cell or off the room.
  - `Mouse.OverGameUI` (any of the game's shown GUI elements under it), `OverModUI` (any mod's UI, as of the last frame drawn) and `OverUI` (either), and `Mouse.HasFocus` (the game's window has the focus).
  - `Mouse.ClickedWorld(button)`: pressed this frame on the world, in the focused window and not on any UI - a click meant for the world, as the game takes one to move or attack.
  - The HUD layer's check for the game's UI drawn over it is the same code now.

## 0.5.0 — Menus, the HUD and the profiler

- **Main build workflow:** every push to main is packaged on the Stoneshard runner as the rolling `main-latest` pre-release (`StoneForge-main.zip`), so mods' CI can check their pushes against StoneForge's latest API.
- **`ContextMenus`: the game's right-click menus.** `ContextMenus.OnOpen(context, menu => ...)` runs as any menu opens, with its options as the game made them: `menu.Target` is what was right-clicked, `menu.Items` its options (each a key - the game's "Attack", "Talk", "Explore"... -, its text, whether it can be clicked and its hover hint), and `Add`, `Remove`, `SetText` and `SetEnabled` change them. A menu left with no options is closed, and one that grows is sized again as the game sizes it.
  - `ContextMenus.Add(context, text, appliesTo, onClick)` adds an option to the menus of the instances `appliesTo` picks. A mod's option runs its C# on what the menu's for when clicked (not while greyed out), then the menu closes as for the game's own.
  - StoneForge makes scr_create_context_menu hookable itself; a mod needs no `[assembly: HookScript]`.
- **A HUD layer for mod UI: `ModUI.Hud` and `ModContext.DrawHud`.** Drawn with the game's HUD, under its windows (inventory, map, Esc menu) and its bottom panel, and hidden when its HUD is (its UI turned off, a cutscene). `ModUI.When(active, UILayer.Hud)` puts a screen of your own there. A HUD element only has the mouse where none of the game's UI drawn over it is under it.
  - It's drawn in the game's own Draw pass, at the HUD's depth: the game draws its UI there, by depth, laid out from its visible GUI container, so the game's windows draw over it. (Draw GUI comes after all of that, so mods' `Gui` layer stays over everything.) Mods draw in the same UI coordinates as on the `Gui` layer.
  - The patcher adds o_stonemod_hud, whose Draw event the loader hooks; no GML of its own.
- **`EscMenu`: the in-game Esc menu's buttons, as `MainMenu` is the main menu's.** `EscButton` names the game's (Resume, Load Game, Message Log, Settings, Exit, Save and Exit, and Exit Game, to the desktop).
  - `EscMenu.AddButton` / `AddBefore` / `AddAfter` add a mod's button or one of the game's: above the exit by default, or by a button's name, its shown text or another mod's button.
  - `ClearButtons`, `RestoreButtons` and `UndoChanges` (just this mod's changes since it loaded) work as on the main menu.
  - The menu starts each time as the game makes it there (Load Game only with saves outside permadeath, Exit in place of Save and Exit where the game can't save). The mods' calls apply to that, laid out and centred as the game lays it out, and a change shows at once, open or not. The game's buttons are made as it makes them, sounds and all.
- **Removing the game's buttons:** `MainMenu.RemoveButton` and `EscMenu.RemoveButton`, by button or by name. A name that isn't there yet (another mod's button, added later) is taken out when it comes. `MainMenu.UndoChanges` too.
- The bridge reads and writes the engine's built-in variables (`x`, `image_index`, `alarm[n]`, an instance's id...) through their accessors, found once per name, rather than YYToolkit's `GetBuiltin` / `SetBuiltin`, which look the name up on every call. Alarm reads and writes went from about 18 µs to 14 µs; the rest is the engine's own alarm accessor.
- The reliability probe times calls into the game by kind (`LIVE SPEED`): built-ins, instance and global variables, alarms, and scripts unhooked and hooked each way.
- **No more patcher window behind the game.** The patcher was a console program. Started by Steam's launch option (`run %command%`), it waits for the game so Steam sees it playing, and its console window stayed open the whole time. It's a windowed program now, and that wait is unseen. Its console opens only when there's something to show (patching again after a game update, an error): in the terminal it was started from, as `Install StoneForge.cmd`'s, or else in a window of its own.
- `Time.Set` / `Time.Advance` only work the time of day out again (the time controller's user event 4) when it has changed. A mod keeping the clock in step every few frames no longer runs the event each time.
- **Profiler: where the frame goes.** **Ctrl+Shift+P** shows an overlay with the frame rate, the worst frame, and each mod's time per frame. Mods are listed slowest first, with the total of their code and their slowest parts: average and worst over the last second, and how many times each ran.
  - StoneForge times every mod handler itself: `Tick`, frame and Draw GUI handlers, script hooks (before and after), code hooks, and so a mod's objects' events. Its own UI (mod screens and windows) is listed under StoneForge.
  - `Profiler.Measure(context, "name", work)` (or with a result) times a part of a mod's own, listed under it.
  - `Profiler.Timings`, `Fps` and `WorstFrameMs` give the last second's numbers to code; `Profiler.Visible` switches it.
  - Nothing is timed while the overlay is off.
- **Fix: `DsMap.FromJson` (and `DsList.FromJson`) read JSON written by .NET.**
  - System.Text.Json escapes characters that matter in HTML (an apostrophe, `<`, `>`, `&`, `+`) as backslash-u codes by default, and the game's json_decode gives up on some of them. A save with a dungeon named "Bernarhof's Cenotaph", passed through `JsonNode`, didn't decode at all.
  - The text is now handed to the game with its characters as they are; numbers keep their exact text.
- **`CharacterLook`: a character's appearance**, as the game composites the player's sprite from it (scr_playerSpriteUpdate): its layers - body, head, hair, each piece of equipment worn - each a sprite at an offset, clipped and masked, over a frame grid. For companions, mannequins, or another player drawn in your game.
  - `CharacterLook.OfPlayer()` reads the player's (null before there's a character). `ToJson()` / `FromJson()` carry it elsewhere: sprite ids are the same in every game from the same game data. Each `LookLayer` has its `Values` (the compositor's: `Sprite`, `Frame`, `Mask`...) and the origins its sprite and mask had where the look was read.
  - `look.Build()` makes another character's sprites from it with the game's own compositor, so they look exactly as the player's would. Each layer's sprite sits at its read origins while it composites - equipment's origins are set per wearer at run time, so another game's copy may sit differently - then the player's globals and origins are put back. Call it in a Draw event (it draws to surfaces). Null if the look's body sprite isn't in this game.
  - `CharacterSprites` are the five sprites the player is drawn with: `Normal`, `Blinking`, `FlashNegative` / `FlashPositive` (its hit flash), `Mask`, and `For(flash, blinking)` picks one as o_player does. `Dispose()` deletes them.
- Tests: a fake for the game's sprites (origins, deletes).

## 0.4.0 — The world, saves and screens

- **`Rooms`: moving between screens** as the game does (scr_smoothRoomChange): a fade to black, the room changer's events in the game's order, then the next room. Each returns false, doing nothing, while another room change is under way (`Rooms.IsChanging`) or when it isn't the screen for it. `Rooms.Current`, `CurrentName` and `InMainMenu` say where the game is.
  - `Rooms.Change(room)` (by index or name) goes to another room of the game being played, as a door does: the room being left is saved first so it's as it was when the player comes back (`saveLocation: false` skips that), through black unless `fade: false`.
  - `Rooms.ToMainMenu()` goes back to the main menu as the Esc menu's Exit does, without saving. With `save: true` it does what Save and Exit does: the room is saved, then an exit save is made.
  - `Rooms.LoadSave(save)` loads a `SaveFile` as the save menu does, from the main menu or from a game (which is left without saving). False if the save isn't on disk or isn't valid.
  - `Rooms.StartNew()` starts a new adventure from the main menu as its button does, with the world map generated afresh; `prologue: true` starts the prologue, and `permadeath` sets the mode.
- Tests: the fake game's scripts keep one index per name across tests, as the game's calls cache them. The fake room answers `instance_exists` for an object index when asked to, and test globals set from C# can be kept.
- **`SaveData`: the save data of the game being played** (global.saveDataMap), the live map the game writes to disk as it saves. `SaveData.Sections` names its sections, `SaveData.CharacterSections` the character's (characterDataMap, characterStatsDataMap, skillsDataMap, inventoryDataList, scrollsDataList, locationsFogDataMap) and `SaveData.WorldSections` the rest. `Section(name)` / `SectionList(name)` give one. `SaveData.ToJson()` is the whole save as the game encodes it, `ToJson(sections)` just those, and `CharacterJson()` the character's without the world they're in. `SaveData.ModMap(key)` is a map of a mod's own in the save data, saved and loaded with it; the game's section names are refused.
- **`SaveSlots`: the saves on disk**, as the save menu shows them. `SaveSlots.All` lists the character folders newest first, `Current` / `CurrentSave` are the game being played (null for a character never saved), and `Get(name)` finds one by name. A `SaveSlot` has its `Number`, `Info` (its character.map: `CharacterName`, `IsPermadeath`, `IsPrologue`, `SavedAt` in local time (the game keeps UTC), any value by key) and `Saves` (`SaveFile`s with their `Kind` - Manual, Auto, Exit - and `Info`: `IsValid`, the character, `LocationTitleKey`, `Avatar`, `SavedAt`). All read through the game's own scripts.
  - `SaveSlots.OnInfoSaving(context, (slot, info) => ...)` runs as the game writes a folder's info each time it saves: what a mod adds to `info` is kept with the folder and read back from `slot.Info`. StoneForge makes scr_slotMapSave hookable itself.
  - `SaveSlots.SetTitle(context, slot => ...)` gives a folder a header of the mod's own in the save menu, numbered and styled as the game does its own ("FailMelon, Friend (1)"); null keeps the game's.
- **`GroundItems`: items lying on the ground.** `GroundItems.All()` is every item on the ground in the room (o_loot and its children), the off-screen ones too unless `includeCulled: false`. A `GroundItem` has `X` / `Y`, `ObjectName` ("o_loot_wine", "o_weapon_loot" for every weapon and armour), `IsOnGround`, and `IsStatic` for one placed with the location rather than dropped or found there.
  - `item.ToJson()` (or `Save()`, a `DsMap` copy) is its saved state in the game's own format, as a location's save keeps it (scr_locationRoomEntityLootSaveDataGet): its object or weapon, where it lies, stack, charge and item data. Null for a static item, which the game doesn't save. `GroundItems.Create(json)` makes it back as loading a location does, where it lay with no hop onto a neighbouring tile, or returns null if the game can't make it.
  - `GroundItems.Spawn(name, x, y)` puts a new item on that cell: one of the game's items by its o_inv_ name less "o_inv_" ("wine"), or a weapon or armour by its name (the game's or a mod's) at a `quality`. It lies where it's put; with `hop: true` it's tossed onto a free neighbouring tile, as the game drops loot.
  - `item.Flight` is its hop while it's in the air (`InFlight`), an `ItemFlight`: where it is, the tile it's landing on, its speeds, gravity, drawn height and spin, with `ToJson()` / `FromJson()`. `item.Fly(flight)` puts another item in the air the same way, and the game's own step flies it along the same arc and lands it on the same tile, with its sound and dust. `item.Land()` cuts a hop short.
  - An off-screen (culled) item is woken for the moment to be read or changed, then put back.
- **`Locations`: what's dead, taken, opened and moved in each place.** The game's saved state of its locations (locationsRoomsDataMap): `Locations.Get(tag)` / `At(x, y)` is a location ("12_7", its world-map cell), with its rooms (`Rooms`, `Room(tag)`: "r_global" outdoors, "r_dungeon_<floor>", a building's room name), and each room its presets (`Presets`, `Preset(tag)`). `Locations.Here` is the location and room the player is in. A location is saved as the player leaves it, so the one they're in is written over then.
  - A `LocationPreset` has its `Flags`, `HasSaveData`, `EntitiesJson` and `Entities` (a copy as a `DsMap`: mobsMap, npcMap, lootMap, containersMap... each with its "static" and "dynamic" entities), `SetEntities`, `Delete`, and `Export()` as a `LocationState`.
  - `LocationFlags` are what spawns afresh on the next visit, by the game's names (Mobs, Npc, Corpses, LootRoom, LootDrop, ..., Insects): a set flag makes the loader ignore that kind's saved entities and spawn new ones, then clears it. `SetFlags` / `UnsetFlags` / `ResetFlags` on a preset, and `SetFlags` on a whole room or location, go through the game's scripts, a flag at a time as it sets them.
  - `LocationState` is a saved state as plain data, with `ToJson()` / `FromJson()` keeping the tags' types (the game's key 3 isn't "3"). `Locations.Store(state)` puts one back where the game keeps it, making the location, room and preset if they're new, and refuses entities that aren't JSON the game can read back.
- **`WorldMap`: the world map.** `WorldMap.PlayerCell` is the cell the player is on, `WorldMap.Floor` the dungeon floor (0 on the surface), and `WorldMap.Place` where they are as one string, the same in every game for the same spot: the room, "#f<floor>" in a dungeon and "@x_y", the cell ("r_globalmap_forest#f2@12_7"). Neighbouring cells and a dungeon's floors are built in the same room, so the room alone can't tell them apart. `WorldMap.Available` is false on the main menu and in the prologue, which has a map of its own (`WorldMap.InPrologue`).
  - `WorldMap.Tile(x, y)` (or `WorldMap.Here`) is a cell. `tile["key"]` reads its saved value over the one the map generated, as the game does; `Get(key, TileLayer.Saved / Generated)` reads just one, and `Saved` / `Generated` are the maps themselves. Setting a value sets the saved one, through the game's scr_globaltile_set. `tile.Location` is the location's key ("Osbrook").
  - `tile.Seeds`: the seeds its areas are built from - `Layout`, `Growth`, `Mobs`, `Preset`, `Containers`, `Trade` - -1 until the cell's been visited, -2 when it's to be rolled again (a respawn).
  - `tile.Dungeon` (null for a cell without one): its values, `GetMap` / `GetList` for the nested ones (saved floor graphs, which rooms dropped what, its levels), and `SetMap` / `SetList`. Writes go through the game's scr_globaltile_dungeon_set scripts, so anything hooking them sees them.
- **`Time`: the game's clock.** `Time.Now` is what time it is in the world, a `GameTime` (months, days 0-29, hours, minutes, seconds), with `Time.Timestamp` (minutes since the calendar began, as the game's scr_timeGetTimestamp), `Time.OfDay` and `Time.Turns` (turns completed). `Time.IsFrozen` says when the game holds time still (the Black Tablet's ritual). `Time.Available` says whether there's a clock at all: a game loaded or begun.
  - `Time.Advance(minutes)` lets time pass as play does (scr_timePartsUpdate): minute by minute, with the game's every-minute, hour, day and month effects - upkeep, villages restocking, dungeons resetting, contracts' deadlines. It runs as the player, as play runs it in the player's turn: some of those effects need an instance, so with no player it throws.
  - `Time.Set(time)` jumps there at once (scr_timeSet): nothing in between happens.
  - After either, the time of day is brought up to date: the time controller only works it out when a room starts, so NPCs would otherwise keep the old one (working at night, a lantern in the day) until the next room.
  - `TimeOfDay` is the game's: Morning 6:00-11:59, Day 12:00-18:59, Evening 19:00-22:59, Night 23:00-5:59. `GameTime` has `OfDay`, `DayFraction` and `FromTimestamp`, and throws for a moment outside the calendar.
- **Game values as JSON.** `GmValue.ToJsonNode()` and `GmValue.FromJsonNode(node)` convert between game values and System.Text.Json nodes: a number, true/false, text, undefined as null, and arrays and structs as `JsonArray` / `JsonObject` with everything in them, at any depth. `GmArray.ToJsonNode()` / `GmStruct.ToJsonNode()` give the typed node, and `GmArray.FromJsonNode(JsonArray)` / `GmStruct.FromJsonNode(JsonObject)` make new ones in the game.
  - Written value by value, as `DsList` writes its JSON, not through the game's json_stringify, so the result is always JSON. JSON has no way to write some things, so they become null: NaN and infinity, and a method (it reaches C# as a struct). An instance is written as its id, what the game's functions take. A struct that contains itself throws. A struct reached twice side by side is written twice.
  - `GmArray.ToJson()` / `GmStruct.ToJson()` go through it too, so numbers are written as JSON writes them (`3`, not the game's `3.0`). `GmArray.FromJson` / `GmStruct.FromJson` read the text first and return null if it isn't the right JSON, rather than handing it to the game's json_parse.
  - `DsList.ToJsonNode()` and `DsMap.ToJsonNode()` are public. A NaN in a list is written as null too, which JSON has no other way to write.
  - **Mods can use System.Text.Json's nodes**: the sandbox now references System.Text.Json and allows `JsonNode`, `JsonArray`, `JsonObject` and `JsonValue` (and `JsonValueKind`, `JsonException` and the options their methods default to). Not `JsonSerializer`, which makes objects of any type by reflection, nor the generic `JsonValue.Create<T>`, which writes any object by reflection: a plain value has its own `Create` overload.
- **`Game.IsBusy`:** whether the game is mid-way through something a mod shouldn't step into: a room change, a fade, a dialogue or a cutscene. **`Game.IsCutscene`:** the game's own check (scr_is_cutscene), run as the player, as it needs to be. It reads the instance's object_index and fails with none. Both are false with no player, except that a room change on the main menu still counts as busy.
- **Script hooks after the call:** `Scripts.x.After(context, call => ...)` (or `OnScript(name, after: ...)`) runs once the game's call is done, with what it returned in `call.Result`. Set it to change what the caller gets.
  - The loader makes the call itself, with the call's own self, other and arguments. That's the game's version, or a before handler's replacement, which after handlers then follow. Several mods' after handlers share that one call.
- **Functions defined inside another script's file can be hooked**, e.g. Gwynel's house cutscene steps (`scr_rewards_find_guinnel_1`... in scr_rewards_find_guinnel) or the vineyard thief's wine check (in scr_npc_lines_mannshire_satellites). `[assembly: HookScript(...)]` on one now hooks it in the file that defines it. Before, the patcher said it "can't be hooked".
- `CallOriginal` skips the hooks for its own call only. It used to turn the script's hooks off for the whole call, so the calls it made in turn (a recursive one included) weren't hooked either.
- **Seeded random:** `Game.WithSeed(seed, action)` (or `WithSeed(seed, () => value)`) runs code with the game's random generator seeded, so its irandom, random, choose... draw the same numbers every time, in every game. Then the generator carries on.
  - GameMaker can't save where its generator is: `random_get_seed` gives only the seed it started from, so setting that back replays the numbers already drawn. Instead the seed to carry on with is drawn from the generator first. A random game stays random, a seeded one stays the same everywhere, and nothing repeats. This also holds when the code throws, and when calls are nested.
  - Any whole number works as a seed; it's brought into GameMaker's range (0 to 2^31 - 2) the same way everywhere.
- **ds_maps and ds_lists in C#.** The game keeps almost everything in ds_maps (saves, characters, contracts...). `GmValue.AsDsMap` / `AsDsList` (or `DsMap.From` / `DsList.From`) gives the one a number names, null if there's none; `DsMap.Create()` / `DsList.Create()` makes one.
  - `DsMap`: `map[key]` (get and set), `Get(key, fallback)`, `Has`, `Remove`, `Keys`, `Count`. `DsList`: `list[i]` (get and set), `Count`, `Add`, `RemoveAt`, `Clear`.
  - Nested maps and lists: `IsMap` / `IsList`, `GetMap` / `GetList`, and `AddMap` / `AddList`, which mark them as owned (as `ds_map_add_map` / `ds_list_mark_as_map`). Setting or removing a slot that holds a nested one destroys it, and the slot loses its mark. (The game's own ds_map_delete and ds_list_delete don't: the nested one is left behind, owned by nothing.)
  - `ToJson()`, and `DsMap.FromJson` / `DsList.FromJson`, which return null for text that isn't JSON. The game's json_decode makes a map out of it instead.
  - `AssignFrom(source)` copies another map or list into this one in place, because the game holds references to its maps. Nested maps and lists are copied into the ones already there, at any depth. Keys the source lacks are removed, and a list is cut to the source's length. A slot whose kind changes (plain value, map or list) is destroyed and made anew. Nothing nested is shared with the source.

## 0.3.0 — Game values and off-screen instances

- **A hook on a script that isn't hookable fails at once.** A mod's `Scripts.x.Before(...)` or `OnScript("x", ...)` on a script the game data doesn't hook would never be called, so it throws. The mod's `Load` fails, in the log and on its Mods page, with the attribute to add: `[assembly: HookScript(nameof(Scripts.x))]`.
  - The patcher records the scripts it made hookable (the loader's, and every mod's `[assembly: HookScript]`) in `dotnet\stoneforge-hooks.txt`, which the loader checks against. The game data is rebuilt once to write it.
  - StoneForge's own scripts aren't checked, and neither is anything without that file (an older install).
- **Arrays and structs in C#.** A GameMaker array or struct now reaches C# as itself - `GmValue.AsArray` (`GmArray`) or `AsStruct` (`GmStruct`) - from a built-in's or script's result, an instance or global variable, or a hooked script's arguments. It's the game's own value, by reference: changes through it change the game's, and passing it back passes that one.
  - `GmArray`: `Length`, `array[i]` (get and set), `Push`, `Insert`, `Delete`, `ToArray()`; a new one with `GmArray.Create(length, fill)`, `GmArray.From(values)` or `GmArray.FromJson(text)`.
  - `GmStruct`: `strukt["name"]` (get and set), `Has`, `Remove`, `Names`, `Count`; a new one with `GmStruct.Create()` or `GmStruct.FromJson(text)`.
  - Both have `ToJson()`, and compare equal when they're the same game value.
  - Kept alive for the game's garbage collector while C# holds them (the bridge roots them in a global struct, `__stoneforge_refs`), and let go of once C# doesn't (or at once with `Dispose()`).
  - **Breaking:** an array used to arrive as its text (a string), and a struct as a temporary `Instance`.
  - The native bridge's API is version 3: install the matching StoneForge.Bridge.dll and loader together.
- **Alarms from C#:** `instance.Alarm[n]` (or a typed instance's `Alarm[n]`) reads and sets GameMaker's `alarm[0]` to `alarm[11]` - steps until it goes off, -1 when it's off - through the engine's own accessor. An index outside 0-11 throws.
  - The native bridge's API is version 4 (`GetVarAt` / `SetVarAt`: an element of an instance's indexed engine variable).
- **Off-screen instances.** The game culls what's off screen (ground loot, decorations...): o_cullingController deactivates it into its `deactivatedInstancesList`, where GameMaker's `with` and `instance_exists` don't see it.
  - `Instances.All(obj, includeCulled: true)` lists those too, with the active ones (an object's children as well). There are overloads by `GameObjectId`, object index or a mod's own `GameObject`, and typed (`All<T>`). Every instance listed is kept by its id.
  - `instance.IsCulled`: off screen and deactivated, still in the world. `instance.IsGone`: really left it (destroyed, picked up), where `Exists` is also false for one that's only culled.
  - `instance.Destroy(runDestroyEvent = true)` destroys an instance culled or not. A culled one is first taken out of the controller's list, its cached `deactivatedInstancesListSize` kept in step, and activated: destroyed where it was, the controller would read a destroyed instance. Nothing happens to one already gone.
  - A culled instance's built-ins (`x`, `object_index`, alarms...) can be read: the native bridge finds its pointer by id among the room's deactivated instances (the engine's own id lookup only has the active ones), and `Get` gives undefined if it can't be found. Its own variables can't be read (`Get` gives undefined) or set (`Set` throws) until it's back on screen, so keep a mod's data about it by its id.
  - `Instances.All<T>(obj)` now keeps its instances by id rather than by a pointer only good in the current callback, so the list can be held.
  - What's culled comes from the native bridge in one walk of the room's deactivated instances, which gives every one's id and object type. There can be hundreds or thousands after a room change (decorations too), and they're read once per frame. `IsCulled` is then a lookup, and `All` asks about each object type once. The controller's list is only searched to take one out of it (`Destroy`). The bridge's API is version 5 (`InactiveInstances`): install the matching StoneForge.Bridge.dll and loader together.
- The patcher reads its own GML by the system's path separator. Installed deep enough for Windows' long-path form, it failed to read `GML\Items/...`.
- **Breaking: windows reworked to work with any frame.**
  - `UIWindow` is now only the window: open/close, Escape, the dimmed screen and input blocking as before, a frame and a close button.
    - The frame is any sprite (`FrameSprite`; the game's version for the resolution unless `AdaptiveSprite` is off), drawn at its size. Or 9-sliced to `FrameWidth` x `FrameHeight` with `Slice` borders, or a plain panel with no sprite.
    - `Content` is the frame less `ContentInsets`, emptied and sized on each open; everything goes there.
    - `CloseButton` is an element you can move or hide. `Title` has `TitleX`/`TitleY`, and `DimBackground` turns the dimming off.
    - `OnFit()` adjusts insets and positions for the resolution.
  - No tabs, page or button slots any more. They're layout pieces usable anywhere:
    - `UITabStrip`: a column (scrolling when full) or a row of `UITab`s, with `TabOpened` and any tab sprite. `UITab.Window` becomes `UITab.Strip`.
    - `UIButtonRow`: any number of buttons spread across its width, or packed left/right. For frames with button places drawn in, `Positions` sets them and `Pin(button, n)` keeps a button in one.
    - `UIScrollArea`, as before.
  - `UISettingsWindow` is the Settings-menu look built from those pieces: `Tabs`, `Page`, `Buttons`, `SetTabs`, `OnTabOpened`, and `AddButton(text)` / `AddCloseButton()` with no slot number. Its buttons sit in the four places its frame sprite has drawn for them, filling from the left, with Close in the last; more than four are spread along the row. The Mods window uses it.
  - `Draw.SpriteNineSlice` and `UIInsets` are new.
- Main menu layout:
  - `MainMenu.AddBefore` / `AddAfter(context, anchor, text, onClick)` place a button relative to any button. The anchor is a game button (`VanillaButton.Play`, or the names `"Play"`/`"Start"`, `"Settings"`, `"Credits"`, `"Exit"`), the text shown on a button (in the game's language), or another mod's button text.
  - The game's own buttons are added the same way: `AddButton(context, VanillaButton.Exit)`, `AddBefore` / `AddAfter(context, anchor, VanillaButton.Settings)`. One already in the menu is moved.
  - `MainMenu.ClearButtons(context)` empties the menu: the game's buttons and every mod's added so far.
  - `VanillaButton` has every button of the game's menu screens: Play, Settings, Credits, Exit, Continue, NewGame, LoadGame, Prologue, Adventure and Back. They can be named with or without spaces ("New Game").
    - Each one does what it does in the game, with the game's text in its language.
    - Each is greyed out as the game's is: Continue when the last save can't be loaded (left out if there's none), New Game at 10 characters, Load Game with no saves.
  - Back is the game's Back. It goes back one menu, as the game's goes back a screen: the last `ClearButtons` and everything after it are undone, then the game makes the main list again. So mods' menus nest.
  - `MainMenu.RestoreButtons(context)` puts it back as it was at startup: the game's buttons and what every mod did while loading.
  - The menu is laid out from every loaded mod's calls in load order. A change shows at once (the main list is rebuilt the next frame), or when a window over the menu closes. An anchor that isn't there yet is waited for, then falls back to above Exit (or last). A mod switched off takes its changes with it.
  - `AddButton(context, text, onClick)` still adds above Exit, or last if Exit isn't there.

## 0.2.0 — GameObject release

- **Breaking:** the generated enum of the game's objects is now `GameObjectId` (`GameObjectId.o_player`), not `GameObject`. That name is the base class of a mod's own objects.
- Game objects of a mod's own: `class Ghost : GameObject { public Ghost() : base("ghost", "o_enemy") { } }`, added with `context.Objects.Add`.
  - The patcher gives the game `o_<modid>__<key>` as a child of the named game object (or of none). It has Create, Destroy, Clean Up, the three Steps, Draw Begin/Draw/Draw End/Draw GUI, 12 alarms, 16 user events and the mouse's left/right presses and enter/leave.
  - Each event runs the parent's event, then the C# override (`OnCreate`, `OnStep`, `OnDraw`, `OnAlarm(self, n)`...). Destroy and Clean Up run the C# first, and `ReplacesDraw` draws in place of the parent's Draw. Without a parent's Draw, Draw falls back to `draw_self()`.
  - `Sprite`, `Persistent` and `Visible` are set when the game runs. `Create(x, y, depth)` makes an instance, and `Instances` lists them.
  - Instances are destroyed when the mod is switched off. Objects are remembered in `dotnet\stoneforge-objects.txt`, like consumables and skills, so saves with them still load.
- `Game.CallBuiltinUnrestricted(name, self, other, args)` calls any GameMaker built-in, including the ones `CallBuiltin` refuses (`steam_`, `network_`, files). Trusted mods only: the sandbox refuses it.
- Trusted mods: `"trusted": true` in mod.json gives a mod full access. Its own DLLs (any `.dll` in its folder outside `bin`/`obj`) are referenced and loaded with it, read into memory so they can be replaced while the game runs, and native DLLs load from its folder. It compiles against the whole framework, and the sandbox check and the unsafe-code ban are skipped. It doesn't run until the player allows it: the Mods window shows a red warning, ticking Enabled allows it, "Enable all" never does, and the allowances are kept in `dotnet\mods.json` (`Allowed`). For mods that need what the sandbox refuses, such as networking.
- Passive skills: `ModPassive`, always on once learnt with an ability point, on the same tabs as a mod's active skills (same `Tab`, `Group`, requirements and icon as `ModSkill`; both now share `ModSkillBase`). `Set(BuffStat.CRT, 5)` adds to the character's stats the way the game's passives do, so it shows in the character sheet. `OnAttack`, `OnHit`, `OnKill`, `OnAttacked` and `OnHitTaken` react to the player's weapon attacks and to attacks on the player. `IsLearnt` reports whether the player has it. The patcher gives each one an `o_pass_skill_<key>` object, a child of the game's `o_skill_passive`. A passive can be a requirement for another skill (`RequireSkill(passive)`), and game passives can be required by id (`"conduit"`).
- A mod skill's `Group` can be one of the game's skills-menu sections: `SkillGroup.Weaponry`, `Utility` or `Sorcery`, matched by English name or by the name shown in the game's language. Its tabs then go into that section after the game's own tabs, instead of under a second header of the same name. Other groups still get their own header after the game's, and group names are matched without case.
- `Combat.Damage(target, DamageType.Shock, 12, source)`: damage dealt as the game deals it, through its own damage calculation (its `o_damage_dealer`). The target's protection, armour piercing and resistances apply, the number shows over the target and the combat log records it. With a source, the hit is the source's: who attacked, crimes, kills. Several kinds can be dealt in one hit. `DamageOptions` sets armour piercing, logging and the name in the log. It returns the damage actually done.
- Damage types are classes. The game's 13 are generated from its data (`StoneForge.GameDamageTypes.Shock`..., with `DamageType.Shock` shortcuts and `DamageType.GameTypes`): DataDump writes `damage_types.tsv`, the `<X>_Damage` variables from `scr_damage_init` that have an `<X>_Resistance`. A mod makes its own kind by inheriting one (`class Lightning : Shock`). That kind is dealt as the game's, with its own `Name`, `Modify` (bonuses, its own resistance) and `OnDealt`. `Pure` (the game's `scr_pure_damage`) is the base for kinds the game has no resistance for.
- GML bindings are now a `public static partial class Gml`, generated as one tidily formatted file per GML file (`Add.gml` gives `Add.g.cs`) plus a shared `Gml.g.cs`. A mod can add its own members with a `partial class Gml` of its own.

## 0.1.0 — Initial public release

- C# source mods with manifests, version checks, in-game management and reload support.
- Context APIs for custom items, consumables, buffs, skills, UI and game hooks, with namespaced content IDs.
- Mod-owned GML scripts with generated C# bindings and an explicit in-game warning for GML mods.
- Native game bridge and direct game-data patching without MSL, using pinned UndertaleModLib 0.9.2.0 and Underanalyzer libraries.
- .NET 10 runtime projects, installer/uninstaller and release packaging. Source generators target netstandard2.0 for editor compatibility.
- Game metadata generated from the developer's local Stoneshard installation; game data is not distributed with the source.
- Separate [ExampleMod repository](https://github.com/StoneForgeTeam/ExampleMod) with sample code and assets.

### Known limitations

- Requires Stoneshard's Windows VM modbranch. GML changes require a game restart.
- The ExampleMod reload audit can report a retained assembly. Reload is not yet verified to release all previous mod assemblies.
- Full gameplay, custom skill casting and save/load coverage remains incomplete.
