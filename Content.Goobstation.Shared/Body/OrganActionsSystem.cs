using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Body.Components; // Corvaxgoob
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems; // Corvaxgoob
using Robust.Shared.Containers; // Corvaxgoob
using Robust.Shared.Network;

namespace Content.Goobstation.Shared.Body;

public sealed partial class OrganActionsSystem : EntitySystem
{
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _body = default!; // Corvaxgoob

    private EntityQuery<OrganComponent> _organQuery;
    private EntityQuery<OrganActionsComponent> _organActionsQuery; // Corvaxgoob
    private EntityQuery<ActionsContainerComponent> _actionsContainerQuery; // Corvaxgoob

    public override void Initialize()
    {
        base.Initialize();

        _organQuery = GetEntityQuery<OrganComponent>();
        _organActionsQuery = GetEntityQuery<OrganActionsComponent>(); // Corvaxgoob
        _actionsContainerQuery = GetEntityQuery<ActionsContainerComponent>(); // Corvaxgoob

        SubscribeLocalEvent<OrganActionsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<OrganActionsComponent, OrganAddedEvent>(OnAdded);
        SubscribeLocalEvent<OrganActionsComponent, OrganEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<OrganActionsComponent, OrganDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<OrganActionsComponent, OrganRemovedEvent>(OnRemoved);

        SubscribeLocalEvent<BodyComponent, EntGotRemovedFromContainerMessage>(OnBodyRemovedFromContainer); // Corvaxgoob
    }

    private void OnMapInit(Entity<OrganActionsComponent> ent, ref MapInitEvent args)
    {
        var actions = EnsureComp<ActionsContainerComponent>(ent);
        foreach (var id in ent.Comp.Actions)
        {
            _actionContainer.AddAction(ent, id, actions);
        }
    }

    private void OnAdded(Entity<OrganActionsComponent> ent, ref OrganAddedEvent args)
    {
        // container shit chuds out
        if (_net.IsClient)
            return;

        if (_actionsContainerQuery.TryComp(ent, out var container))
            _actions.GrantContainedActions(args.Body, (ent, container));
    }

    private void OnEnabled(Entity<OrganActionsComponent> ent, ref OrganEnabledEvent args)
    {
        if (_net.IsClient) // Corvaxgoob
            return;

        if (!_organQuery.TryComp(ent, out var organ) || organ.Body is not { } body)
            return;

        if (_actionsContainerQuery.TryComp(ent, out var container))
            _actions.GrantContainedActions(body, (ent, container));
    }

    private void OnDisabled(Entity<OrganActionsComponent> ent, ref OrganDisabledEvent args)
    {
        if (_net.IsClient) // Corvaxgoob
            return;

        if (args.Organ.Comp.Body is {} body)
            _actions.RemoveProvidedActions(body, ent.Owner);
    }

    private void OnRemoved(Entity<OrganActionsComponent> ent, ref OrganRemovedEvent args)
    {
        if (_net.IsClient) // Corvaxgoob
            return;

        if (args.OldBody is {} body)
            _actions.RemoveProvidedActions(body, ent.Owner);
    }

    // Corvaxgoob
    private void OnBodyRemovedFromContainer(Entity<BodyComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (_net.IsClient)
            return;

        foreach (var organ in _body.GetBodyOrgans(ent.Owner, ent.Comp))
        {
            if (!_organActionsQuery.HasComp(organ.Id))
                continue;

            if (_actionsContainerQuery.TryComp(organ.Id, out var container))
                _actions.GrantContainedActions(ent.Owner, (organ.Id, container));
        }
    }
}
