using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Content.Shared.Objectives.Components;
using Content.Shared.Whitelist;
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Actions;
// CorvaxGoob-Start
using Content.Server.Antag.Components;
using Content.Server.GameTicking.Rules.Components;
// CorvaxGoob-End
using Content.Server.DoAfter;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Shitmed.Antags.Abductor;
using Content.Shared.Eye;
// CorvaxGoob-Start
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
// CorvaxGoob-End
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Interaction.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Content.Shared.Tag;
using Robust.Server.Containers;
using System.Linq; // CorvaxGoob

namespace Content.Server._Shitmed.Antags.Abductor;

public sealed partial class AbductorSystem : SharedAbductorSystem
{
    // CorvaxGoob-Start
    private static readonly EntProtoId<ObjectiveComponent> AbductObjectiveId = "AbductObjective";
    private EntityWhitelist _abductObjectiveWhitelist = default!;
    // CorvaxGoob-End
    [Dependency] private readonly StationSystem _stationSystem = default!;
    [Dependency] private readonly EntityManager _entityManager = default!;
    [Dependency] private readonly UserInterfaceSystem _uiSystem = default!;
    [Dependency] private readonly SharedEyeSystem _eye = default!;
    [Dependency] private readonly SharedMoverController _mover = default!;
    [Dependency] private readonly ActionsSystem _actions = default!;
    [Dependency] private readonly DoAfterSystem _doAfter = default!;
    [Dependency] private readonly TransformSystem _xformSys = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly ContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedVirtualItemSystem _virtualItem = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<AbductorHumanObservationConsoleComponent, BeforeActivatableUIOpenEvent>(OnBeforeActivatableUIOpen);
        SubscribeLocalEvent<AbductorHumanObservationConsoleComponent, ActivatableUIOpenAttemptEvent>(OnActivatableUIOpenAttempt);
        Subs.BuiEvents<AbductorHumanObservationConsoleComponent>(AbductorCameraConsoleUIKey.Key, subs => subs.Event<AbductorBeaconChosenBuiMsg>(OnAbductorBeaconChosenBuiMsg));
        // CorvaxGoob-Start
        _abductObjectiveWhitelist = new() { Components = [EntityManager.ComponentFactory.GetComponentName<AbductConditionComponent>()] };
        SubscribeLocalEvent<AbductorComponent, MindAddedMessage>(OnAbductorMindAdded);
        SubscribeLocalEvent<MindComponent, RoleAddedEvent>(OnAbductorRoleAdded);
        // CorvaxGoob-End
        InitializeActions();
        InitializeGizmo();
        InitializeConsole();
        InitializeVest();
        InitializeVictim();
        InitializePolymorph();
        base.Initialize();
    }

    // CorvaxGoob-Start
    private void OnAbductorMindAdded(Entity<AbductorComponent> ent, ref MindAddedMessage args)
    {
        TryAssignAbductorRuleAndObjective(ent.Owner, args.Mind.Owner, args.Mind.Comp);
    }

    private void OnAbductorRoleAdded(Entity<MindComponent> ent, ref RoleAddedEvent args)
    {
        if (ent.Comp.OwnedEntity is { } owned && HasComp<AbductorComponent>(owned))
            TryAssignAbductorRuleAndObjective(owned, ent.Owner, ent.Comp);
    }

    private void TryAssignAbductorRuleAndObjective(EntityUid ent, EntityUid mindId, MindComponent mind)
    {
        var gridUid = Transform(ent).GridUid;

        Entity<AntagSelectionComponent, AntagObjectivesComponent>? matchedRule = null;

        var query = EntityQueryEnumerator<AntagSelectionComponent, AntagObjectivesComponent, GameRuleComponent>();
        while (query.MoveNext(out var ruleUid, out var selection, out var objectives, out _))
        {
            var hasAbductObj = false;
            foreach (var obj in objectives.Objectives)
            {
                if (obj == AbductObjectiveId)
                {
                    hasAbductObj = true;
                    break;
                }
            }
            if (!hasAbductObj)
                continue;

            if (gridUid != null && TryComp<RuleGridsComponent>(ruleUid, out var ruleGrids))
            {
                var onRuleGrid = false;
                foreach (var g in ruleGrids.MapGrids)
                {
                    if (g == gridUid.Value)
                    {
                        onRuleGrid = true;
                        break;
                    }
                }

                if (onRuleGrid)
                {
                    matchedRule = (ruleUid, selection, objectives);
                    break;
                }
            }

            if (matchedRule == null || selection.AssignedMinds.Count < matchedRule.Value.Comp1.AssignedMinds.Count || (selection.AssignedMinds.Count == matchedRule.Value.Comp1.AssignedMinds.Count && ruleUid.Id < matchedRule.Value.Owner.Id))
                matchedRule = (ruleUid, selection, objectives);
        }

        if (matchedRule is not { } rule)
            return;

        if (!rule.Comp1.AssignedMinds.Any(x => x.Item1 == mindId))
            rule.Comp1.AssignedMinds.Add((mindId, MetaData(ent).EntityName));

        if (mind.Objectives.Any(HasComp<AbductConditionComponent>))
            return;

        foreach (var (partnerMindId, _) in rule.Comp1.AssignedMinds)
        {
            if (partnerMindId == mindId || !TryComp<MindComponent>(partnerMindId, out var partnerMind))
                continue;

            if (partnerMind.Objectives.Any(HasComp<AbductConditionComponent>))
            {
                _mind.CopyObjectives(partnerMindId, (mindId, mind), _abductObjectiveWhitelist);
                return;
            }
        }

        foreach (var objProto in rule.Comp2.Objectives)
        {
            _mind.TryAddObjective(mindId, mind, objProto);
        }
    }
    // CorvaxGoob-End

    private void OnAbductorBeaconChosenBuiMsg(Entity<AbductorHumanObservationConsoleComponent> ent, ref AbductorBeaconChosenBuiMsg args)
    {
        OnCameraExit(args.Actor);
        if (ent.Comp.RemoteEntityProto != null)
        {
            var beacon = _entityManager.GetEntity(args.Beacon.NetEnt);
            var eye = SpawnAtPosition(ent.Comp.RemoteEntityProto, Transform(beacon).Coordinates);
            ent.Comp.RemoteEntity = GetNetEntity(eye);

            if (TryComp<HandsComponent>(args.Actor, out var handsComponent))
            {
                foreach (var hand in _hands.EnumerateHands((args.Actor, handsComponent)))
                {
                    if (!_hands.TryGetHeldItem((args.Actor, handsComponent), hand, out var held))
                        continue;

                    if (HasComp<UnremoveableComponent>(held))
                        continue;

                    _hands.DoDrop((args.Actor, handsComponent), hand);
                }

                if (_virtualItem.TrySpawnVirtualItemInHand(ent.Owner, args.Actor, out var virtItem1))
                {
                    EnsureComp<UnremoveableComponent>(virtItem1.Value);
                }

                if (_virtualItem.TrySpawnVirtualItemInHand(ent.Owner, args.Actor, out var virtItem2))
                {
                    EnsureComp<UnremoveableComponent>(virtItem2.Value);
                }
            }

            var visibility = EnsureComp<VisibilityComponent>(eye);

            Dirty(ent);

            if (TryComp(args.Actor, out EyeComponent? eyeComp))
            {
                _eye.SetVisibilityMask(args.Actor, eyeComp.VisibilityMask | (int) VisibilityFlags.Abductor, eyeComp);
                _eye.SetTarget(args.Actor, eye, eyeComp);
                _eye.SetDrawFov(args.Actor, false);
                _eye.SetRotation(args.Actor, Angle.Zero, eyeComp);
                if (!HasComp<StationAiOverlayComponent>(args.Actor))
                    AddComp(args.Actor, new StationAiOverlayComponent { AllowCrossGrid = true });
                if (!TryComp(eye, out RemoteEyeSourceContainerComponent? remoteEyeSourceContainerComponent))
                {
                    remoteEyeSourceContainerComponent = new RemoteEyeSourceContainerComponent { Actor = args.Actor };
                    AddComp(eye, remoteEyeSourceContainerComponent);
                }
                else
                    remoteEyeSourceContainerComponent.Actor = args.Actor;
                Dirty(eye, remoteEyeSourceContainerComponent);
                Dirty(args.Actor, eyeComp);
            }

            AddActions(args);

            _mover.SetRelay(args.Actor, eye);
        }
    }

    private void OnCameraExit(EntityUid actor)
    {
        if (TryComp<RelayInputMoverComponent>(actor, out var comp)
            && TryComp<AbductorScientistComponent>(actor, out var abductorComp))
        {
            var relay = comp.RelayEntity;
            RemComp(actor, comp);

            if (abductorComp.Console != null)
                _virtualItem.DeleteInHandsMatching(actor, abductorComp.Console.Value);

            if (TryComp(actor, out EyeComponent? eyeComp))
            {
                if (HasComp<StationAiOverlayComponent>(actor))
                    RemComp<StationAiOverlayComponent>(actor);

                _eye.SetVisibilityMask(actor, eyeComp.VisibilityMask ^ (int) VisibilityFlags.Abductor, eyeComp);
                _eye.SetDrawFov(actor, true);
                _eye.SetTarget(actor, null, eyeComp);
            }
            RemoveActions(actor);
            QueueDel(relay);
        }
    }

    private void OnBeforeActivatableUIOpen(Entity<AbductorHumanObservationConsoleComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        if (!TryComp<AbductorScientistComponent>(args.User, out var abductorComp))
            return;


        abductorComp.Console = ent.Owner;
        var stations = _stationSystem.GetStations();
        var result = new Dictionary<int, StationBeacons>();

        foreach (var station in stations)
        {
            if (_stationSystem.GetLargestGrid(station) is not { } grid
                || !TryComp(station, out MetaDataComponent? stationMetaData))
                return;

            var mapId = Transform(grid).MapID;

            if (!_entityManager.TryGetComponent<NavMapComponent>(grid, out var navMap))
                return;

            result.Add(station.Id, new StationBeacons
            {
                Name = stationMetaData.EntityName,
                StationId = station.Id,
                Beacons = [.. navMap.Beacons.Values],
            });
        }

        _uiSystem.SetUiState(ent.Owner, AbductorCameraConsoleUIKey.Key, new AbductorCameraConsoleBuiState() { Stations = result });
    }

    private void OnActivatableUIOpenAttempt(Entity<AbductorHumanObservationConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!HasComp<AbductorScientistComponent>(args.User))
            args.Cancel();
    }

}
