// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Threading; // CorvaxGoob-DecalDelta
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Chunking;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Content.Shared._CorvaxGoob.CCCVars; // CorvaxGoob-DecalSendInterval
using Microsoft.Extensions.ObjectPool;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Threading;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;
using ChunkIndicesEnumerator = Robust.Shared.Map.Enumerators.ChunkIndicesEnumerator;

namespace Content.Server.Decals
{
    public sealed class DecalSystem : SharedDecalSystem
    {
        [Dependency] private readonly IPlayerManager _playerManager = default!;
        [Dependency] private readonly IAdminManager _adminManager = default!;
        [Dependency] private readonly IParallelManager _parMan = default!;
        [Dependency] private readonly ChunkingSystem _chunking = default!;
        [Dependency] private readonly IConfigurationManager _conf = default!;
        [Dependency] private readonly IGameTiming _timing = default!;
        [Dependency] private readonly IAdminLogManager _adminLogger = default!;
        [Dependency] private readonly SharedMapSystem _mapSystem = default!;
        [Dependency] private readonly SharedTransformSystem _transform = default!;
        [Dependency] private readonly TurfSystem _turf = default!;

        private readonly Dictionary<NetEntity, HashSet<Vector2i>> _dirtyChunks = new();
        private readonly Dictionary<ICommonSession, PlayerDecalState> _players = new(); // CorvaxGoob-DecalDelta

        // CorvaxGoob-DecalDelta-Start
        // Per-chunk changes accumulated since the last flush, keyed by grid and chunk indices.
        private readonly Dictionary<NetEntity, Dictionary<Vector2i, DecalChunkDelta>> _pendingDeltas = new();
        // Snapshot of _pendingDeltas for the current flush. Read-only while UpdatePlayer jobs run in parallel.
        private readonly Dictionary<NetEntity, Dictionary<Vector2i, DecalChunkDelta>> _flushDeltas = new();
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);
        private const int RefreshesPerTick = 2;
        private const int MaxQueuedGridRefreshes = 16;
        private int _refreshBudget;

        private sealed class PlayerDecalState
        {
            public readonly Dictionary<NetEntity, HashSet<Vector2i>> VisibleChunks = new();
            public bool RefreshRequested;
            public TimeSpan NextRefresh;
            public bool FullRefreshRequested;
            public readonly List<NetEntity> GridRefreshes = new();
        }
        // CorvaxGoob-DecalDelta-End
        private static readonly Vector2 _boundsMinExpansion = new(0.01f, 0.01f);
        private static readonly Vector2 _boundsMaxExpansion = new(1.01f, 1.01f);

        private UpdatePlayerJob _updateJob;
        private List<ICommonSession> _sessions = new();

        // CorvaxGoob-DecalSendInterval-Start
        private float _sendInterval;
        private float _sendAccumulator;
        private bool _flushDirtyChunks;
        // CorvaxGoob-DecalSendInterval-End

        // If this ever gets parallelised then you'll want to increase the pooled count.
        private ObjectPool<HashSet<Vector2i>> _chunkIndexPool =
            new DefaultObjectPool<HashSet<Vector2i>>(
                new DefaultPooledObjectPolicy<HashSet<Vector2i>>(), 64);

        private ObjectPool<Dictionary<NetEntity, HashSet<Vector2i>>> _chunkViewerPool =
            new DefaultObjectPool<Dictionary<NetEntity, HashSet<Vector2i>>>(
                new DefaultPooledObjectPolicy<Dictionary<NetEntity, HashSet<Vector2i>>>(), 64);

        public override void Initialize()
        {
            base.Initialize();

            _updateJob = new UpdatePlayerJob()
            {
                System = this,
                Sessions = _sessions,
            };

            _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
            SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);

            SubscribeNetworkEvent<RequestDecalPlacementEvent>(OnDecalPlacementRequest);
            SubscribeNetworkEvent<RequestDecalRemovalEvent>(OnDecalRemovalRequest);
            SubscribeNetworkEvent<RequestDecalChunkRefreshEvent>(OnChunkRefreshRequest); // CorvaxGoob-DecalDelta
            SubscribeLocalEvent<PostGridSplitEvent>(OnGridSplit);

