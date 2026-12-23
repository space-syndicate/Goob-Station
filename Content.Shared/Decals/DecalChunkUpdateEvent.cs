// SPDX-License-Identifier: MIT

using Robust.Shared.Serialization;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Shared.Decals
{
    // CorvaxGoob-DecalDelta-Start
    /// <summary>
    ///     Sent by the server to update a client's decal chunks.
    ///     A full chunk is sent when it first enters the client's view; after that only the
    ///     changed decals are sent as a <see cref="DecalChunkDelta"/>.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed class DecalChunkUpdateEvent : EntityEventArgs
    {
        /// <summary>
        ///     Start a fresh set of visible chunks for this session.
        /// </summary>
        public bool Reset;
        /// <summary>
        ///     Full chunk states. Used for chunks that just entered the client's view and as a
        ///     fallback when no delta is available.
        /// </summary>
        public Dictionary<NetEntity, Dictionary<Vector2i, DecalChunk>> Data = new();

        /// <summary>
        ///     Incremental updates for chunks the client already has. Only added/modified decals
        ///     and removed decal ids are included instead of the whole chunk.
        /// </summary>
        public Dictionary<NetEntity, Dictionary<Vector2i, DecalChunkDelta>> Deltas = new();

        /// <summary>
        ///     Chunks that left the client's view and should be dropped.
        /// </summary>
        public Dictionary<NetEntity, HashSet<Vector2i>> RemovedChunks = new();
    }

    /// <summary>
    ///     Incremental update for a single decal chunk.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed class DecalChunkDelta
    {
        /// <summary>
        ///     Decals that were added or modified since the last update, keyed by decal id.
        /// </summary>
        public Dictionary<uint, Decal> Changed = new();

        /// <summary>
        ///     Ids of decals that were removed since the last update.
        /// </summary>
        public HashSet<uint> Removed = new();

        /// <summary>
        ///     True when the delta carries no changes and the client can skip it.
        /// </summary>
        public bool IsEmpty => Changed.Count == 0 && Removed.Count == 0;
    }
    /// <summary>
    ///     Asks the server to resend the requesting session's currently visible decal chunks.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed class RequestDecalChunkRefreshEvent : EntityEventArgs
    {
        public NetEntity? Grid;
    }
    // CorvaxGoob-DecalDelta-End
}