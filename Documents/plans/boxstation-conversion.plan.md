---
name: BoxStation conversion, phase by phase
overview: Convert Paradise's BoxStation (255×255, one z-level) into an SS3D station template a few layers at a time, so each layer's mistakes are easy to see. A conversion table ScriptableObject maps each SS13 type to the SS3D asset that replaces it and marks it Converted or Placeholder; the converter writes only the phases you tick, as a station template the game loads like any saved map. Phase 1 (turf, with lattices, catwalks, grilles, windows, girders and tables) is in place.
todos:
  - id: tooling
    content: "Ss13ConversionTableSo (rows: original, path, iconState, phase, kind, target, extra, status, note), ConversionPhase, phase toggles in the Import DMM window, whole-segment path matching, icon_state rows, later-phase entries (matched, not placed, still the cell's base), same-asset skip when not clearing, map tags from the table, <dmm>.conversion.csv (the converter has the phase toggles; the Play Mode importer reads the YAML only)"
    status: completed
  - id: converter
    content: "SS13 Map Converter Editor window (no Play Mode): every type in the DMM by DMM layer, phase and status; edit, add and split table rows in place; each type's SS13 sprite beside its SS3D object, with drop-to-link; a path-folder tree with folder rows; a local entry per map; write the ticked phases to a user map, Data/UserMaps/<name>.json. The Play Mode importer stays for the YAML-driven import into a running round (RE-SS3D/SS3D#2048); the map loader skips the per-floor underfloor refresh during bulk loads and paces frames by time"
    status: completed
  - id: phase1-table
    content: "BoxStationConversion.asset: the Phase 1 rows below, map tag experimental_walls (dual-grid walls, glass panel + grille)"
    status: completed
  - id: phase1-look
    content: "Owner's look: SS3D/Map Import/SS13 Map Converter… → boxstation.dmm, table BoxStation, Read, Turf ticked, Write map file; in Play Mode load boxstation in the map editor and fly it; fix wrong picks in the converter and write again"
    status: pending
  - id: phase1-art
    content: "Import the Phase 1 art SS3D-Art already has (FreezerFloorTile, ShowroomFloor, CircuitFloor, ShuttleFloor, LightFloor, ShuttleWalls; check whether GlassPane is the thin window), one small delivery each; move the row's target and set it Converted"
    status: pending
  - id: phase2-doors
    content: "Doors: airlocks, firelocks, shutters and blast doors, windoors, thin windows (rows, look, gap list)"
    status: pending
  - id: phase3-cables
    content: "Cables"
    status: pending
  - id: phase4-pipes
    content: "Atmos pipes and devices (MapImportPipeResolver picks the pipe SO from the path; see Caveats)"
    status: pending
  - id: phase5-disposals
    content: "Disposals: pipes, bins, outlets, conveyors"
    status: pending
  - id: phase6-wallmounts
    content: "Wall mounts: APCs, lights, alarms, signs, cameras, cabinets, intercoms, buttons"
    status: pending
  - id: phase7-furniture
    content: "Furniture: chairs, beds, closets, racks, railings, flora, sinks"
    status: pending
  - id: phase8-machines
    content: "Machines"
    status: pending
  - id: phase9-items
    content: "Items"
    status: pending
  - id: phase10-decals
    content: "Decals: department tile decals → floor paint, stripes and delivery → floor decals, dirt"
    status: pending
  - id: phase11-areas
    content: "Areas → authored rooms"
    status: pending
  - id: phase12-markers
    content: "Markers: landmarks → spawn points, mobs → NPC markers, airless and gas turfs → starting air, the random engine submap (_maps/map_files/stations/submaps)"
    status: pending
  - id: ship-map
    content: "Decide with the owner whether the finished boxstation template is committed (it stays git-ignored until the conversion is done)"
    status: pending
---

# BoxStation conversion

The source is Paradise's `boxstation.dmm`, in the git-ignored SS13 source folder (`Documents/plans/assets/ui-bible/ss13-source/Paradise-master/_maps/map_files/stations/`). The converted template stays local and untracked (a user map, in the git-ignored `Builds/Game/Data/UserMaps/`) until the conversion is done.

How the converter reads the table (matching, later phases, the file it writes, the report) is in the [tile map](../architecture/systems/tile.md) (Extension points, SS13 DMM import). The table is `Assets/Content/Systems/Tile/MapImport/BoxStationConversion.asset`; edit it in the converter or the Inspector.

## How a phase runs

