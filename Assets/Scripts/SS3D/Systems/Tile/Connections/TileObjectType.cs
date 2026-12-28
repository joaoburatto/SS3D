using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Generic objects are used by adjacencies to connect to each other
    /// </summary>
    public enum TileObjectGenericType
    {
        None,
        Pipe,
        Plant,
        Wall,
        Pew,
        Booth,
        Sofa,
        Table,
        Plenum,
        Floor,
        Counter,
        Cable,
        Wire,
        Door,
        Disposal,
    }

    /// <summary>
    /// Specific objects can further subdivide adjacency connections by building material used
    /// </summary>
    public enum TileObjectSpecificType
    {
        None,
        Glass,
        Poker,
        Steel,
        Wood,
        Carpet,

        /// <summary>A shuttle's base (<see cref="ShuttleHullRules.Base"/>): it joins its own kind only, so its shell closes beside the station.</summary>
        Shuttle,
    }
}