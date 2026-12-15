using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Put this script on anything that need to be part of an electric circuit.
    /// This script add the game object it's on to an electric circuit.
    /// </summary>
    public class BasicElectricDevice : NetworkActor, IElectricDevice
    {
        private PlacedTileObject _tileObject;
        private IFloorAnchor _anchor;
        private bool _anchorLooked;

        // Destroyed Unity objects throw on .gameObject; callers (area/APC power) null-check TileObject.
        // Unbolted, a machine is on no tile as far as power goes. Both components come with the prefab, so each is looked
        // up once: two component searches on every read cost BoxStation's 787 lights about 6 ms an electricity tick
        // (2026-12-15). A tile object not found yet is looked for again, in case it was added after the first read.
        public PlacedTileObject TileObject
        {
            get
            {
                if (!this)
                    return null;

                if (!_anchorLooked)
                {
                    TryGetComponent(out _anchor);
                    _anchorLooked = true;
                }

                if (_anchor != null && !_anchor.Anchored)
                    return null;

                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            ElectricitySubSystem electricitySystem = SubSystems.Get<ElectricitySubSystem>();
            if (electricitySystem.IsReady)
                electricitySystem.AddElectricalElement(this);
            else
                electricitySystem.WhenReady += OnElectricitySystemSetup;
        }

        // Unregister on despawn: FishNet clears IsServer before Unity's OnDestroy, so a server-gated
        // OnDestroyed never ran and removed devices lingered until the next graph rebuild pruned them.
        public override void OnStopServer()
        {
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
            {
                electricitySystem.WhenReady -= OnElectricitySystemSetup;
                electricitySystem.RemoveElectricalElement(this);
            }

            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            // Tile icon previews DestroyImmediate prefabs that never started as server objects.
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
                electricitySystem.WhenReady -= OnElectricitySystemSetup;
        }

        private void OnElectricitySystemSetup()
        {
            ElectricitySubSystem electricitySystem = SubSystems.Get<ElectricitySubSystem>();
            electricitySystem.WhenReady -= OnElectricitySystemSetup;
            electricitySystem.AddElectricalElement(this);
        }
    }
}
