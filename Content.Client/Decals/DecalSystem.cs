// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq; // CorvaxGoob-DecalDelta
using Content.Client.Decals.Overlays;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.GameStates; // CorvaxGoob-DecalDelta
using Robust.Client.Graphics;
using Robust.Client.Replays.Playback; // CorvaxGoob-DecalDelta
using Robust.Shared; // CorvaxGoob-DecalDelta
using Robust.Shared.Configuration; // CorvaxGoob-DecalDelta
using Robust.Shared.GameStates;
using Robust.Shared.Network; // CorvaxGoob-DecalDelta
using Robust.Shared.Replays; // CorvaxGoob-DecalDelta
using Robust.Shared.Serialization.Markdown.Mapping; // CorvaxGoob-DecalDelta
using Robust.Shared.Timing; // CorvaxGoob-DecalDelta
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Client.Decals
{
    public sealed class DecalSystem : SharedDecalSystem
    {
        // CorvaxGoob-DecalDelta-Start
        [Dependency] private readonly IConfigurationManager _configuration = default!;
        [Dependency] private readonly IClientGameStateManager _gameState = default!;
        [Dependency] private readonly IGameTiming _timing = default!;
        [Dependency] private readonly IClientNetManager _net = default!;
        [Dependency] private readonly IReplayRecordingManager _recording = default!;
        [Dependency] private readonly IReplayPlaybackManager _playback = default!;
        // CorvaxGoob-DecalDelta-End
        [Dependency] private readonly IOverlayManager _overlayManager = default!;
        [Dependency] private readonly SpriteSystem _sprites = default!;

        private DecalOverlay? _overlay;

        private HashSet<uint> _removedUids = new();
        private readonly List<Vector2i> _removedChunks = new();
        // CorvaxGoob-DecalDelta-Start
        // Decal events can arrive before the grid component is ready to receive them.
        private readonly Dictionary<NetEntity, PendingGrid> _pendingChunks = new();
        private static readonly TimeSpan PendingChunkLifetime = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);
        private const int MaxDeferredRefreshes = 128;
        private const int MaxPendingChunksPerGrid = 128;
        private readonly HashSet<NetEntity> _gridRefreshes = new();
        private bool _refreshNeeded;
        private TimeSpan _nextRefresh;
        private DecalChunkUpdateEvent? _replayBaseline;
        private int _replayBaselineIndex;

        private bool ClientReplay => _playback.Replay?.ClientSideRecording == true;
        private bool ReceivesDecalEvents => PvsEnabled && (_net.IsConnected || ClientReplay);

        private sealed class PendingGrid(TimeSpan expiresAt)
        {
            public readonly TimeSpan ExpiresAt = expiresAt;
            public readonly Dictionary<Vector2i, DecalChunk> Chunks = new();
        }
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
            _recording.RecordingStarted += OnRecordingStarted;
            _playback.ReplayPlaybackStarted += OnReplayStarted;
            _playback.ReplayCheckpointReset += OnReplayCheckpointReset;
            _playback.ReplayPlaybackStopped += OnReplayStopped;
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
            _recording.RecordingStarted -= OnRecordingStarted;
            _playback.ReplayPlaybackStarted -= OnReplayStarted;
            _playback.ReplayCheckpointReset -= OnReplayCheckpointReset;
            _playback.ReplayPlaybackStopped -= OnReplayStopped;
            _pendingChunks.Clear();
            _gridRefreshes.Clear();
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
            _gridRefreshes.Clear();
            _refreshNeeded = enabled;
            if (enabled && _net.IsConnected)
            {
                // The server normally supplies a reset on its own when PVS is enabled.
                _nextRefresh = _timing.RealTime + RefreshInterval;
            }

            if (ReceivesDecalEvents)
                ClearVisibleChunks();
        }

        private void ClearVisibleChunks()
        {
            var grids = AllEntityQuery<DecalGridComponent>();
            while (grids.MoveNext(out var grid, out var component))
                RemoveChunks(grid, component, component.ChunkCollection.ChunkCollection.Keys);
        }

        private void OnGridShutdown(EntityUid grid, DecalGridComponent component, ref ComponentShutdown args)
        {
            var chunks = component.ChunkCollection.ChunkCollection;
            if (!ReceivesDecalEvents || chunks.Count == 0 || IsClientSide(grid) ||
                args.LifeStage >= EntityLifeStage.Terminating)
                return;

            // Deferred removal can leave the stopped component attached while events keep arriving.
            var netGrid = GetNetEntity(grid);
            var pending = GetPendingGrid(netGrid);
            if (pending == null)
                return;

            foreach (var (indices, chunk) in chunks)
            {
                if (chunk.Decals.Count != 0 && !pending.Chunks.ContainsKey(indices))
                    StorePendingChunk(netGrid, pending, indices, chunk);
            }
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

        private PendingGrid? GetPendingGrid(NetEntity netGrid)
        {
            if (_pendingChunks.TryGetValue(netGrid, out var pending))
                return pending;

            if (_net.IsConnected && _pendingChunks.Count >= MaxDeferredRefreshes)
            {
                QueueGridRefresh(netGrid);
                return null;
            }

            _pendingChunks[netGrid] = pending = new PendingGrid(_timing.RealTime + PendingChunkLifetime);
            return pending;
        }

        private void StorePendingChunk(NetEntity netGrid, PendingGrid pending, Vector2i index, DecalChunk chunk)
        {
            if (_net.IsConnected && pending.Chunks.Count >= MaxPendingChunksPerGrid && !pending.Chunks.ContainsKey(index))
            {
                QueueGridRefresh(netGrid);
                return;
            }

            pending.Chunks[index] = new DecalChunk(chunk);
        }

        private void RestorePendingGrid(NetEntity netGrid, Entity<DecalGridComponent> grid)
        {
            if (_pendingChunks.Remove(netGrid, out var pending))
                UpdateChunks(grid, grid.Comp, pending.Chunks, copyChunks: false);
        }

        private void OnGameStateApplied(GameStateAppliedArgs args)
        {
            if (!ReceivesDecalEvents)
                return;

            foreach (var netGrid in args.AppliedState.EntityDeletions.Value ?? Array.Empty<NetEntity>())
            {
                _pendingChunks.Remove(netGrid);
                _gridRefreshes.Remove(netGrid);
            }

            // A full game state can recreate entities without replaying the decal events.
            _refreshNeeded |= _net.IsConnected && args.AppliedState.FromSequence == GameTick.Zero;
            foreach (var netGrid in _pendingChunks.Keys)
            {
                if (TryGetRunningGrid(netGrid, out var grid))
                    RestorePendingGrid(netGrid, grid);
            }
        }

        public override void FrameUpdate(float frameTime)
        {
            base.FrameUpdate(frameTime);
            if (!PvsEnabled || !_net.IsConnected)
                return;

            // Advance the deadline even while the client is waiting for game states.
            var now = _timing.RealTime;
            foreach (var (netGrid, pending) in _pendingChunks)
            {
                if (pending.ExpiresAt > now)
                    continue;

                _pendingChunks.Remove(netGrid);
                QueueGridRefresh(netGrid);
            }

            if (now < _nextRefresh)
                return;

            if (_refreshNeeded)
            {
                _refreshNeeded = false;
                _nextRefresh = now + RefreshInterval;
                RaiseNetworkEvent(new RequestDecalChunkRefreshEvent());
                return;
            }

            foreach (var netGrid in _gridRefreshes)
            {
                if (!TryGetRunningGrid(netGrid, out _))
                    continue;

                _gridRefreshes.Remove(netGrid);
                _nextRefresh = now + RefreshInterval;
                RaiseNetworkEvent(new RequestDecalChunkRefreshEvent { Grid = netGrid });
                break;
            }
        }

        private void QueueGridRefresh(NetEntity netGrid)
        {
            if (!_net.IsConnected || _refreshNeeded || _gridRefreshes.Contains(netGrid))
                return;

            // A full refresh covers requests that no longer fit in the bounded set.
            if (_gridRefreshes.Count >= MaxDeferredRefreshes)
                _refreshNeeded = true;
            else
                _gridRefreshes.Add(netGrid);
        }

        private void OnChunkUpdate(DecalChunkUpdateEvent ev)
        {
            if (!ReceivesDecalEvents)
                return;

            if (ev.Reset)
            {
                _pendingChunks.Clear();
                _gridRefreshes.Clear();
                _refreshNeeded = false;
                ClearVisibleChunks();
            }

            foreach (var (netGrid, updatedGridChunks) in ev.Data)
            {
                if (TryGetRunningGrid(netGrid, out var grid))
                {
                    RestorePendingGrid(netGrid, grid);
                    UpdateChunks(grid, grid.Comp, updatedGridChunks);
                    continue;
                }

                foreach (var (indices, chunk) in updatedGridChunks)
                {
                    if ((chunk.Decals.Count != 0 || ClientReplay) && GetPendingGrid(netGrid) is { } pending)
                        StorePendingChunk(netGrid, pending, indices, chunk);
                }
            }

            // A client replay checkpoint can start after the original baseline. Keep the
            // same full-chunk recovery on the next change that the original protocol provided.
            var replayUpdate = _recording.IsRecording && ev.Deltas.Count != 0 ? new DecalChunkUpdateEvent() : null;
            foreach (var (netGrid, deltas) in ev.Deltas)
            {
                if (TryGetRunningGrid(netGrid, out var grid))
                {
                    RestorePendingGrid(netGrid, grid);
                    var chunks = grid.Comp.ChunkCollection.ChunkCollection;
                    ApplyChunkDeltas(chunks, deltas, grid);
                    if (replayUpdate != null)
                        SaveReplayChunks(replayUpdate, netGrid, chunks, deltas.Keys, keepEmpty: true);
                }
                else if (_pendingChunks.TryGetValue(netGrid, out var pending))
                {
                    if (deltas.Keys.Any(index => !pending.Chunks.ContainsKey(index)))
                        QueueGridRefresh(netGrid);

                    ApplyChunkDeltas(pending.Chunks, deltas);
                    if (replayUpdate != null)
                        SaveReplayChunks(replayUpdate, netGrid, pending.Chunks, deltas.Keys, keepEmpty: true);
                }
                else
                {
                    QueueGridRefresh(netGrid);
                }
            }

            foreach (var (netGrid, chunks) in ev.RemovedChunks)
            {
                if (_pendingChunks.TryGetValue(netGrid, out var pending))
                {
                    foreach (var indices in chunks)
                        pending.Chunks.Remove(indices);

                    if (pending.Chunks.Count == 0)
                        _pendingChunks.Remove(netGrid);
                }

                if (TryGetRunningGrid(netGrid, out var grid))
                    RemoveChunks(grid, grid.Comp, chunks);
            }

            if (replayUpdate is { Data.Count: > 0 })
                _recording.RecordClientMessage(replayUpdate);
        }

        private static void SaveReplayChunks(DecalChunkUpdateEvent update, NetEntity grid,
            Dictionary<Vector2i, DecalChunk> chunks, IEnumerable<Vector2i> indices, bool keepEmpty = false)
        {
            foreach (var index in indices)
            {
                if (chunks.TryGetValue(index, out var chunk) && (keepEmpty || chunk.Decals.Count != 0))
                    update.Data.GetOrNew(grid)[index] = new DecalChunk(chunk);
            }
        }

        private void OnRecordingStarted(MappingDataNode _, List<object> messages)
        {
            if (!_net.IsConnected || !PvsEnabled)
                return;

            var update = new DecalChunkUpdateEvent { Reset = true };
            var grids = AllEntityQuery<DecalGridComponent>();
            while (grids.MoveNext(out var grid, out var component))
            {
                if (component.LifeStage != ComponentLifeStage.Running || IsClientSide(grid))
                    continue;

                var chunks = component.ChunkCollection.ChunkCollection;
                SaveReplayChunks(update, GetNetEntity(grid), chunks, chunks.Keys);
            }

            foreach (var (grid, pending) in _pendingChunks)
                SaveReplayChunks(update, grid, pending.Chunks, pending.Chunks.Keys);

            messages.Add(update);
        }

        private void OnReplayStarted(MappingDataNode _, List<object> messages)
        {
            _replayBaseline = null;
            if (_playback.Replay is { ClientSideRecording: true } replay && PvsEnabled)
                RestoreReplayCheckpoint(replay);
        }

        private void OnReplayCheckpointReset()
        {
            if (_playback.Replay is not { ClientSideRecording: true } replay)
                return;

            _pendingChunks.Clear();
            _gridRefreshes.Clear();
            if (!PvsEnabled)
                return;

            RestoreReplayCheckpoint(replay);
        }

        private void RestoreReplayCheckpoint(ReplayData replay)
        {
            // Keep one snapshot to avoid rereading earlier replay blocks on forward seeks.
            if (_replayBaseline == null || _replayBaselineIndex > replay.CurrentIndex)
            {
                _replayBaseline = new DecalChunkUpdateEvent { Reset = true };
                _replayBaselineIndex = -1;
                if (replay.InitialMessages is { } initial)
                    AccumulateReplayChunks(_replayBaseline, initial.Messages);
            }

            var baseline = _replayBaseline;
            // A checkpoint applies entity states but skips the network messages at its index.
            for (var index = _replayBaselineIndex + 1; index <= replay.CurrentIndex; index++)
            {
                foreach (var deleted in replay.GetState(index).EntityDeletions.Value ?? Array.Empty<NetEntity>())
                    baseline.Data.Remove(deleted);

                AccumulateReplayChunks(baseline, replay.GetMessages(index).Messages);
                _replayBaselineIndex = index;
            }

            OnChunkUpdate(baseline);
        }

        private void AccumulateReplayChunks(DecalChunkUpdateEvent baseline, List<object> messages)
        {
            foreach (var message in messages)
            {
                if (message is not DecalChunkUpdateEvent update)
                    continue;

                if (update.Reset)
                    baseline.Data.Clear();

                foreach (var (grid, chunks) in update.Data)
                    foreach (var (index, chunk) in chunks)
                        baseline.Data.GetOrNew(grid)[index] = new DecalChunk(chunk);

                foreach (var (grid, deltas) in update.Deltas)
                    if (baseline.Data.TryGetValue(grid, out var chunks))
                        ApplyChunkDeltas(chunks, deltas);

                foreach (var (grid, indices) in update.RemovedChunks)
                {
                    if (!baseline.Data.TryGetValue(grid, out var chunks))
                        continue;

                    foreach (var index in indices)
                        chunks.Remove(index);

                    if (chunks.Count == 0)
                        baseline.Data.Remove(grid);
                }
            }
        }

        private void OnReplayStopped()
        {
            _replayBaseline = null;
            _pendingChunks.Clear();
            _gridRefreshes.Clear();
        }

        // CorvaxGoob-DecalDelta-End

        // CorvaxGoob-DecalDelta-Start
        private void UpdateChunks(EntityUid gridId, DecalGridComponent gridComp,
            Dictionary<Vector2i, DecalChunk> updatedGridChunks, bool copyChunks = true) // CorvaxGoob-DecalDelta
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

                // Net events and component states can also be held by the replay/state processors.
                chunkCollection[indices] = copyChunks ? new DecalChunk(newChunkData) : newChunkData; // CorvaxGoob-DecalDelta

                foreach (var (uid, decal) in newChunkData.Decals)
                {
                    gridComp.DecalIndex[uid] = indices;
                }
            }
        }

        private void ApplyChunkDeltas(
            Dictionary<Vector2i, DecalChunk> chunks,
            Dictionary<Vector2i, DecalChunkDelta> deltas,
            Entity<DecalGridComponent>? grid = null)
        {
            foreach (var (indices, delta) in deltas)
            {
                if (!chunks.TryGetValue(indices, out var chunk))
                {
                    if (grid is { } runningGrid)
                        QueueGridRefresh(GetNetEntity(runningGrid.Owner));

                    continue;
                }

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