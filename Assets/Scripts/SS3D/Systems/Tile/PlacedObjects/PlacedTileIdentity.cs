using System;
using FishNet.Serializing;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// What a placed tile object is and where it was placed, sent to clients as one value. It was nine SyncVars: every object
    /// of a loading station set up all nine, and a client applied the whole identity again for each one that arrived.
    /// </summary>
    public struct PlacedTileIdentity : IEquatable<PlacedTileIdentity>
    {
        /// <summary>Its asset's id in the <see cref="TileAssetCatalog"/>.</summary>
        public ushort AssetId;

        /// <summary>Its cell within its chunk.</summary>
        public Vector2Int Origin;

        /// <summary>Its cell in the world.</summary>
        public Vector2Int WorldOrigin;

        public Direction Direction;
        public int MapId;

        /// <summary>Degrees it is turned off <see cref="Direction"/>.</summary>
        public float Yaw;

        /// <summary>Not placed yet.</summary>
        public static PlacedTileIdentity None => new() { AssetId = TileAssetCatalog.InvalidAssetId };

        public bool Equals(PlacedTileIdentity other) =>
            AssetId == other.AssetId && Origin == other.Origin && WorldOrigin == other.WorldOrigin && Direction == other.Direction
            && MapId == other.MapId && Yaw.Equals(other.Yaw);

        public override bool Equals(object obj) => obj is PlacedTileIdentity other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(AssetId, Origin, WorldOrigin, Direction, MapId, Yaw);
    }

    /// <summary>FishNet serializer for <see cref="PlacedTileIdentity"/>. The turn is sent only where there is one.</summary>
    public static class PlacedTileIdentitySerializer
    {
        private const byte Turned = 0x80;

        public static void WritePlacedTileIdentity(this Writer writer, PlacedTileIdentity value)
        {
            bool turned = value.Yaw != 0f;
            writer.WriteUInt16Unpacked(value.AssetId);
            writer.WriteUInt8Unpacked((byte)((byte)value.Direction | (turned ? Turned : 0)));
            writer.WriteSignedPackedWhole(value.Origin.x);
            writer.WriteSignedPackedWhole(value.Origin.y);
            writer.WriteSignedPackedWhole(value.WorldOrigin.x);
            writer.WriteSignedPackedWhole(value.WorldOrigin.y);
            writer.WriteSignedPackedWhole(value.MapId);
            if (turned)
                writer.WriteSingleUnpacked(value.Yaw);
        }

        public static PlacedTileIdentity ReadPlacedTileIdentity(this Reader reader)
        {
            ushort assetId = reader.ReadUInt16Unpacked();
            byte direction = reader.ReadUInt8Unpacked();
            return new PlacedTileIdentity
            {
                AssetId = assetId,
                Direction = (Direction)(direction & ~Turned),
                Origin = ReadCell(reader),
                WorldOrigin = ReadCell(reader),
                MapId = (int)reader.ReadSignedPackedWhole(),
                Yaw = (direction & Turned) != 0 ? reader.ReadSingleUnpacked() : 0f,
            };
        }

        private static Vector2Int ReadCell(Reader reader)
        {
            int x = (int)reader.ReadSignedPackedWhole();
            int y = (int)reader.ReadSignedPackedWhole();
            return new Vector2Int(x, y);
        }
    }
}
