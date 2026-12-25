// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Respawn;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

public sealed partial class ContractorJailSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SpecialRespawnSystem _specialRespawn = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>
    /// Distance to keep from the flares and portals of other contractors, who may be after the same target.
    /// </summary>
    private const float PortalClearance = 1.5f;

    private const int MaxRandomTileAttempts = 50;

    /// <summary>
    /// Finds a place for the prisoner: the extraction zone if it is still safe, then the rest of the station.
    /// </summary>
    private bool TryGetReturnCoordinates(Entity<ContractorJailComponent> ent, out EntityCoordinates coordinates)
    {
        var zone = GetZoneTiles(ent, checkAir: true);
        if (zone.Count > 0)
        {
            coordinates = _random.Pick(zone);
            return true;
        }

        if (TryGetStationCoordinates(ent, out coordinates))
            return true;

        // Better than leaving them in the jail forever.
        zone = GetZoneTiles(ent, checkAir: false);
        if (zone.Count > 0)
        {
            coordinates = _random.Pick(zone);
            return true;
        }

        coordinates = ent.Comp.PortalCoordinates;
        return coordinates.IsValid(EntityManager)
               && _turf.TryGetTileRef(coordinates, out var tile)
               && !_turf.IsSpace(tile.Value);
    }

    /// <summary>
    /// Gets free tiles of the extraction zone that are not behind a wall from where the portal was.
    /// </summary>
    private List<EntityCoordinates> GetZoneTiles(Entity<ContractorJailComponent> ent, bool checkAir)
    {
        var tiles = new List<EntityCoordinates>();
        var zone = ent.Comp.ZoneCoordinates;

        // The grid could have been destroyed.
        if (!zone.IsValid(EntityManager)
            || !ent.Comp.PortalCoordinates.IsValid(EntityManager)
            || !TryComp<MapGridComponent>(zone.EntityId, out var grid))
            return tiles;

        var portal = _transform.ToMapCoordinates(ent.Comp.PortalCoordinates);
        var circle = new Circle(zone.Position, ent.Comp.ZoneRange);

        foreach (var tile in _map.GetLocalTilesIntersecting(zone.EntityId, grid, circle))
        {
            if (_turf.IsSpace(tile)
                || _turf.IsTileBlocked(tile, CollisionGroup.MobMask)
                || checkAir && !IsAirSafe(tile))
                continue;

            var center = _turf.GetTileCenter(tile);
            if (!IsNearExtraction(center)
                && _interaction.InRangeUnobstructed(portal,
                    _transform.ToMapCoordinates(center),
                    ent.Comp.ZoneRange * 2f))
                tiles.Add(center);
        }

        return tiles;
    }

    /// <summary>
    /// Finds a late join spawn point or any other safe tile of the station.
    /// </summary>
    private bool TryGetStationCoordinates(Entity<ContractorJailComponent> ent, out EntityCoordinates coordinates)
    {
        coordinates = EntityCoordinates.Invalid;
        if (ent.Comp.Station is not { } station || TerminatingOrDeleted(station))
            return false;

        var spawns = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var spawn, out var xform))
        {
            if (spawn.SpawnType == SpawnPointType.LateJoin
                && _station.GetOwningStation(uid, xform) == station
                && _turf.TryGetTileRef(xform.Coordinates, out var tile)
                && !_turf.IsSpace(tile.Value)
                && IsAirSafe(tile.Value))
                spawns.Add(xform.Coordinates);
        }

        if (spawns.Count > 0)
        {
            coordinates = _random.Pick(spawns);
            return true;
        }

        return _station.GetLargestGrid(station) is { } grid
               && Transform(grid).MapUid is { } map
               && _specialRespawn.TryFindRandomTile(grid, map, MaxRandomTileAttempts, out coordinates);
    }

    private bool IsAirSafe(TileRef tile)
    {
        return Transform(tile.GridUid).MapUid is { } map
               && _atmosphere.IsTileMixtureProbablySafe(tile.GridUid, map, tile.GridIndices);
    }

    private bool IsNearExtraction(EntityCoordinates coordinates)
    {
        var portals = EntityQueryEnumerator<ContractorPortalComponent, TransformComponent>();
        while (portals.MoveNext(out _, out var xform))
        {
            if (_transform.InRange(coordinates, xform.Coordinates, PortalClearance))
                return true;
        }

        var flares = EntityQueryEnumerator<ContractorFlareComponent, TransformComponent>();
        while (flares.MoveNext(out _, out var xform))
        {
            if (_transform.InRange(coordinates, xform.Coordinates, PortalClearance))
                return true;
        }

        return false;
    }
}
