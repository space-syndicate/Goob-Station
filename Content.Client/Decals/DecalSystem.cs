// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Decals.Overlays;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.GameStates; // CorvaxGoob-DecalDelta
using Robust.Client.Graphics;
using Robust.Shared; // CorvaxGoob-DecalDelta
using Robust.Shared.Configuration; // CorvaxGoob-DecalDelta
using Robust.Shared.GameStates;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Client.Decals
{
    public sealed class DecalSystem : SharedDecalSystem
    {
        // CorvaxGoob-DecalDelta-Start
        [Dependency] private readonly IConfigurationManager _configuration = default!;
        [Dependency] private readonly IClientGameStateManager _gameState = default!;
        // CorvaxGoob-DecalDelta-End
        [Dependency] private readonly IOverlayManager _overlayManager = default!;
        [Dependency] private readonly SpriteSystem _sprites = default!;

        private DecalOverlay? _overlay;

        private HashSet<uint> _removedUids = new();
        private readonly List<Vector2i> _removedChunks = new();
        // CorvaxGoob-DecalDelta-Start
        // Decal events can arrive before the grid component is ready to receive them.
        private readonly Dictionary<NetEntity, Dictionary<Vector2i, DecalChunk>> _pendingChunks = new();
        // CorvaxGoob-DecalDelta-End

        public override void Initialize()
        {
            base.Initialize();

            _overlay = new DecalOverlay(_sprites, EntityManager, PrototypeManager);
            _overlayManager.AddOverlay(_overlay);

            SubscribeLocalEvent<DecalGridComponent, ComponentHandleState>(OnHandleState);
            SubscribeLocalEvent<DecalGridComponent, ComponentShutdown>(OnGridShutdown); // CorvaxGoob-DecalDelta
            SubscribeNetworkEvent<DecalChunkUpdateEvent>(OnChunkUpdate);
            // CorvaxGoob-DecalDelta-Start
            Subs.CVar(_configuration, CVars.NetPVS, OnPvsChanged, true);
            _gameState.GameStateApplied += OnGameStateApplied;
            // CorvaxGoob-DecalDelta-End
        }

        public void ToggleOverlay()
        {
            if (_overlay == null)
                return;

            if (_overlayManager.HasOverlay<DecalOverlay>())
            {
                _overlayManager.RemoveOverlay(_overlay);
            }
            else
            {
                _overlayManager.AddOverlay(_overlay);
            }
        }

        public override void Shutdown()
        {
            base.Shutdown();
            // CorvaxGoob-DecalDelta-Start
            _gameState.GameStateApplied -= OnGameStateApplied;
            _pendingChunks.Clear();
            // CorvaxGoob-DecalDelta-End

            if (_overlay == null)
                return;

            _overlayManager.RemoveOverlay(_overlay);
        }

        protected override void OnDecalRemoved(EntityUid gridId, uint decalId, DecalGridComponent component, Vector2i indices, DecalChunk chunk)
        {
            base.OnDecalRemoved(gridId, decalId, component, indices, chunk);
            DebugTools.Assert(chunk.Decals.ContainsKey(decalId));
            chunk.Decals.Remove(decalId);
        }

        private void OnHandleState(EntityUid gridUid, DecalGridComponent gridComp, ref ComponentHandleState args)
        {
            // is this a delta or full state?
            _removedChunks.Clear();
            Dictionary<Vector2i, DecalChunk> modifiedChunks;

            switch (args.Current)
            {
                case DecalGridDeltaState delta:
                {
                    modifiedChunks = delta.ModifiedChunks;
                    foreach (var key in gridComp.ChunkCollection.ChunkCollection.Keys)
                    {
                        if (!delta.AllChunks.Contains(key))
                            _removedChunks.Add(key);
                    }

                    break;
                }
                case DecalGridState state:
                {
                    modifiedChunks = state.Chunks;
                    foreach (var key in gridComp.ChunkCollection.ChunkCollection.Keys)
                    {
                        if (!state.Chunks.ContainsKey(key))
                            _removedChunks.Add(key);
                    }

                    break;
                }
                default:
                    return;
            }

            if (_removedChunks.Count > 0)
                RemoveChunks(gridUid, gridComp, _removedChunks);

            if (modifiedChunks.Count > 0)
                UpdateChunks(gridUid, gridComp, modifiedChunks);
        }

        // CorvaxGoob-DecalDelta-Start
        private void OnPvsChanged(bool enabled)
        {
            if (PvsEnabled == enabled)
                return;

            PvsEnabled = enabled;
            _pendingChunks.Clear();
            if (!enabled)
                return;

            // The component-state path may have populated chunks outside decal visibility.
            var grids = AllEntityQuery<DecalGridComponent>();
            while (grids.MoveNext(out var grid, out var component))
                RemoveChunks(grid, component, component.ChunkCollection.ChunkCollection.Keys);
        }

        private void OnGridShutdown(EntityUid grid, DecalGridComponent component, ref ComponentShutdown args)
        {
            var chunks = component.ChunkCollection.ChunkCollection;
            if (!PvsEnabled || chunks.Count == 0 || IsClientSide(grid))
                return;

            // A stopped component can remain attached until deferred removal. Keep its chunks
            // and the pending chunks independent while newer network events update the latter.
            var pending = new Dictionary<Vector2i, DecalChunk>(chunks.Count);
            foreach (var (indices, chunk) in chunks)
                pending.Add(indices, new DecalChunk(chunk));

            _pendingChunks[GetNetEntity(grid)] = pending;
        }

        private bool TryGetRunningGrid(NetEntity netGrid, out Entity<DecalGridComponent> grid)
        {
            if (TryGetEntity(netGrid, out var uid) &&
                TryComp(uid, out DecalGridComponent? component) &&
                component.LifeStage == ComponentLifeStage.Running)
            {
                grid = (uid.Value, component);
                return true;
            }

            grid = default;
            return false;
        }

        private void OnGameStateApplied(GameStateAppliedArgs args)
        {
            foreach (var (netGrid, chunks) in _pendingChunks)
            {
                if (!TryGetRunningGrid(netGrid, out var grid))
                    continue;

                UpdateChunks(grid, grid.Comp, chunks);
                _pendingChunks.Remove(netGrid);
            }
        }

        private void OnChunkUpdate(DecalChunkUpdateEvent ev)
        {
            foreach (var (netGrid, updatedGridChunks) in ev.Data)
            {
                if (TryGetRunningGrid(netGrid, out var grid))
                {
                    UpdateChunks(grid, grid.Comp, updatedGridChunks);
                    continue;
                }

                if (!_pendingChunks.TryGetValue(netGrid, out var pending))
                    _pendingChunks[netGrid] = pending = new();

                foreach (var (indices, chunk) in updatedGridChunks)
                    pending[indices] = chunk;
            }

            foreach (var (netGrid, deltas) in ev.Deltas)
            {
                if (TryGetRunningGrid(netGrid, out var grid))
                {
                    ApplyChunkDeltas(grid.Comp.ChunkCollection.ChunkCollection, deltas, grid);
                }
                else if (_pendingChunks.TryGetValue(netGrid, out var pending))
                {
                    ApplyChunkDeltas(pending, deltas);
                }
            }

            foreach (var (netGrid, chunks) in ev.RemovedChunks)
            {
                if (_pendingChunks.TryGetValue(netGrid, out var pending))
                {
                    foreach (var indices in chunks)
                        pending.Remove(indices);

                    if (pending.Count == 0)
                        _pendingChunks.Remove(netGrid);
                }

                if (TryGetRunningGrid(netGrid, out var grid))
                    RemoveChunks(grid, grid.Comp, chunks);
            }
        }
        // CorvaxGoob-DecalDelta-End

        private void UpdateChunks(EntityUid gridId, DecalGridComponent gridComp, Dictionary<Vector2i, DecalChunk> updatedGridChunks)
        {
            var chunkCollection = gridComp.ChunkCollection.ChunkCollection;

            // Update any existing data / remove decals we didn't receive data for.
            foreach (var (indices, newChunkData) in updatedGridChunks)
            {
                if (chunkCollection.TryGetValue(indices, out var chunk))
                {
                    _removedUids.Clear();
                    _removedUids.UnionWith(chunk.Decals.Keys);
                    _removedUids.ExceptWith(newChunkData.Decals.Keys);
                    foreach (var removedUid in _removedUids)
                    {
                        OnDecalRemoved(gridId, removedUid, gridComp, indices, chunk);
                        gridComp.DecalIndex.Remove(removedUid);
                    }
                }

                chunkCollection[indices] = newChunkData;

                foreach (var (uid, decal) in newChunkData.Decals)
                {
                    gridComp.DecalIndex[uid] = indices;
                }
            }
        }

        // CorvaxGoob-DecalDelta-Start
        private void ApplyChunkDeltas(
            Dictionary<Vector2i, DecalChunk> chunks,
            Dictionary<Vector2i, DecalChunkDelta> deltas,
            Entity<DecalGridComponent>? grid = null)
        {
            foreach (var (indices, delta) in deltas)
            {
                if (!chunks.TryGetValue(indices, out var chunk))
                    continue;

                foreach (var uid in delta.Removed)
                {
                    if (grid is not { } entity)
                    {
                        chunk.Decals.Remove(uid);
                        continue;
                    }

                    if (chunk.Decals.ContainsKey(uid))
                    {
                        OnDecalRemoved(entity, uid, entity.Comp, indices, chunk);
                        entity.Comp.DecalIndex.Remove(uid);
                    }
                }

                foreach (var (uid, decal) in delta.Changed)
                {
                    chunk.Decals[uid] = decal;
                    if (grid is { } entity)
                        entity.Comp.DecalIndex[uid] = indices;
                }
            }
        }
        // CorvaxGoob-DecalDelta-End

        private void RemoveChunks(EntityUid gridId, DecalGridComponent gridComp, IEnumerable<Vector2i> chunks)
        {
            var chunkCollection = gridComp.ChunkCollection.ChunkCollection;

            foreach (var index in chunks)
            {
                if (!chunkCollection.TryGetValue(index, out var chunk))
                    continue;

                foreach (var decalId  in chunk.Decals.Keys)
                {
                    OnDecalRemoved(gridId, decalId, gridComp, index, chunk);
                    gridComp.DecalIndex.Remove(decalId);
                }

                chunkCollection.Remove(index);
            }
        }
    }
}