# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` says what the game is; `docs/SPECIFICATION.md`
is the design and the milestones; this says how the code is put together and what keeps it working.

## Commands

```bash
dotnet build AVAWorldOfAngBand.slnx
dotnet test AVAWorldOfAngBand.slnx            # headless; the window tests run on Avalonia's headless platform
dotnet run --project src/WorldOfAngBand.App   # the game (--seed N plays game N)
WORLDOFANGBAND_SHOTS=docs/images dotnet test AVAWorldOfAngBand.slnx   # also redraws the README's pictures
```

## Layout

The code is **copied** from the two parent games, not linked, so neither has to keep an API stable for this one.

- `src/WorldOfAngBand.Engine/`: AVABand's `Angband.Core` without its game session (`Game/`), `Persistence/`,
  `Records/` and `Quests/`. It has level generation (`Generation/`), sight (`Sight/`), the energy scheduler (`Time/`),
  the level and its squares (`World/`), and the monster, item and magic definitions and helpers that those use. It has
  no packages and no UI.
- `src/WorldOfAngBand.Data/`: AVABand's loader with mods by id, and Angband 4.2.5's data as AVABand converted it
  (`data/*.json`). The loader's checks of effect wording are left out until effects are ported.
- `src/WorldOfAngBand.Rules/`: AshenReliquary's Core without its world:
  - `Rules/`: checks and degrees of success, typed bonuses, proficiency;
  - `Combat/`: conditions, damage, persistent damage;
  - `Characters/`, `Items/`, `Abilities/`, `Progression/`;
  - `Content/`: ancestries, classes, feats and items, embedded.
  Changes from AshenReliquary: Hero Points are Second Breath (`Combat/Survival.cs`), and persistent damage ticks once
  a round. Its clock is in seconds; the game runs it at half a second per action (`DungeonSession.SecondsPerGameTurn`).
