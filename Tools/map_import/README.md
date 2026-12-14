# SS13 DMM map import helpers

- `ss13_type_map.yaml` — prefix table used by the Play Mode importer (`SS3D/Map Import/Import DMM…`), by the SS13 Map
  Converter (`SS3D/Map Import/SS13 Map Converter…`, an Editor window that writes a station template) when no conversion
  table is picked, and by this CLI. Covers structural shell (floors/walls/windows/doors), infrastructure (cables, pipes,
  disposals, vents/scrubbers, APCs, lights), and what stands in the rooms: furniture, overlays
  (firelocks, glass panes), wall mounts, loose items and spawn points. `so: A|B|C` picks one of several
  per cell, the same one on every import. `kind: skip` leaves a type out on purpose, so no fallback
  guesses at it (shutters used to come in as airlocks). Pipe `so:` is a fallback; Unity resolves
  supply→`AtmosPipesSupply`, scrubbers→`AtmosPipesMixed`, waste/general/yellow→`AtmosPipesWaste`, else `piping_layer` 1–4.
- **Conversion tables** replace the YAML for a converted station: an `Ss13ConversionTableSo` asset (create it with
  **Create → SS3D → Map Import → SS13 Conversion Table**) lists, per SS13 type, the original name, the SS3D asset that
  replaces it, its conversion phase and whether it is `Converted` or a `Placeholder`. The converter lists every type in
  the map (as a list or as path folders), shows each type's SS13 sprite beside its SS3D object, edits the table's rows in place, proposes rows for unmapped types in its Pending tab (approved or dismissed one by one), writes only the ticked phases, and writes `<map>.conversion.csv` beside the DMM. Sprites are read from the SS13 checkout the map sits in; nothing of it is copied into the project. BoxStation's table and its phases:
  [boxstation-conversion.plan.md](../../Documents/plans/boxstation-conversion.plan.md).
- `dmm_gap_report.py` — list frequent unmapped type paths without Unity:

```bash
python3 Tools/map_import/dmm_gap_report.py /path/to/map.dmm
```

- `asset_ids.py` — the asset name → prefab id table, read from the asset files without Unity. Saved maps (schema 2)
  store that id beside each name. Run it on any map file written outside the game to stamp the ids:

```bash
python3 Tools/map_import/asset_ids.py Builds/Game/Data/StationTemplates/*.json Testing/fixtures/stations/*.json
```

- `classic_ministation.py` — the one-time build of the 2021 MiniStation (RE-SS3D #857) from git history.
  `Builds/Game/Data/StationTemplates/classic-ministation.json` is the source of truth now, edited in the
  map editor. The script only writes with `--overwrite-map-edits`, which loses those edits. It also
  writes classic walls, while the shipped map is on the dual-grid walls since 2026-12-13.

Do not commit full tgstation maps or converted Box/Meta station templates (`boxstation*.json` is git-ignored while the
conversion runs). Keep fixtures tiny under EditMode tests.
