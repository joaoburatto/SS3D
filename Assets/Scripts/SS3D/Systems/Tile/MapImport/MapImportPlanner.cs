using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// Builds a placement plan (Plenum + structural + infrastructure overlays) from parsed DMM cells.
    /// Does not touch the live tilemap — safe for EditMode tests.
    /// Entries of phases not being imported (<see cref="Ss13TypeMapEntry.Later"/>) place nothing, but their turf still
    /// counts as the cell's base: a later run of one phase alone lays its cables or doors on cells whose floor came in
    /// earlier, with the cell's plenum (or lattice) under them, and door facing still sees the walls.
    /// </summary>
    public static class MapImportPlanner
    {
        public const string PlenumSoName = "Plenum";

        // FurnitureBase is single-occupant: SMES > Vent > Scrubber > DisposalBin > DisposalOutlet > Grille > Table.
        private const int FurniturePrioritySmes = 6;
        private const int FurniturePriorityVent = 5;
        private const int FurniturePriorityScrubber = 4;
        private const int FurniturePriorityDisposalBin = 3;
        private const int FurniturePriorityDisposalOutlet = 2;
        private const int FurniturePriorityGrille = 1;
        private const int FurniturePriorityTable = 0;

        public static MapImportPlan Build(
            DmmMap map,
            Ss13TypeMapper mapper,
            MapImportBBox bbox = default,
            int? zFilter = null)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (mapper == null)
                throw new ArgumentNullException(nameof(mapper));

            mapper.ResetUnmapped();
            MapImportPlan plan = new MapImportPlan();

            int originX = 0;
            int originY = 0;
            if (map.Cells.Count > 0)
            {
                originX = map.Cells.Min(c => c.X);
                originY = map.Cells.Min(c => c.Y);
            }

            // Pass 1: structural kinds for door inference + wall-neighbour checks, later phases included.
            Dictionary<(int X, int Y), MapImportKind> structuralKinds = new Dictionary<(int, int), MapImportKind>();
            foreach (DmmCell cell in map.Cells)
            {
                if (zFilter.HasValue && cell.Z != zFilter.Value)
                    continue;
                if (!bbox.Contains(cell.X, cell.Y))
                    continue;
                if (TryClassifyStructural(cell, mapper, includeLater: true, out StructuralPick pick))
                    structuralKinds[(cell.X, cell.Y)] = pick.Kind;
            }

            mapper.ResetUnmapped();

            foreach (DmmCell cell in map.Cells)
            {
                if (zFilter.HasValue && cell.Z != zFilter.Value)
                {
                    plan.SkippedCells++;
                    continue;
                }

                if (!bbox.Contains(cell.X, cell.Y))
                {
                    plan.SkippedCells++;
                    continue;
                }

                int worldX = cell.X - originX;
                int worldZ = cell.Y - originY;

                if (!TryBuildCell(cell, mapper, structuralKinds, worldX, worldZ,
                        out MapImportKind structuralKind, out List<MapImportPlacement> placements,
                        out OverlayCounts overlays))
                {
                    plan.SkippedCells++;
                    continue;
                }

                MapImportCellPlan cellPlan = new MapImportCellPlan
                {
                    SourceX = cell.X,
                    SourceY = cell.Y,
                    WorldX = worldX,
                    WorldZ = worldZ,
                };
                cellPlan.Placements.AddRange(placements);
                plan.Cells.Add(cellPlan);

                switch (structuralKind)
                {
                    case MapImportKind.Floor: plan.FloorCells++; break;
                    case MapImportKind.Wall: plan.WallCells++; break;
                    case MapImportKind.Window: plan.WindowCells++; break;
                    case MapImportKind.Door: plan.DoorCells++; break;
                }

                plan.CablePlacements += overlays.Cable;
                plan.PipePlacements += overlays.Pipe;
                plan.DisposalPlacements += overlays.Disposal;
                plan.DisposalTerminalPlacements += overlays.DisposalTerminal;
                plan.VentPlacements += overlays.Vent;
                plan.ScrubberPlacements += overlays.Scrubber;
                plan.ApcPlacements += overlays.Apc;
                plan.LightPlacements += overlays.Light;
                plan.ObjectPlacements += overlays.Object;
                plan.LatticePlacements += overlays.Lattice;
                plan.TablePlacements += overlays.Table;
                plan.SmesPlacements += overlays.Smes;
                plan.GrillePlacements += overlays.Grille;
            }

            foreach (KeyValuePair<string, int> pair in mapper.UnmappedCounts)
                plan.UnmappedCounts[pair.Key] = pair.Value;

            plan.Entries.AddRange(mapper.Config.Prefixes);
            foreach (KeyValuePair<Ss13TypeMapEntry, int> pair in mapper.MatchedCounts)
                plan.EntryCounts[pair.Key] = pair.Value;
            plan.MapTags.AddRange(mapper.Config.MapTags);
            plan.FromConversionTable = mapper.Config.FromConversionTable;

            return plan;
        }

        private struct OverlayCounts
        {
            public int Cable;
            public int Pipe;
            public int Disposal;
            public int DisposalTerminal;
            public int Vent;
            public int Scrubber;
            public int Apc;
            public int Light;
            public int Object;
            public int Lattice;
            public int Table;
            public int Smes;
            public int Grille;
        }

        private struct StructuralPick
        {
            public MapImportKind Kind;
            public string SoName;
            public string ExtraSo;
            public Direction Direction;
            public bool DirectionExplicit;
        }

        private static bool TryBuildCell(
            DmmCell cell,
            Ss13TypeMapper mapper,
            IReadOnlyDictionary<(int X, int Y), MapImportKind> structuralKinds,
            int worldX,
            int worldZ,
            out MapImportKind structuralKind,
            out List<MapImportPlacement> placements,
            out OverlayCounts overlays)
        {
            placements = new List<MapImportPlacement>();
            overlays = default;

            bool hasStructural = TryClassifyStructural(cell, mapper, includeLater: false, out StructuralPick structural);
            structuralKind = structural.Kind;
            Direction structuralDir = structural.Direction;
            bool hasLaterStructural = !hasStructural && TryClassifyStructural(cell, mapper, includeLater: true, out _);

            Ss13TypeMatch? cable = null;
            Ss13TypeMatch? disposal = null;
            DmmAtom disposalAtom = null;
            List<string> mailSorting = null;
            Ss13TypeMatch? apc = null;
            Ss13TypeMatch? lattice = null;
            Ss13TypeMatch? laterLattice = null;
            Direction apcTowardWall = MapImportDirection.ByondDefault;

            // A cell can hold a light, a fire alarm and a light switch: one of each tile object, each on its wall side.
            Dictionary<string, (Ss13TypeMatch Match, Direction TowardWall)> mounts = new(StringComparer.Ordinal);
            Dictionary<string, MapImportPlacement> objects = new(StringComparer.Ordinal);

            Dictionary<string, Ss13TypeMatch> pipesBySo = new Dictionary<string, Ss13TypeMatch>(StringComparer.Ordinal);

            int furniturePriority = -1;
            string furnitureSo = null;
            Direction furnitureDir = Direction.North;
            MapImportKind furnitureKind = MapImportKind.Skip;
            IReadOnlyList<SavedSetupEntry> unitSetup = null;

            foreach (DmmAtom atom in cell.Atoms)
            {
                // Markers that set up the tile's mail sorter, not things to place.
                if (MapImportDisposalResolver.IsMailSortingHelper(atom.Path))
                {
                    (mailSorting ??= new List<string>()).Add(atom.Path);
                    continue;
                }

                if (!mapper.TryMatch(atom, out Ss13TypeMatch match, recordUnmapped: true))
                    continue;

                if (match.Later)
                {
                    // A later lattice is still what the cell stands on.
                    if (match.Entry.Kind == MapImportKind.Lattice && !string.IsNullOrEmpty(match.SoName))
                        laterLattice = Prefer(laterLattice, match);
                    continue;
                }

                switch (match.Kind)
                {
                    case MapImportKind.Wall:
                    case MapImportKind.Window:
                    case MapImportKind.Door:
                    case MapImportKind.Floor:
                        break;
                    case MapImportKind.Cable:
                        cable = Prefer(cable, match);
                        break;
                    case MapImportKind.Pipe:
                    {
                        string pipeSo = MapImportPipeResolver.Resolve(atom.Path, atom);
                        var resolved = new Ss13TypeMatch(MapImportKind.Pipe, pipeSo, match.MatchedPrefix);
                        if (!pipesBySo.TryGetValue(pipeSo, out Ss13TypeMatch existing) ||
                            resolved.MatchedPrefix.Length > existing.MatchedPrefix.Length)
                        {
                            pipesBySo[pipeSo] = resolved;
                        }

                        break;
                    }
                    case MapImportKind.Disposal:
                        if (TakeIfBetter(ref disposal, match))
                            disposalAtom = atom;

                        break;
                    case MapImportKind.Lattice:
                        lattice = Prefer(lattice, match);
                        break;
                    case MapImportKind.Vent:
                        ConsiderFurniture(FurniturePriorityVent, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.Vent, ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
                        break;
                    case MapImportKind.Scrubber:
                        ConsiderFurniture(FurniturePriorityScrubber, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.Scrubber, ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
                        break;
                    case MapImportKind.DisposalTerminal:
                    {
                        unitSetup ??= MapImportDisposalResolver.UnitSetup(atom.Path);
                        int priority = string.Equals(match.SoName, "DisposalBin", StringComparison.Ordinal)
                            ? FurniturePriorityDisposalBin
                            : FurniturePriorityDisposalOutlet;
                        ConsiderFurniture(priority, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.DisposalTerminal, ref furniturePriority, ref furnitureSo, ref furnitureDir,
                            ref furnitureKind);
                        break;
                    }
                    case MapImportKind.Smes:
                        ConsiderFurniture(FurniturePrioritySmes, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.Smes, ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
                        break;
                    case MapImportKind.Table:
                        ConsiderFurniture(FurniturePriorityTable, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.Table, ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
                        break;
                    case MapImportKind.Grille:
                        ConsiderFurniture(FurniturePriorityGrille, match.SoName, MapImportDirection.Resolve(atom),
                            MapImportKind.Grille, ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
                        break;
                    case MapImportKind.Apc:
                        if (TakeIfBetter(ref apc, match))
                        {
                            if (!MapImportDirection.TryResolveExplicit(atom, out apcTowardWall))
                                apcTowardWall = MapImportDirection.ByondDefault;
                        }

                        break;
                    case MapImportKind.Light:
                        if (!string.IsNullOrEmpty(match.SoName) &&
                            (!mounts.TryGetValue(match.SoName, out var mount) || match.MatchedPrefix.Length > mount.Match.MatchedPrefix.Length))
                        {
                            mounts[match.SoName] = (match, MapImportDirection.Resolve(atom));
                        }

                        break;
                    case MapImportKind.Object:
                        if (!string.IsNullOrEmpty(match.SoName) && !objects.ContainsKey(match.SoName))
                            objects[match.SoName] = new MapImportPlacement { SoName = match.SoName, Direction = MapImportDirection.Resolve(atom) };
                        break;
                }
            }

            // The piece placed with the structure, such as the grille under a grilled window.
            if (hasStructural && !string.IsNullOrEmpty(structural.ExtraSo))
            {
                ConsiderFurniture(FurniturePriorityGrille, structural.ExtraSo, Direction.North, MapImportKind.Grille,
                    ref furniturePriority, ref furnitureSo, ref furnitureDir, ref furnitureKind);
            }

            // Space + lattice (no turf) is a valid cell; lattice replaces Plenum. Anything else needs a turf, which may
            // belong to a phase that isn't being imported.
            Ss13TypeMatch? baseLattice = lattice ?? laterLattice;
            if (!hasStructural && !hasLaterStructural && !baseLattice.HasValue)
                return false;

            bool placesAnything = hasStructural || lattice.HasValue || cable.HasValue || pipesBySo.Count > 0 ||
                                  disposal.HasValue || furnitureSo != null || apc.HasValue || mounts.Count > 0 || objects.Count > 0;
            if (!placesAnything)
                return false;

            // The walls decide a door's facing; its dir only breaks a tie. Paradise's airlocks carry dir = 4 in an east-west
            // wall run, so dir read as a facing turned them across their own passage.
            if (hasStructural && structuralKind == MapImportKind.Door &&
                MapImportDirection.TryInferDoorDirection(cell.X, cell.Y, structuralKinds, out Direction byWalls))
                structuralDir = byWalls;
            else if (hasStructural && structuralKind == MapImportKind.Door && !structural.DirectionExplicit)
                structuralDir = MapImportDirection.ByondDefault;

            string plenumSo = baseLattice.HasValue ? baseLattice.Value.SoName : PlenumSoName;
            placements.Add(new MapImportPlacement { SoName = plenumSo, Direction = Direction.North });
            if (lattice.HasValue)
                overlays.Lattice = 1;

            if (hasStructural)
                placements.Add(new MapImportPlacement { SoName = structural.SoName, Direction = structuralDir });

            if (cable.HasValue)
            {
                placements.Add(new MapImportPlacement { SoName = cable.Value.SoName, Direction = Direction.North });
                overlays.Cable = 1;
            }

            foreach (KeyValuePair<string, Ss13TypeMatch> pipe in pipesBySo)
            {
                placements.Add(new MapImportPlacement { SoName = pipe.Key, Direction = Direction.North });
                overlays.Pipe++;
            }

            if (disposal.HasValue)
            {
                placements.Add(MapImportDisposalResolver.Resolve(disposal.Value.SoName, disposalAtom, mailSorting));
                overlays.Disposal = 1;
            }

            if (furnitureSo != null)
            {
                placements.Add(new MapImportPlacement
                {
                    SoName = furnitureSo,
                    Direction = furnitureDir,
                    Setup = furnitureSo == "DisposalBin" ? unitSetup : null,
                });
                switch (furnitureKind)
                {
                    case MapImportKind.Vent:
                        overlays.Vent = 1;
                        break;
                    case MapImportKind.Scrubber:
                        overlays.Scrubber = 1;
                        break;
                    case MapImportKind.DisposalTerminal:
                        overlays.DisposalTerminal = 1;
                        break;
                    case MapImportKind.Smes:
                        overlays.Smes = 1;
                        break;
                    case MapImportKind.Table:
                        overlays.Table = 1;
                        break;
                    case MapImportKind.Grille:
                        overlays.Grille = 1;
                        break;
                }
            }

            // SS13 wall mounts live on the floor turf with dir toward the wall; SS3D mounts on the wall
            // tile facing into the room.
            if (apc.HasValue)
            {
                placements.Add(CreateWallMountPlacement(apc.Value.SoName, apcTowardWall, worldX, worldZ));
                overlays.Apc = 1;
            }

            foreach ((Ss13TypeMatch Match, Direction TowardWall) mount in mounts.Values)
            {
                placements.Add(CreateWallMountPlacement(mount.Match.SoName, mount.TowardWall, worldX, worldZ));
                overlays.Light++;
            }

            placements.AddRange(objects.Values);
            overlays.Object = objects.Count;

            return true;
        }

        /// <summary>
        /// The cell's turf: wall, then window, door, floor. With <paramref name="includeLater"/>, entries of phases not
        /// being imported count too (for door facing, and to know the cell has a turf at all).
        /// </summary>
        private static bool TryClassifyStructural(
            DmmCell cell,
            Ss13TypeMapper mapper,
            bool includeLater,
            out StructuralPick pick)
        {
            pick = new StructuralPick
            {
                Kind = MapImportKind.Skip,
                SoName = string.Empty,
                ExtraSo = string.Empty,
                Direction = MapImportDirection.ByondDefault,
            };

            Ss13TypeMatch? wall = null;
            Ss13TypeMatch? window = null;
            Ss13TypeMatch? door = null;
            Ss13TypeMatch? floor = null;
            Direction doorDir = MapImportDirection.ByondDefault;
            bool doorExplicit = false;

            foreach (DmmAtom atom in cell.Atoms)
            {
                if (!mapper.TryMatch(atom, out Ss13TypeMatch match, recordUnmapped: false))
                    continue;

                MapImportKind kind = match.Kind;
                if (match.Later)
                {
                    if (!includeLater)
                        continue;
                    kind = match.Entry.Kind;
                }

                switch (kind)
                {
                    case MapImportKind.Wall:
                        wall = Prefer(wall, match);
                        break;
                    case MapImportKind.Window:
                        window = Prefer(window, match);
                        break;
                    case MapImportKind.Door:
                        if (TakeIfBetter(ref door, match))
                            doorExplicit = MapImportDirection.TryResolveExplicit(atom, out doorDir);
                        break;
                    case MapImportKind.Floor:
                        floor = Prefer(floor, match);
                        break;
                }
            }

            Ss13TypeMatch picked;
            if (wall.HasValue)
            {
                pick.Kind = MapImportKind.Wall;
                picked = wall.Value;
            }
            else if (window.HasValue)
            {
                pick.Kind = MapImportKind.Window;
                picked = window.Value;
            }
            else if (door.HasValue)
            {
                pick.Kind = MapImportKind.Door;
                picked = door.Value;
                pick.Direction = doorDir;
                pick.DirectionExplicit = doorExplicit;
            }
            else if (floor.HasValue)
            {
                pick.Kind = MapImportKind.Floor;
                picked = floor.Value;
            }
            else
            {
                return false;
            }

            pick.SoName = picked.SoName;
            pick.ExtraSo = picked.ExtraSo;
            return true;
        }

        private static MapImportPlacement CreateWallMountPlacement(
            string soName,
            Direction towardWall,
            int floorWorldX,
            int floorWorldZ)
        {
            Vector2Int step = TileHelper.CoordinateDifferenceInFrontFacingDirection(towardWall);
            return new MapImportPlacement
            {
                SoName = soName,
                Direction = TileHelper.GetOpposite(towardWall),
                HasWorldOverride = true,
                WorldX = floorWorldX + step.x,
                WorldZ = floorWorldZ + step.y,
            };
        }

        private static void ConsiderFurniture(
            int priority,
            string soName,
            Direction dir,
            MapImportKind kind,
            ref int currentPriority,
            ref string currentSo,
            ref Direction currentDir,
            ref MapImportKind currentKind)
        {
            if (priority <= currentPriority)
                return;
            currentPriority = priority;
            currentSo = soName;
            currentDir = dir;
            currentKind = kind;
        }

        private static Ss13TypeMatch? Prefer(Ss13TypeMatch? current, Ss13TypeMatch next)
        {
            if (!current.HasValue)
                return next;
            return next.MatchedPrefix.Length > current.Value.MatchedPrefix.Length ? next : current;
        }

        /// <summary>Updates <paramref name="current"/> when <paramref name="next"/> has a longer match. Returns whether it won.</summary>
        private static bool TakeIfBetter(ref Ss13TypeMatch? current, Ss13TypeMatch next)
        {
            if (!current.HasValue || next.MatchedPrefix.Length > current.Value.MatchedPrefix.Length)
            {
                current = next;
                return true;
            }

            return false;
        }

        /// <summary>Legacy entry point — prefers explicit dir / path / pixel, else BYOND South.</summary>
        public static Direction ResolveDirection(DmmAtom atom) => MapImportDirection.Resolve(atom);

        public static Direction FromByondDir(int byondDir) => MapImportDirection.FromByondDir(byondDir);
    }
}