            Subs.CVar(_conf, CVars.NetPVS, OnPvsToggle, true);
            Subs.CVar(_conf, CCCVars.DecalSendInterval, value => _sendInterval = value, true); // CorvaxGoob-DecalSendInterval
        }

        private void OnPvsToggle(bool value)
        {
            if (value == PvsEnabled)
                return;

            PvsEnabled = value;

            // CorvaxGoob-DecalDelta-Start
            // Deltas are only used by the PVS event path; drop anything left over from the other mode.
            _pendingDeltas.Clear();
            // CorvaxGoob-DecalDelta-End

            if (value)
                return;

            // CorvaxGoob-DecalDelta-Start
            _sessions.Clear();
            foreach (var player in _players.Values)
            {
                ClearVisibleChunks(player);
                player.RefreshRequested = true;
                player.NextRefresh = default;
            }
            // CorvaxGoob-DecalDelta-End

            var query = AllEntityQuery<DecalGridComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out var grid, out var meta))
            {
                grid.ForceTick = _timing.CurTick;
                Dirty(uid, grid, meta);
            }
        }

        private void OnGridSplit(ref PostGridSplitEvent ev)
        {
            if (!TryComp(ev.OldGrid, out DecalGridComponent? oldComp))
                return;

            if (!TryComp(ev.Grid, out DecalGridComponent? newComp))
                return;

            // Transfer decals over to the new grid.
            var enumerator = _mapSystem.GetAllTilesEnumerator(ev.Grid, Comp<MapGridComponent>(ev.Grid));

            var oldChunkCollection = oldComp.ChunkCollection.ChunkCollection;
            var chunkCollection = newComp.ChunkCollection.ChunkCollection;

            while (enumerator.MoveNext(out var tile))
            {
                var tilePos = (Vector2) tile.Value.GridIndices;
                var chunkIndices = GetChunkIndices(tilePos);

                if (!oldChunkCollection.TryGetValue(chunkIndices, out var oldChunk))
                    continue;

                var bounds = new Box2(tilePos - _boundsMinExpansion, tilePos + _boundsMaxExpansion);
                var toRemove = new RemQueue<uint>();

                foreach (var (oldDecalId, decal) in oldChunk.Decals)
                {
                    if (!bounds.Contains(decal.Coordinates))
                        continue;

                    var newDecalId = newComp.ChunkCollection.NextDecalId++;
                    var newChunk = chunkCollection.GetOrNew(chunkIndices);
                    newChunk.Decals[newDecalId] = decal;
                    newComp.DecalIndex[newDecalId] = chunkIndices;
                    RecordDecalChanged(ev.Grid, chunkIndices, newDecalId, decal); // CorvaxGoob-DecalDelta
                    toRemove.Add(oldDecalId);
                }

                foreach (var oldDecalId in toRemove)
                {
                    oldChunk.Decals.Remove(oldDecalId);
                    oldComp.DecalIndex.Remove(oldDecalId);
                    RecordDecalRemoved(ev.OldGrid, chunkIndices, oldDecalId); // CorvaxGoob-DecalDelta
                }

                DirtyChunk(ev.Grid, chunkIndices, chunkCollection.GetOrNew(chunkIndices));

                if (oldChunk.Decals.Count == 0)
                    oldChunkCollection.Remove(chunkIndices);

                if (toRemove.List?.Count > 0)
                    DirtyChunk(ev.OldGrid, chunkIndices, oldChunk);
            }
        }

        public override void Shutdown()
        {
            base.Shutdown();

            _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;
        }

        private void OnTileChanged(ref TileChangedEvent args)
        {
            if (!TryComp(args.Entity, out DecalGridComponent? grid))
                return;

            var toDelete = new HashSet<uint>();

            foreach (var change in args.Changes)
            {
                if (!_turf.IsSpace(change.NewTile))
                    continue;

                var indices = GetChunkIndices(change.GridIndices);

                if (!grid.ChunkCollection.ChunkCollection.TryGetValue(indices, out var chunk))
                    continue;

                toDelete.Clear();

                foreach (var (uid, decal) in chunk.Decals)
                {
                    if (new Vector2((int)Math.Floor(decal.Coordinates.X), (int)Math.Floor(decal.Coordinates.Y)) ==
                        change.GridIndices)
                    {
                        toDelete.Add(uid);
                    }
                }

                if (toDelete.Count == 0)
                    continue;

                foreach (var decalId in toDelete)
                {
                    grid.DecalIndex.Remove(decalId);
                    chunk.Decals.Remove(decalId);
                    RecordDecalRemoved(args.Entity, indices, decalId); // CorvaxGoob-DecalDelta
                }

                DirtyChunk(args.Entity, indices, chunk);
                if (chunk.Decals.Count == 0)
                    grid.ChunkCollection.ChunkCollection.Remove(indices);
            }
        }

        // CorvaxGoob-DecalDelta-Start
        private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs e)
        {
            switch (e.NewStatus)
            {
                case SessionStatus.InGame:
                    var player = _players.GetOrNew(e.Session);
                    player.RefreshRequested = true;
                    player.NextRefresh = default;
                    break;
                case SessionStatus.Disconnected:
                    if (_players.Remove(e.Session, out var disconnected))
                        ClearVisibleChunks(disconnected);
                    break;
            }
        }

        private void OnChunkRefreshRequest(RequestDecalChunkRefreshEvent ev, EntitySessionEventArgs args)
        {
            if (!PvsEnabled || args.SenderSession is not { Status: SessionStatus.InGame } session ||
                !_players.TryGetValue(session, out var player) || player.RefreshRequested || player.FullRefreshRequested)
                return;

            if (ev.Grid is { } grid)
            {
                if (player.GridRefreshes.Contains(grid))
                    return;

                if (player.GridRefreshes.Count < MaxQueuedGridRefreshes)
                {
                    player.GridRefreshes.Add(grid);
                    return;
                }
            }

            player.GridRefreshes.Clear();
            player.FullRefreshRequested = true;
        }

        private void ClearVisibleChunks(PlayerDecalState player)
        {
            foreach (var indices in player.VisibleChunks.Values)
            {
                indices.Clear();
                _chunkIndexPool.Return(indices);
            }

            player.VisibleChunks.Clear();
        }
        // CorvaxGoob-DecalDelta-End

        private void OnDecalPlacementRequest(RequestDecalPlacementEvent ev, EntitySessionEventArgs eventArgs)
        {
            if (eventArgs.SenderSession is not { } session)
                return;

            // bad
            if (!_adminManager.HasAdminFlag(session, AdminFlags.Spawn))
                return;

            var coordinates = GetCoordinates(ev.Coordinates);

            if (!coordinates.IsValid(EntityManager))
                return;

            if (!TryAddDecal(ev.Decal, coordinates, out _))
                return;

            if (eventArgs.SenderSession.AttachedEntity != null)
            {
                _adminLogger.Add(LogType.CrayonDraw, LogImpact.Low,
                    $"{ToPrettyString(eventArgs.SenderSession.AttachedEntity.Value):actor} drew a {ev.Decal.Color} {ev.Decal.Id} at {ev.Coordinates}");
            }
            else
            {
                _adminLogger.Add(LogType.CrayonDraw, LogImpact.Low,
                    $"{eventArgs.SenderSession.Name} drew a {ev.Decal.Color} {ev.Decal.Id} at {ev.Coordinates}");
            }
        }

        private void OnDecalRemovalRequest(RequestDecalRemovalEvent ev, EntitySessionEventArgs eventArgs)
        {
            if (eventArgs.SenderSession is not { } session)
                return;

            // bad
            if (!_adminManager.HasAdminFlag(session, AdminFlags.Spawn))
                return;

            var coordinates = GetCoordinates(ev.Coordinates);

            if (!coordinates.IsValid(EntityManager))
                return;

            var gridId = _transform.GetGrid(coordinates);

            if (gridId == null)
                return;

            // remove all decals on the same tile
            foreach (var (decalId, decal) in GetDecalsInRange(gridId.Value, ev.Coordinates.Position))
            {
                if (eventArgs.SenderSession.AttachedEntity != null)
                {
                    _adminLogger.Add(LogType.CrayonDraw, LogImpact.Low,
                        $"{ToPrettyString(eventArgs.SenderSession.AttachedEntity.Value):actor} removed a {decal.Color} {decal.Id} at {ev.Coordinates}");
                }
                else
                {
                    _adminLogger.Add(LogType.CrayonDraw, LogImpact.Low,
                        $"{eventArgs.SenderSession.Name} removed a {decal.Color} {decal.Id} at {ev.Coordinates}");
                }

                RemoveDecal(gridId.Value, decalId);
            }
        }

        protected override void DirtyChunk(EntityUid uid, Vector2i chunkIndices, DecalChunk chunk)
        {
            var id = GetNetEntity(uid);
            chunk.LastModified = _timing.CurTick;
            if(!_dirtyChunks.ContainsKey(id))
                _dirtyChunks[id] = new HashSet<Vector2i>();
            _dirtyChunks[id].Add(chunkIndices);
        }

        public bool TryAddDecal(string id, EntityCoordinates coordinates, out uint decalId, Color? color = null, Angle? rotation = null, int zIndex = 0, bool cleanable = false)
        {
            rotation ??= Angle.Zero;
            var decal = new Decal(coordinates.Position, id, color, rotation.Value, zIndex, cleanable);

            return TryAddDecal(decal, coordinates, out decalId);
        }

        public bool TryAddDecal(Decal decal, EntityCoordinates coordinates, out uint decalId)
        {
            decalId = 0;

            if (!PrototypeManager.HasIndex<DecalPrototype>(decal.Id))
                return false;

            var gridId = _transform.GetGrid(coordinates);
            if (!TryComp(gridId, out MapGridComponent? grid))
                return false;

            if (_turf.IsSpace(_mapSystem.GetTileRef(gridId.Value, grid, coordinates)))
                return false;

            if (!TryComp(gridId, out DecalGridComponent? comp))
                return false;

            decalId = comp.ChunkCollection.NextDecalId++;
            var chunkIndices = GetChunkIndices(decal.Coordinates);
            var chunk = comp.ChunkCollection.ChunkCollection.GetOrNew(chunkIndices);
            chunk.Decals[decalId] = decal;
            comp.DecalIndex[decalId] = chunkIndices;
            RecordDecalChanged(gridId.Value, chunkIndices, decalId, decal); // CorvaxGoob-DecalDelta
            DirtyChunk(gridId.Value, chunkIndices, chunk);

            // CorvaxGoob-Start-Footprint-Refactoring
            var addedEv = new DecalAddedEvent(gridId.Value, decalId, decal);
            RaiseLocalEvent(gridId.Value, ref addedEv);
            // CorvaxGoob-End-Footprint-Refactoring

            return true;
        }

        public override bool RemoveDecal(EntityUid gridId, uint decalId, DecalGridComponent? component = null)
            => RemoveDecalInternal(gridId, decalId, out _, component);

        // CorvaxGoob-Start-Footprint-Refactoring
        protected override void OnDecalRemoved(EntityUid gridId, uint decalId, DecalGridComponent component, Vector2i indices, DecalChunk chunk)
        {
            base.OnDecalRemoved(gridId, decalId, component, indices, chunk);

            // CorvaxGoob-DecalDelta-Start
            RecordDecalRemoved(gridId, indices, decalId);
            // CorvaxGoob-DecalDelta-End

            var ev = new DecalRemovedEvent(gridId, decalId, indices);
            RaiseLocalEvent(gridId, ref ev);
        }
        // CorvaxGoob-End-Footprint-Refactoring

        public override HashSet<(uint Index, Decal Decal)> GetDecalsInRange(EntityUid gridId, Vector2 position, float distance = 0.75f, Func<Decal, bool>? validDelegate = null)
        {
            var decalIds = new HashSet<(uint, Decal)>();
            var chunkCollection = ChunkCollection(gridId);
            var chunkIndices = GetChunkIndices(position);
            if (chunkCollection == null || !chunkCollection.TryGetValue(chunkIndices, out var chunk))
                return decalIds;

            foreach (var (uid, decal) in chunk.Decals)
            {
                if ((position - decal.Coordinates - new Vector2(0.5f, 0.5f)).Length() > distance)
                    continue;

                if (validDelegate == null || validDelegate(decal))
                {
                    decalIds.Add((uid, decal));
                }
            }

            return decalIds;
        }

        public HashSet<(uint Index, Decal Decal)> GetDecalsIntersecting(EntityUid gridUid, Box2 bounds, DecalGridComponent? component = null)
        {
            var decalIds = new HashSet<(uint, Decal)>();
            var chunkCollection = ChunkCollection(gridUid, component);

            if (chunkCollection == null)
                return decalIds;

            var chunks = new ChunkIndicesEnumerator(bounds, ChunkSize);

            while (chunks.MoveNext(out var chunkOrigin))
            {
                if (!chunkCollection.TryGetValue(chunkOrigin.Value, out var chunk))
                    continue;

                foreach (var (id, decal) in chunk.Decals)
                {
                    if (!bounds.Contains(decal.Coordinates))
                        continue;

                    decalIds.Add((id, decal));
                }
            }

            return decalIds;
        }

        /// <summary>
        ///     Changes a decals position. Note this will actually result in a new decal being created, possibly on a new grid or chunk.
        /// </summary>
        /// <remarks>
        ///     If the new position is invalid, this will result in the decal getting deleted.
        /// </remarks>
        public bool SetDecalPosition(EntityUid gridId, uint decalId, EntityCoordinates coordinates, DecalGridComponent? comp = null)
        {
            if (!Resolve(gridId, ref comp))
                return false;

            if (!RemoveDecalInternal(gridId, decalId, out var removed, comp))
                return false;

            return TryAddDecal(removed.WithCoordinates(coordinates.Position), coordinates, out _);
        }

        private bool ModifyDecal(EntityUid gridId, uint decalId, Func<Decal, Decal> modifyDecal, DecalGridComponent? comp = null)
        {
            if (!Resolve(gridId, ref comp))
                return false;

            if (!comp.DecalIndex.TryGetValue(decalId, out var indices))
                return false;

            var chunk = comp.ChunkCollection.ChunkCollection[indices];
            var decal = chunk.Decals[decalId];
            // CorvaxGoob-DecalDelta-Start
            var newDecal = modifyDecal(decal);
            chunk.Decals[decalId] = newDecal;
            RecordDecalChanged(gridId, indices, decalId, newDecal);
            // CorvaxGoob-DecalDelta-End
            DirtyChunk(gridId, indices, chunk);
            return true;
        }

        public bool SetDecalColor(EntityUid gridId, uint decalId, Color? value, DecalGridComponent? comp = null)
            => ModifyDecal(gridId, decalId, x => x.WithColor(value), comp);

        public bool SetDecalRotation(EntityUid gridId, uint decalId, Angle value, DecalGridComponent? comp = null)
            => ModifyDecal(gridId, decalId, x => x.WithRotation(value), comp);

        public bool SetDecalZIndex(EntityUid gridId, uint decalId, int value, DecalGridComponent? comp = null)
            => ModifyDecal(gridId, decalId, x => x.WithZIndex(value), comp);

        public bool SetDecalCleanable(EntityUid gridId, uint decalId, bool value, DecalGridComponent? comp = null)
            => ModifyDecal(gridId, decalId, x => x.WithCleanable(value), comp);

        public bool SetDecalId(EntityUid gridId, uint decalId, string id, DecalGridComponent? comp = null)
        {
            if (!PrototypeManager.HasIndex<DecalPrototype>(id))
                throw new ArgumentOutOfRangeException($"Tried to set decal id to invalid prototypeid: {id}");

            return ModifyDecal(gridId, decalId, x => x.WithId(id), comp);
        }

        public override void Update(float frameTime)
        {
            base.Update(frameTime);

            // CorvaxGoob-DecalSendInterval-Start
            // CorvaxGoob-DecalDelta: Batch changes instead of resending updates every tick.
            _sendAccumulator += frameTime;
            _flushDirtyChunks = _sendAccumulator >= _sendInterval;
            if (_flushDirtyChunks)
            {
                _sendAccumulator = 0;
                FlushDirtyChunks();
            }
            // CorvaxGoob-DecalSendInterval-End

            // CorvaxGoob-DecalDelta-Start
            if (PvsEnabled)
            {
                _sessions.Clear();

                foreach (var session in _playerManager.Sessions)
                {
                    if (session.Status != SessionStatus.InGame)
                        continue;

                    _players.GetOrNew(session); // CorvaxGoob-DecalDelta
                    _sessions.Add(session);
                }

                if (_sessions.Count > 0)
                {
                    _refreshBudget = RefreshesPerTick;
                    _parMan.ProcessNow(_updateJob, _sessions.Count);
                }
            }

            if (_flushDirtyChunks) // CorvaxGoob-DecalSendInterval
            {
                _dirtyChunks.Clear();
                _flushDeltas.Clear();
            }
            // CorvaxGoob-DecalDelta-End
        }

        // CorvaxGoob-DecalSendInterval-Start
        private void FlushDirtyChunks()
        {
            foreach (var (netGrid, indices) in _dirtyChunks)
            {
                if (!TryGetEntity(netGrid, out var uid) || !TryComp(uid, out DecalGridComponent? decals))
                    continue;

                // Delta states only include chunks modified after the client's last acked tick, so restamp delayed changes
                foreach (var index in indices)
                {
                    if (decals.ChunkCollection.ChunkCollection.TryGetValue(index, out var chunk))
                        chunk.LastModified = _timing.CurTick;
                }

                Dirty(uid.Value, decals);
            }

            // CorvaxGoob-DecalDelta-Start
            if (!PvsEnabled)
                return;

            // All UpdatePlayer jobs read the same snapshot during this flush.
            _flushDeltas.Clear();
            foreach (var (netGrid, chunks) in _pendingDeltas)
            {
                if (!TryGetEntity(netGrid, out _))
                    continue;

                _flushDeltas[netGrid] = chunks;
            }

            _pendingDeltas.Clear();
            // CorvaxGoob-DecalDelta-End
        }
        // CorvaxGoob-DecalSendInterval-End

        // CorvaxGoob-DecalDelta-Start
        public void UpdatePlayer(ICommonSession session)
        {
            var player = _players[session];
            var now = _timing.RealTime;
            var chunksInRange = _chunking.GetChunksForSession(session, ChunkSize, _chunkIndexPool, _chunkViewerPool);
            for (var i = player.GridRefreshes.Count - 1; i >= 0; i--)
            {
                if (!chunksInRange.ContainsKey(player.GridRefreshes[i]))
                    player.GridRefreshes.RemoveAt(i);
            }

            DecalChunkUpdateEvent? update = null;
            NetEntity? refreshGrid = null;
            if (player.RefreshRequested ||
                (player.FullRefreshRequested || player.GridRefreshes.Count != 0) && now >= player.NextRefresh &&
                Interlocked.Decrement(ref _refreshBudget) >= 0)
            {
                if (player.RefreshRequested || player.FullRefreshRequested)
                {
                    ClearVisibleChunks(player);
                    update = new DecalChunkUpdateEvent { Reset = true };
                    player.GridRefreshes.Clear();
                }
                else
                {
                    refreshGrid = player.GridRefreshes[0];
                    player.GridRefreshes.RemoveAt(0);
                }

                player.RefreshRequested = false;
                player.FullRefreshRequested = false;
                player.NextRefresh = now + RefreshInterval;
            }

            var previouslySent = player.VisibleChunks;

            foreach (var (netGrid, indices) in chunksInRange)
            {
                if (!TryGetEntity(netGrid, out var grid) || !TryComp(grid, out DecalGridComponent? component))
                {
                    indices.Clear();
                    continue;
                }

                var chunks = component.ChunkCollection.ChunkCollection;
                // Track only actual baselines. An empty chunk entering view needs no packet.
                indices.RemoveWhere(index => !chunks.TryGetValue(index, out var chunk) || chunk.Decals.Count == 0);
                if (indices.Count == 0)
                    continue;

                previouslySent.Remove(netGrid, out var previousIndices);
                HashSet<Vector2i>? dirty = null;
                Dictionary<Vector2i, DecalChunkDelta>? deltas = null;
                if (_flushDirtyChunks && _dirtyChunks.TryGetValue(netGrid, out dirty))
                    _flushDeltas.TryGetValue(netGrid, out deltas);

                foreach (var index in indices)
                {
                    var wasSent = previousIndices?.Remove(index) == true;
                    if (netGrid != refreshGrid && wasSent && (dirty == null || !dirty.Contains(index)))
                        continue;

                    update ??= new DecalChunkUpdateEvent();
                    if (netGrid != refreshGrid && wasSent && deltas != null && deltas.TryGetValue(index, out var delta) && !delta.IsEmpty)
                        update.Deltas.GetOrNew(netGrid)[index] = delta;
                    else
                        update.Data.GetOrNew(netGrid)[index] = chunks[index];
                }

                if (previousIndices is { Count: > 0 })
                    (update ??= new DecalChunkUpdateEvent()).RemovedChunks.Add(netGrid, previousIndices);
                else if (previousIndices != null)
                    _chunkIndexPool.Return(previousIndices);
            }

            // The entries still in previouslySent are grids with no remaining visible chunks.
            foreach (var (netGrid, indices) in previouslySent)
                (update ??= new DecalChunkUpdateEvent()).RemovedChunks.Add(netGrid, indices);

            previouslySent.Clear();
            foreach (var (netGrid, indices) in chunksInRange)
            {
                if (indices.Count != 0)
                    previouslySent.Add(netGrid, indices);
                else
                    _chunkIndexPool.Return(indices);
            }

            chunksInRange.Clear();
            _chunkViewerPool.Return(chunksInRange);

            if (update == null)
                return;

            RaiseNetworkEvent(update, session);
            foreach (var indices in update.RemovedChunks.Values)
            {
                indices.Clear();
                _chunkIndexPool.Return(indices);
            }
        }

        /// <summary>
        ///     Records an added or modified decal so the next flush can send it as a delta
        ///     instead of resending the whole chunk.
        /// </summary>
        private void RecordDecalChanged(EntityUid grid, Vector2i chunkIndices, uint decalId, Decal decal)
        {
            if (!PvsEnabled)
                return;

            var netGrid = GetNetEntity(grid);

            if (!_pendingDeltas.TryGetValue(netGrid, out var chunks))
                _pendingDeltas[netGrid] = chunks = new();

            if (!chunks.TryGetValue(chunkIndices, out var delta))
                chunks[chunkIndices] = delta = new();

            delta.Changed[decalId] = decal;
            delta.Removed.Remove(decalId);
        }

        /// <summary>
        ///     Records a removed decal so the next flush can tell the client to drop it.
        /// </summary>
        private void RecordDecalRemoved(EntityUid grid, Vector2i chunkIndices, uint decalId)
        {
            if (!PvsEnabled)
                return;

            var netGrid = GetNetEntity(grid);

            if (!_pendingDeltas.TryGetValue(netGrid, out var chunks))
                _pendingDeltas[netGrid] = chunks = new();

            if (!chunks.TryGetValue(chunkIndices, out var delta))
                chunks[chunkIndices] = delta = new();

            delta.Changed.Remove(decalId);
            delta.Removed.Add(decalId);
        }
        // CorvaxGoob-DecalDelta-End

        #region Jobs

        /// <summary>
        /// Updates per-player data for decals.
        /// </summary>
        private record struct UpdatePlayerJob : IParallelRobustJob
        {
            public int BatchSize => 2;

            public DecalSystem System;

            public List<ICommonSession> Sessions;

            public void Execute(int index)
            {
                System.UpdatePlayer(Sessions[index]);
            }
        }

        #endregion
    }
}