1. Open **SS3D/Map Import/SS13 Map Converter…** (no Play Mode) and pick **boxstation** in the toolbar's Map popup. The first time, pick `boxstation.dmm` and the BoxStation table and Read; that saves the map's entry (git-ignored, under `Content/Systems/Tile/MapImport/Local/`) with the codebase folder the sprites come from. If the entry is gone, the clock button beside the path lists the `.dmm` files read before on this machine.
2. Filter by the phase (left column) and by Unmapped. Click a type to add its row (`original`, `path`, optional `iconState`, `phase`, `kind`, `target`, optional `extra`, `status`, `note`); the phase and kind come pre-filled with a guess. Click a matched type to edit the row that converts it, or split an exact row off a prefix row. The panel shows the SS13 sprite beside the SS3D object; drag a tile object from the asset grid under the inspector (search `airlock` for every airlock) onto a type in the list, or onto the SS3D side, to link them. **Folders** turns the list into path folders: select `/obj/machinery/door` to see every door's sprite, add one row for the folder, and fold the rows inside into it. Shift-click a segment of any path (`simulated` in `/turf/simulated/floor`) to open that folder.
   **Pending** proposes rows for the types with none: the SS3D tile object whose name best matches the path and the in-game name, with what the match rests on. Check each, change its tile object, status, phase or kind if needed, then Approve (it adds the row) or Dismiss. **Approve N sure** adds every match scored 0.9 or more at once. **Find again** looks again after new rows or new tile objects.
3. Tick phases 1..N and **Write map file**: `Builds/Game/Data/UserMaps/boxstation.json`, plus `boxstation.conversion.csv` beside the DMM (every type with its count, status `converted`, `placeholder`, `later` or `unmapped`, and SS3D asset). **Centre** (on by default) moves the station's middle to the world origin.
4. In Play Mode as host, open the map editor (B), Load `boxstation` and fly it; T teleports your body to the tile under the cursor. Fix wrong picks in the converter and write again. Refresh the table and gap list below.

Each write replaces the file, so hand edits in the map editor wait until the last phase is written.

**Status:** `Converted` means the target is the real SS3D counterpart. `Placeholder` means it stands in until the right asset exists. An empty target places nothing: Converted when the cell should stay empty (space), Placeholder when the asset is missing and has no stand-in yet (thin windows).

## Phase 1: turf

Counts are BoxStation atoms. "Art" means a model already sits in SS3D-Art, not imported yet ([art-available-for-import.json](../art-available-for-import.json)). Placeholder picks are first guesses; swap them in the Inspector.

