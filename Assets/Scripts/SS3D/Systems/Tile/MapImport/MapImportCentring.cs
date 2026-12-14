using System;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// Where a converted station goes: its middle on the world origin. A DMM grid starts at its corner, so BoxStation's
    /// 255 x 255 grid put the station a hundred tiles from the middle of the map. The extent is every cell holding something
    /// besides its area and space (turf, lattices and catwalks out to the solars), in the planner's world coordinates, so the
    /// offset is the same whichever phases a write includes.
    /// </summary>
    public static class MapImportCentring
    {
        /// <summary>The step that puts the station's middle on the origin; zero for an empty map.</summary>
        public static Vector2Int OffsetFor(DmmMap map, int? zFilter = null)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));

            int originX = int.MaxValue;
            int originY = int.MaxValue;
            foreach (DmmCell cell in map.Cells)
            {
                originX = Math.Min(originX, cell.X);
                originY = Math.Min(originY, cell.Y);
            }

            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (DmmCell cell in map.Cells)
            {
                if ((zFilter.HasValue && cell.Z != zFilter.Value) || !HoldsStation(cell))
                    continue;

                int x = cell.X - originX;
                int y = cell.Y - originY;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            if (minX == int.MaxValue)
                return Vector2Int.zero;

            return new Vector2Int(-FloorHalf(minX + maxX), -FloorHalf(minY + maxY));
        }

        private static bool HoldsStation(DmmCell cell)
        {
            foreach (DmmAtom atom in cell.Atoms)
            {
                string path = atom.Path;
                if (string.IsNullOrEmpty(path) || path.StartsWith("/area", StringComparison.Ordinal)
                    || path.StartsWith("/turf/space", StringComparison.Ordinal) || path.StartsWith("/turf/open/space", StringComparison.Ordinal))
                    continue;

                return true;
            }

            return false;
        }

        private static int FloorHalf(int sum) => sum >= 0 ? sum / 2 : -((-sum + 1) / 2);
    }
}
