using System;
using System.Collections.Generic;
using System.Threading;
using Coimbra;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Places a saved map's tile objects for <see cref="TileMap.LoadRoutine"/>, in the saved order. Copying the prefabs was a
    /// third of BoxStation's load, so worker threads make the copies a few batches ahead (<see cref="Object.InstantiateAsync{T}(T)"/>).
    /// A batch is woken, set up and spawned within one frame, so no copy's <c>Start</c> runs before the map has placed it.
    /// </summary>
    internal sealed class TileMapLoadPlacement
    {
        // Small enough that a frame's share can end near its time budget.
        private const int BatchSize = 64;

        // About two frames' worth, so the workers stay ahead of the placing.
        private const int BatchesAhead = 8;

        private readonly TileMap _map;
        private readonly Action<string> _countSkipped;
        private readonly List<Entry> _entries = new();
        private readonly Queue<List<Copies>> _batches = new();
        private readonly Dictionary<GameObject, Queue<GameObject>> _awake = new();

        /// <param name="countSkipped">Receives the name of what couldn't be placed or restored (the map's load report).</param>
        public TileMapLoadPlacement(TileMap map, Action<string> countSkipped)
        {
            _map = map;
            _countSkipped = countSkipped;
        }

        /// <summary>Tile objects placed so far.</summary>
        public int Placed { get; private set; }

        /// <param name="migrated">The asset stands in for the saved one, so the saved setup doesn't apply to it.</param>
        public void Add(TileObjectSo asset, Vector3 position, SavedPlacedTileObject saved, bool migrated) =>
            _entries.Add(new Entry(asset, position, saved, migrated));

        /// <param name="yieldFrames">Spread over frames; without, everything is placed in one go with no worker threads (an EditMode load).</param>
        public IEnumerable<object> Run(BulkLoadPacer pacer, bool yieldFrames)
        {
            bool copyAhead = yieldFrames && UnityEngine.Application.isPlaying;
            int copied = 0;

            // A load whose map is destroyed under it is never stepped to its end when the game quits.
            CancellationToken mapGone = copyAhead ? _map.destroyCancellationToken : default;
            using CancellationTokenRegistration release = mapGone.Register(Release);
            try
            {
                for (int start = 0; start < _entries.Count; start += BatchSize)
                {
                    pacer.Placed(); // Opens the frame's share, so its first batch counts too.
                    if (copyAhead)
                    {
                        for (; copied < _entries.Count && _batches.Count <= BatchesAhead; copied += BatchSize)
                            _batches.Enqueue(StartCopies(copied));
                        Wake(_batches.Peek());
                        _batches.Dequeue(); // Only now: what a failed wake leaves behind is released with the rest.
                    }

                    for (int i = start; i < Math.Min(start + BatchSize, _entries.Count); i++)
                        Place(_entries[i]);

                    DestroyUnused();
                    if (pacer.Placed() && yieldFrames)
                        yield return null;
                    mapGone.ThrowIfCancellationRequested();
                }
            }
            finally
            {
                Release();
            }
        }

        private void Release()
        {
            DestroyUnused();
            foreach (List<Copies> batch in _batches)
            {
                foreach (Copies copies in batch)
                {
                    copies.Operation.Cancel();
                    copies.Operation.WaitForCompletion(); // Without the wait Unity crashed as it closed.
                }
            }

            _batches.Clear();
        }

        private void Place(Entry entry)
        {
            // Two objects claiming one cell (a footprint grown since the save): keep the first, report the other.
            if (TileFootprint.OverlapsOnLoad(_map, entry.Asset, entry.Position, entry.Saved.dir))
            {
                _countSkipped(entry.Asset.NameString + " (overlapping another object)");
                return;
            }

            GameObject copy = _awake.TryGetValue(PrefabOf(entry.Asset), out Queue<GameObject> copies) && copies.Count > 0 ? copies.Dequeue() : null;

            // Skipping build check here to allow loading tile objects in a non-valid order.
            _map.PlaceTileObject(entry.Asset, entry.Position, entry.Saved.dir, true, false, true, entry.Migrated ? null : entry.Saved.setup,
                _countSkipped, entry.Migrated ? 0f : entry.Saved.yaw, out GameObject _, copy);
            Placed++;
        }

        private static GameObject PrefabOf(TileObjectSo asset) => Assets.Get<GameObject>(asset.PrefabAsset);

        private List<Copies> StartCopies(int start)
        {
            Dictionary<GameObject, int> counts = new();
            for (int i = start; i < Math.Min(start + BatchSize, _entries.Count); i++)
            {
                GameObject prefab = PrefabOf(_entries[i].Asset);
                counts[prefab] = counts.GetValueOrDefault(prefab) + 1;
            }

            List<Copies> batch = new(counts.Count);
            foreach (KeyValuePair<GameObject, int> count in counts)
            {
                // Nothing edits a prefab while the game runs, so the workers may read it too.
                AsyncInstantiateOperation<GameObject> operation = Object.InstantiateAsync(count.Key, count.Value,
                    new InstantiateParameters { originalImmutable = true });
                operation.allowSceneActivation = false; // Asleep until its batch is placed.
                batch.Add(new Copies(count.Key, operation));
            }

            return batch;
        }

        private void Wake(List<Copies> batch)
        {
            foreach (Copies copies in batch)
                copies.Operation.allowSceneActivation = true;

            foreach (Copies copies in batch)
            {
                copies.Operation.WaitForCompletion();

                // Unity makes no copies while it leaves Play Mode, and UniTask still steps the load then.
                GameObject[] awake = copies.Operation.Result ?? throw new OperationCanceledException();

                // Instantiate's name for them: InstantiateAsync says "Locker (Clone)", and SteelWallDamageVfx compares names.
                string name = copies.Prefab.name + "(Clone)";
                foreach (GameObject copy in awake)
                    copy.name = name;
                _awake[copies.Prefab] = new Queue<GameObject>(awake);
            }
        }

        // The copies made for entries that were skipped.
        private void DestroyUnused()
        {
            foreach (Queue<GameObject> copies in _awake.Values)
            {
                foreach (GameObject copy in copies)
                    copy.Dispose(true);
            }

            _awake.Clear();
        }

        private readonly struct Entry
        {
            public readonly TileObjectSo Asset;
            public readonly Vector3 Position;
            public readonly SavedPlacedTileObject Saved;
            public readonly bool Migrated;

            public Entry(TileObjectSo asset, Vector3 position, SavedPlacedTileObject saved, bool migrated)
            {
                Asset = asset;
                Position = position;
                Saved = saved;
                Migrated = migrated;
            }
        }

        private readonly struct Copies
        {
            public readonly GameObject Prefab;
            public readonly AsyncInstantiateOperation<GameObject> Operation;

            public Copies(GameObject prefab, AsyncInstantiateOperation<GameObject> operation)
            {
                Prefab = prefab;
                Operation = operation;
            }
        }
    }
}
