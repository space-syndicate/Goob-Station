// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server._Goobstation.Wizard.Store;
using Content.Server.Pinpointer;
using Content.Server.Popups;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Pinpointer;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

/// <summary>
/// Points contractor pinpointers at the target of the active contract.
/// </summary>
public sealed partial class ContractorPinpointerSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private ContractorHubSystem _hub = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PinpointerSystem _pinpointer = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private TransformSystem _transform = default!;

    private static readonly LocId NotOwner = "contractor-pinpointer-popup-not-owner";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContractorPinpointerComponent, ItemPurchasedEvent>(OnPurchased);
        SubscribeLocalEvent<ContractorPinpointerComponent, ActivateInWorldEvent>(OnActivate, before: [typeof(PinpointerSystem)]);
        SubscribeLocalEvent<ContractorPinpointerComponent, GotEquippedHandEvent>(OnEquippedHand);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ContractorPinpointerComponent, PinpointerComponent>();
        while (query.MoveNext(out var uid, out var comp, out var pinpointer))
        {
            if (!pinpointer.IsActive || _timing.CurTime < comp.NextUpdate)
                continue;

            comp.NextUpdate = _timing.CurTime + comp.UpdateDelay;
            UpdateTarget((uid, comp), pinpointer);
        }
    }

    private void OnPurchased(Entity<ContractorPinpointerComponent> ent, ref ItemPurchasedEvent args)
    {
        if (_mind.TryGetMind(args.Buyer, out var mind, out _))
            ent.Comp.Owner = mind;
    }

    private void OnActivate(Entity<ContractorPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        if (_mind.TryGetMind(args.User, out var mind, out _))
        {
            ent.Comp.Owner ??= mind;
            if (ent.Comp.Owner == mind)
            {
                // Do not show the previous target once it is turned on.
                ent.Comp.NextUpdate = _timing.CurTime;
                return;
            }
        }

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(NotOwner), ent, args.User);
    }

    private void OnEquippedHand(Entity<ContractorPinpointerComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Owner == null
            || _mind.TryGetMind(args.User, out var mind, out _) && mind == ent.Comp.Owner
            || !TryComp<PinpointerComponent>(ent, out var pinpointer)
            || !pinpointer.IsActive)
            return;

        // A stranger cannot turn it off by themselves.
        _pinpointer.SetTargets(ent, new List<EntityUid>(), pinpointer);
        _pinpointer.TogglePinpointer(ent, pinpointer);
    }

    private void UpdateTarget(Entity<ContractorPinpointerComponent> ent, PinpointerComponent pinpointer)
    {
        var targets = new List<EntityUid>();
        if (ent.Comp.Owner is { } owner && IsCarriedByOwner(ent, owner) && _hub.GetActiveTarget(owner) is { } target)
            targets.Add(target);

        _pinpointer.SetTargets(ent, targets, pinpointer);

        // The pinpointer itself does not refresh the screen when the target is lost.
        _appearance.SetData(ent, PinpointerVisuals.TargetDistance, pinpointer.DistanceToTarget);
    }

    private bool IsCarriedByOwner(EntityUid uid, EntityUid owner)
    {
        return TryComp<MindComponent>(owner, out var mind)
               && mind.OwnedEntity is { } body
               && _transform.ContainsEntity(body, uid);
    }
}
