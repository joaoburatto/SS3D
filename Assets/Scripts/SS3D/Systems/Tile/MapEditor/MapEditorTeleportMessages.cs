using System;
using FishNet.Broadcast;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>Client → server: put my body on this tile (<see cref="MapEditorTeleport"/>).</summary>
    [Serializable]
    public struct MapEditorTeleportRequest : IBroadcast
    {
        public Vector2Int Cell;
    }

    /// <summary>Server → client: why the teleport was refused; empty when it went through.</summary>
    [Serializable]
    public struct MapEditorTeleportReply : IBroadcast
    {
        public string Refusal;
    }
}