- `src/WorldOfAngBand.Game/`: the new game.
  - `DungeonSession`: an `ITurnHandler` on the scheduler. `GameCommand` records go in through `Perform`, and
    `IGameEvent` records come out through `Published`. It owns the levels, the foes, sight, noise and scent, death and
    experience. The other work goes to helpers:
    - `Fight`: Strikes, blows, Shield Block and blow effects;
    - `MonsterBrain`: AVABand's port of mon-move.c, trimmed;
    - `Bridge/CreatureBridge`: Angband monsters in Pathfinder terms, from `data/bridge/monsters.json` (made by
      `tools/bridge/make_monster_bridge.py`; edit the script, not the file): level by depth, hit points from
      AshenReliquary's `CreatureStats` nudged by Angband's, the depth scale and Pathfinder caps for their damage, and
      their speed;
    - `MonsterSpells`: Angband's 91 monster spells in Pathfinder terms;
    - `Elements`: Angband's 25 elements as damage types and riders;
    - `Bridge/ItemBridge`: Angband items in Pathfinder terms (weapons, armour, shields, what potions and scrolls do,
      the egos in the game), from `data/bridge/items.json`;
    - `Gear`: what the worn Angband items come to in Pathfinder's terms, set on the character whenever they change;
    - `Belongings`: picking up, dropping, wielding and learning runes;
    - `Loot`: floor objects and monster drops;
    - `ItemEffects`: what potions and scrolls do;
    - `Stores`: the shops, the home and the Smith's runework.
  - `Powers`: the class abilities on the action system (AshenReliquary's ability kinds), with the class resource,
    cooldowns on the game clock, wards, auras, hiding and traps. `Powers.IsPlayable` says which classes the game can
    play; `LevelPicks` suggests a level's feats.
  - `Birth`: what the player chose (the hero, the rumour or a Legacy, randarts, a challenge). `Challenges`: the daily
    and weekly seeds, heroes and twists. `Activations`: an artifact's activation as the game's effects or a one-off
    ability.
  - `Round`: Pathfinder's three-action round, with the multiple attack penalty and the reaction.
  - `Hero`: the character, their Angband pack and equipment, gold and timed effects.
  - `Foe`: an engine `Monster` with its Pathfinder numbers and conditions.
  - `Story`: the story levels, rumours, altar choices, Wren's lines and the epilogue (the spec's section 2). The
    session places the story (`PlaceStory`, `Altar`, `Choose`, `StoryKill`); the rooms are
    `data/setting/templates/ava_vaults.json` and the story's own monsters `data/setting/ava_monsters.json`.
  - `Bots/DiveBot`: plays the game, for balance tests. `Wary` dives as a player does; `Hunt` goes for a quest level's
    keeper.
  - `Bots/Campaign`: makes a hero ready for a depth and runs the dive bot from there, or through the finale.
  - `Dressing/LevelDressing`: turns a level's terrain into Flare tiles. The wall faces follow AshenReliquary's map
    scripts.
  - `Province/`: AshenReliquary's zones above the shaft (the spec's section 7.4). `ProvinceMap` loads
    `data/province/zones/*.json`; `ZoneBuilder` makes a zone a level and its dressing, as AshenReliquary's TileMap does
    (its ground table, per-cell hash, shores and lava). The session travels through gates (`EnterZone`, `Wayfare`),
    places AshenReliquary's packs (`PlacePacks`), caches and shrines (`PlacePlaces`, `Visit`), and keeps each zone's
    `ZoneMemory`. `AshenCreatures` gives AshenReliquary's creatures their numbers by pack level and rank; their races
    (`data/province/monsters.json`) and bridge entries are made by `tools/province/make_province_monsters.py` from
    `data/province/creatures.json` (edit the script, not its output). `Fight.AshenStrike` is how they hit and shoot.
    `data/province/province.json` is this game's own: who stands ten years on and what they say, the tie-ins, and what
    is left out; `dialogues.json` (AshenReliquary's) gives the readings. The session keeps the journal, the rifts and
    the weather. `Bots/ProvinceBot` walks a zone pack by pack (`Campaign.Province`).
  - `Flare/`: AshenReliquary's parsers for Flare's tileset and animation files.
  - `Setting`: names in the Ashen setting, from `data/setting/ashen_names.json` and each mod's own (`Setting.UseMods`,
    set by the session from the data's mod folders), and the words random artifacts are named from.
- `src/WorldOfAngBand.Audio/`: sound and music (the spec's section 8.1). The OpenAL layer the AVA games share
  (AshenReliquary's copy: `OpenAlAudioEngine`, the decoders, `AudioBuffer` and `OpenAlConfig` for the mixing period,
  `AudioFailure`; `native/` holds OpenAL Soft for Windows x64 and x86, swapped in by `Directory.Build.targets`).
  `SoundPack` reads `audio/soundpack.json` and lays mods' packs over it by key. `Soundscape` says what mood and
  ambience a place has, and `SoundCues` what each event sounds like; `SoundDirector` plays them, following the
  session's events and the window's `Update` each frame (hit points, conditions and cooldowns it reads). It reads the
  session and never changes it.
- `src/WorldOfAngBand.App/`: Avalonia, built in code with no XAML.
  - `Rendering/ViewState`: what the views show besides the game, followed from its events: messages, slides,
    swings, floating numbers, the slain.
  - `Rendering/IsoView`: the isometric view, using AshenReliquary's projection, sprite cache, depth sorting and
    darkness. Monsters are drawn by their bridge entry: a Flare creature, the paper doll, or a DCSS card.
  - `Rendering/ClassicView`: AVABand's letters and tiles from above.
  - `Rendering/HudPainter`: the HUD, the death screen and the epilogue, over either view.
  - `Services/Graveyard`: the book of the dead (`graveyard.json`); `Services/ChallengeBoard` the challenge tries
    (`challenges.json`); `Services/AppSettings` the mods switched off and the sound settings (`settings.json`); `Services/AshenLegacy` reads
    AVAAshenReliquary's saves for a Legacy, and never writes them.
  - `Windows/InventoryWindow`, `Windows/StoreWindow` and `Windows/StoryWindow`: the pack, the shops and a story
    level's altar. `Windows/BirthWindow`, `LevelUpWindow`, `ChallengeWindow` and `ModsWindow`: a new hero, a level's
    feats, the challenges, and the mods.
  - `Rendering/ItemArt`: Flare's loot sprites (or DCSS tiles) for things on the floor.
  - `MainWindow`: keys, clicks, travel and rest.
  - `Assets/Flare` holds the embedded art; `tilesets/dcss` (AVABand's DCSS tiles) and `audio/` (the sound pack) ship
    beside the executable. `audio/` is made by `tools/audio/make_audio_pack.py` from AVABand and AVAAshenReliquary
    checked out beside this repository: edit the script, not its output.
  - `Windows/SoundWindow`: the volumes, switches and mixing period (`Ctrl+O`), kept in `settings.json`.
- `tests/WorldOfAngBand.Tests/` (the engine and the game) and `tests/WorldOfAngBand.App.Tests/` (the window, headless,
  with real Skia drawing). `BalanceTests` runs the campaign bots and takes about a minute.

## Rules that keep it working

- **Deterministic.** Everything random comes from the game seed through `GameRandom`, so a seed and its commands make
  the same game. Level seeds are derived from the game seed with `GameRandom.DeriveSeed`. Dressing hashes the level
  seed and the square, so a level always looks the same.
- **The session stays headless.** Nothing in Engine, Data or Game touches Avalonia. The view only reads the session
  and turns input into commands.
- **The session is split by concern** as it grows (combat, monster brains, spells, loot, knowledge, stores, quests,
  story), never one class across a hundred partial files. Both parent games ended up that way; this one mustn't.
- **The 4.2.5 data stays as AVABand converted it.** What this game changes (names, PF2 translations) goes in its own
  files beside it.
- **No Tolkien names on screen.** The setting renames them (`data/setting/ashen_names.json`, the spec's section 3), and
  `BridgeCheckTests` fails on any name it shows that matches its list of Tolkien's names. Add a rename there, never
  an exception to the test.
- **The bridge check** (`BridgeCheckTests`): every monster, spell and element is bridged; the test output reports
  sprite coverage.
- **The view is changed under `IsoView.Gate`**, since Avalonia draws on its own thread.
- **Items stay Angband's.** The hero carries engine `Item`s in an engine `Inventory`; Pathfinder's numbers are derived
  (`Gear`), never stored. Only bridged kinds and egos are made (`ObjectFactory.AllowedKind`, `AllowedEgo`); artifacts
  and curses are off until they come in.
- **Monsters come in through the bridge.** The spawner only places races in `data/bridge/monsters.json`. Bring one in
  by adding its entry, with a sprite family if Flare has one; otherwise it stands as its DCSS tile.
- **Balance is measured, not guessed.** `FightTests` and `BalanceTests` run the bots over fixed seeds. If a change
  moves those numbers, look at why before changing the test: run `Campaign.Dive` and `Campaign.Finale` over more seeds
  to see the spread.
- **The quest levels hold.** Saint Ysmere's level (99) and the Cinder's (100) have no way down until their keeper is
  gone, and nothing takes the hero past them (`DungeonSession.NoDeeperThan`). A keeper never teleports away or sends
  the hero off its level, and keeps its vigil without escorts. A unique left alive on a level the hero leaves can turn
  up again, as in Angband.
- **Content files keep their layout.** `Rules/Content/Data/classes.json` and `data/setting/ashen_names.json` are laid out
  by hand; add to them without rewriting the rest (a script's `json.dump` reflows the whole file).
- **AshenReliquary's zones stay as it wrote them.** `data/province/zones/` is a copy of AshenReliquary's
  `Content/Data/zones` (its mapgen scripts make them; don't hand-edit). What this game changes goes beside them.
  `ProvinceTests` checks every cell is in its legend, every tile is in its tileset, every zone can be reached
  from Gallowmere, and no Ashen creature turns up in the dungeon.
- **Mods layer, never replace.** A mod's `bridge/*.json` and `ashen_names.json` go over the shipped ones by id
  (`CreatureBridge.Load`, `ItemBridge.Load`, `Setting`), as its data files do (`DataLoader`).
- **Warnings are errors** (`TreatWarningsAsErrors`), nullable reference types are on, and every change comes with
  tests.
- **Sound never touches the game.** `SoundDirector` picks with its own `Random`, never `GameRandom`, and only reads
  the session, so a seed and its commands make the same game with sound on or off. Tests use a recording or silent
  `IAudioEngine` and never open a device.
- **The game says what happened; the sound says how it sounds.** Something worth hearing that no event tells of gets
  a `CueEvent` (or a field on the event it belongs to), never a sound name. `SoundTests` fails if any name
  `SoundCues` can give is missing from the pack.
- **Every sound is credited.** `SoundTests` fails on a file in `audio/` that `soundpack.json` doesn't list with its
  source and licence, and on a listed file the pack never plays.
- **Tests never write the player's files.** A test that changes settings sets `MainWindow.SettingsPath` (and the
  graveyard and challenge board paths) to a temporary folder first.
- **The icon** is drawn in `src/WorldOfAngBand.App/Assets/AppIcon.svg` (a stone archway and its stair going down into
  the firelit deep) and `AppIcon-small.svg` (on a pixel grid for 16 to 24 px). `Assets/make-icons.sh` renders them into
  `AppIcon.ico` (the .exe's `ApplicationIcon`, and every window's icon), `AppIcon.png` and `AppIcon.icns`; commit what
  it writes. A new window sets `Icon = AppIcon.Window` in its constructor. On macOS the build (`build.yml`, on a
  `macos-15` runner; the rest on Linux) puts the program in `AVAWorldOfAngBand.app` with `AppIcon.icns` and
  `packaging/macos/Info.plist`, then `codesign --force --sign -` seals the whole bundle ad hoc and
  `codesign --verify --deep --strict` checks it; the arm64 build must start there (`--version`). There's no developer
  ID or notarization, so users click **Open Anyway** in System Settings › Privacy & Security the first time (fallback:
  `xattr -dr com.apple.quarantine AVAWorldOfAngBand.app`; the README and `packaging/release-install.md` say so). On
  Linux, `install-desktop` (`Services/DesktopEntry`, run by `Program` before Avalonia starts) writes
  `~/.local/share/applications/avaworldofangband.desktop` and the PNG; its `StartupWMClass` is the window's X11 class,
  the assembly name `AVAWorldOfAngBand`.
- **One self-extracting file.** Publish with both `IncludeNativeLibrariesForSelfExtract` and
  `IncludeAllContentForSelfExtract`: the second makes `AppContext.BaseDirectory` the folder it unpacks to, where
  Silk.NET looks for OpenAL and the game for `tilesets/` and `audio/`. CI checks with `tools/check_single_file.py`.

## CI and releases

`.github/workflows/build.yml` builds (warnings as errors) and tests every push, then publishes self-contained
single-file builds for win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64 (the macOS ones as a signed `.app` on a
`macos-15` runner). A push to `main` refreshes the rolling `latest` pre-release; a `v*` tag makes a proper release,
its notes starting with `packaging/release-install.md`. The release step only runs on `main` and tags. The version is
`<Version>` in `src/WorldOfAngBand.App/WorldOfAngBand.App.csproj`: raise it, then tag `v<Version>`.