| Original (SS13) | Path (Paradise) | Count | SS3D asset | Status · note |
|---|---|---|---|---|
| Space | `/turf/space` | 45,230 | nothing | Converted |
| Steel floor | `floor/plasteel` | 4,639 | TileGrey | Converted |
| Freezer floor | `plasteel{freezerfloor}` | 161 | TileKitchen | Placeholder · Art: FreezerFloorTile |
| Showroom floor | `plasteel{showroomfloor}` | 56 | TileKitchen | Placeholder · Art: ShowroomFloor |
| Cult / chapel floor | `plasteel{cult}`, `{chapel}` | 68 / 24 | TileGreyDark | Placeholder |
| Dark floor | `plasteel/dark` (+`/full`, `/edge`) | 1,646 | TileGreyDark | Converted |
| White floor | `plasteel/white` (+`/full`) | 1,188 | TileWhite | Converted |
| Solar panel floor | `plasteel/airless{solarpanel}` | 240 | TileGreyDark | Placeholder |
| Stairs | `plasteel/fakestairs`, `plasteel/stairs` | 51 | TileGrey | Placeholder |
| Reactor pool | `plasteel/reactor_pool` | 55 | TilePlating | Placeholder |
| Plating | `floor/plating` (+`/airless`) | 4,518 | TilePlating | Converted |
| Wood floor | `floor/wood` | 621 | TileWood | Converted |
| Reinforced floor | `floor/engine` (airless, vacuum, xenobio, gas tanks) | 499 | TileReinforced | Converted · the gas is Phase 12 starting air |
| Red carpet | `floor/carpet` | 273 | TileCarpet | Converted |
| Other carpets (8 colours) | `carpet/grimey`, `/arcade`, `/black`, … | 254 | TileCarpet | Placeholder · one row per colour |
| Grass | `floor/grass` | 162 | TileGrass | Converted |
| Sand / water | `beach/sand` / `beach/water` | 9 / 20 | TileDirt / TilePlating | Placeholder |
| AI circuit floor | `floor/bluegrid` | 74 | TileGreyDark | Placeholder · Art: CircuitFloor |
| Catwalk (turf) | `floor/catwalk` | 172 | Catwalk (replaces the plenum) | Converted |
| Shuttle floor | `indestructible/titanium`, `mineral/titanium` | 107 | TileWhite | Placeholder · Art: ShuttleFloor |
| Glass floor | `transparent/glass` | 18 | TileReinforced | Placeholder |
| No-slip, mech bay, light, indestructible floor | `noslip`, `mech_bay_recharge_floor`, `light`, `indestructible/airless` | 15 | TileGrey / TileReinforced / TileWhite | Placeholder · Art: LightFloor |
| Wall | `/turf/simulated/wall` | 2,916 | DualGridSteelWall | Converted |
| Reinforced wall | `wall/r_wall` | 1,794 | DualGridSteelWallReinforced | Converted |
| Shuttle and indestructible wall | `wall/mineral/titanium`, `wall/indestructible` | 67 | DualGridSteelWallReinforced | Placeholder · Art: ShuttleWalls |
| Shuttle window | `wall/indestructible/fakeglass` | 11 | DualGridSteelWindowReinforced | Placeholder |
| False wall | `/obj/structure/falsewall` | 2 | DualGridSteelWall | Placeholder |
| Girder | `/obj/structure/girder` | 71 | SteelGirder | Converted |
| Lattice | `/obj/structure/lattice` | 1,333 | Lattice (replaces the plenum) | Converted |
| Catwalk (object) | `lattice/catwalk` | 410 | Catwalk | Converted |
| Grilled reinforced window | `spawner/window/reinforced/grilled` | 551 | DualGridGlassPanelWindow + DualGridGrille | Converted |
| Grilled polarized, plasma, tinted window | `…/polarized/grilled`, `…/plasma/grilled`, `…/tinted/grilled` | 118 | DualGridGlassPanelWindow + DualGridGrille | Placeholder |
| Window without a grille | `spawner/window/reinforced` (+polarized, tinted, plasma), `spawner/window` | 332 | DualGridGlassPanelWindow | Placeholder · same kit as its grilled neighbours, so runs don't break at posts |
| Thin window | `/obj/structure/window` | 246 | nothing yet | Placeholder · Art: GlassPane? |
| Grille | `/obj/structure/grille` | 464 | DualGridGrille | Converted |
| Broken grille, random grille (often) | `grille/broken`, `random/barrier/grille_often` | 95 | DualGridGrille | Placeholder · "often" is always placed |
| Random grille (maybe) | `random/barrier/grille_maybe` | 70 | nothing | Converted · left out on purpose |
| Table | `/obj/structure/table` | 443 | TableSteel | Converted |
| Reinforced, flipped, tray table | `table/reinforced`, `/flipped`, `/tray` | 193 | TableSteel | Placeholder |
| Wood table, poker table | `table/wood` (+`holotable/wood`), `table/wood/poker` | 172 / 5 | TableWood / TablePoker | Converted |
| Glass table, table frame | `table/glass`, `/obj/structure/table_frame` | 57 / 6 | TableGlass / TableFrameSteel | Converted |

The table also has a `plasteel/airless` row (steel floor, no air), which BoxStation never uses.

### Asset gaps before Phase 2

- **Art to import from SS3D-Art:** FreezerFloorTile, ShowroomFloor, CircuitFloor, ShuttleFloor, LightFloor, ShuttleWalls, and GlassPane if it is the thin window.
- **No art yet:** carpet colours, chapel floor, solar floor, glass floor, stairs, pool and water, sand, reinforced and flipped tables, broken grille, plasma, tinted and polarized glass panels, false wall.

Each import is its own small delivery; the row's target then moves to the new asset and its status to Converted.

## Caveats

- **Grilles on bare space:** three `/obj/structure/grille` stand on space with no lattice. A cell needs a plenum or lattice under it, so the importer drops them.
- **Thin windows** sit on a tile edge with a `dir`, unlike SS3D's full-tile windows. Phase 2 decides what replaces them.
- **Pipes (Phase 4):** `MapImportPipeResolver` overrides a pipe's SO from its path (supply, scrubbers, waste) and `piping_layer`, so a pipe row's `target` is only a fallback.
- **Random spawners** (`grille_often`, `grille_maybe`) are fixed choices here, not random per round.
- **Load cost (Phase 1, 43k tiles, measured in a batchmode copy 2026-12-14):** about 36 s at a flat ~37 ms a frame, was 116 s with frames growing to 300 ms (each placed object's pick registration searched every earlier one). The end steps (adjacency, host visibility) run over frames; atmos start-up was 12 s in one frame (a quadratic cell lookup). Opening the map editor takes ~0.25 s, was 1.2-3.5 s. Each later phase adds objects, so measure again after it.
