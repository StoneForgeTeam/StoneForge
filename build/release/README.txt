StoneForge {VERSION} - C# mods for Stoneshard
=============================================

StoneForge lets Stoneshard load mods written in C#. Mods are plain C# source in the game's mods folder; StoneForge
compiles and checks them when the game starts (only what's safe for a mod is allowed), and you can switch them on
and off from the Mods button on the main menu.


Requirements
------------
- Windows, and Stoneshard (Steam), on its default (native) branch or the VM modbranch. Mods with GML of their own
  and MSL packages need the VM modbranch: on the native branch they don't run. This release is tested with
  Stoneshard 0.9.4.25; a game update can need a StoneForge update.
- The .NET 10 Windows Desktop Runtime (x64): https://dotnet.microsoft.com/download/dotnet/10.0
  Choose Windows Desktop Runtime for MSL packages. The base .NET Runtime supports ordinary StoneForge mods only.
  (The installer tells you if it's missing.)


Installing
----------
1. Close Stoneshard.
2. Run "Install StoneForge.cmd". It finds Stoneshard through Steam, Epic or GOG (or asks for its folder), copies StoneForge in,
   and sets the game up. Your game's own files are kept, so it can all be undone.
3. Start Stoneshard as usual. The main menu has a Mods button.

Installing a newer StoneForge the same way updates it.

If several copies are found, choose from a numbered list showing each storefront and full folder path. Enter M for
another folder, or 0 to cancel. A folder supplied on the command line, or running the patcher installed inside a game,
selects that copy directly. Automated installs must specify a folder if multiple copies are found.

Epic and GOG installation discovery is available, but their runner compatibility is not yet verified. GOG discovery
reads Windows registry entries from Galaxy or offline installers. Install into the correct copy and start it through
its usual launcher or shortcut, keeping the game's own exe, data.win and extension DLLs together. The Steam %command%
launch options below do not apply to Epic or GOG. After a game update or file verification, reinstall StoneForge if
the launcher has restored the original executable.


Mods
----
Each mod is a folder in Stoneshard's mods folder (<Stoneshard>\mods\<Mod>\) holding its .cs files, and its pictures
(and, if it has one, an icon.png) in an Assets folder inside it. Mods load when the game starts; the Mods
window switches them on and off at once.

MSL packages (VM modbranch only): put .sml files directly in mods, then start the game. Packages are enabled by
default and execute unrestricted C#: only install ones you trust. The Mods window shows their details and warning;
untick Enabled to disable a package on the next start. The bundled MSL 0.13.2.0
helper patches them before StoneForge; no separate launcher is needed. These packages cannot be hot-reloaded.
MSL launcher UI and scripting-server integrations are unsupported. Patch failures are logged in dotnet\msl-patch.log.

MSL Enhanced 1.18 by Tbonex28b (https://www.nexusmods.com/stoneshard/mods/103) is included in dotnet\msle. To override its location, set EnhancedDirectory in
dotnet\msl-runtime.json to its extracted folder. Example:
    { "Mode": "auto", "EnhancedDirectory": "msle" }
Enhanced format/API requirements are detected automatically. Set Mode to enhanced to force that runtime, or
standard to force the bundled regular MSL. Optional PackageOrder lists .sml filenames to run first, in order.
Enhanced dependencies/order/resource conflicts stop preparation and are explained in the patch log.
Audio, font and shader-file changes are staged with game data; originals are preserved in dotnet\msl-audio-base
and restored on removal/uninstall. Keep those originals until restoration. Applied Enhanced packages show [MSLE].
Enhanced build provenance and licence are in LICENSES\MSLE-SOURCE.md and LICENSES\MSLE-GPL-3.0.txt.

Writing mods: https://github.com/StoneForgeTeam/StoneForgeDocs


Save backups
------------
Before the game writes a save over an older one, or deletes one, StoneForge copies it to
%LOCALAPPDATA%\StoneShard\StoneForge\save-backups\<character>\<time>_<save> (the newest 20 per character). Your saves are in
%LOCALAPPDATA%\StoneShard\characters_v1\<character>\<save>. To restore a backup, close the game and copy its folder into
its character's folder there, renamed to the save's own name (autosave_1), replacing the one that went wrong.
After a mod's error, StoneForge also keeps the save being played (before-error_..., never deleted) and asks whether
to leave to the main menu without saving.


Steam updates
-------------
Game updates and Steam's "Verify integrity of game files" put the game's own StoneShard.exe back, which turns
StoneForge off until you install it again. To have it put back automatically, set Stoneshard's launch options in
Steam (right-click Stoneshard > Properties > General > Launch options) to:

    "<Stoneshard>\dotnet\patcher\StoneForge.Patcher.exe" run %command%

(The installer prints this line with your game's folder filled in.)

To also keep StoneForge up to date, add --update before %command%:

    "<Stoneshard>\dotnet\patcher\StoneForge.Patcher.exe" run --update %command%

As the game starts, it checks GitHub for a newer release (at most once an hour) and installs it if it's the same
major version (1.0.0 to 1.2.1). A new major version (2.0.0) can need mods updated, so it's only announced. If
the check or the install fails, the game starts with what's installed.


Uninstalling
------------
Close Stoneshard and run "Uninstall StoneForge.cmd". The game's own files are put back and StoneForge's removed;
your mods folder is kept.


What it changes in the game folder
----------------------------------
- StoneShard.exe is patched to load StoneForge (the original is kept as StoneShard.exe.vanilla).
- data.win gets StoneForge's additions (the original is kept as dotnet\data_base.win).
- AurieCore.dll, aurie\ and dotnet\ hold StoneForge itself; mods\ holds your mods.


Licences
--------
StoneForge is MIT-licensed, except its native bridge (StoneForge.Bridge), which includes YYToolkit's code and so
is AGPL-3.0. It's built on Aurie and YYToolkit (AGPL-3.0) and other components - see LICENSES\.
