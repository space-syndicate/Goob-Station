// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server.GameTicking;
using Content.Server.Store.Systems;
using Content.Shared._CorvaxGoob.Contractor;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

public sealed partial class ContractorHubSystem
{
    [Dependency] private GameTicker _ticker = default!;

    private static readonly LocId RerollDone = "contractor-shop-message-reroll";
    private static readonly LocId RerollFailed = "contractor-shop-message-reroll-failed";
    private static readonly LocId SupportFailed = "contractor-shop-message-support-failed";

    private void InitializeShop()
    {
        SubscribeLocalEvent<ContractorHubComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<ContractorHubComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
        SubscribeLocalEvent<StoreBuyFinishedEvent>(OnBuyFinished);
    }

    private void OnShop(Entity<ContractorHubComponent> ent, ref ContractorHubShopMessage args)
    {
        if (!IsOwner(ent, args.Actor) || !TryComp<StoreComponent>(ent, out var store))
            return;

        UpdateCooldowns((ent, store));
        _store.ToggleUi(args.Actor, ent, store);
    }

    private void OnMessageAttempt(Entity<ContractorHubComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        // The store does not know who owns the terminal, and a modified client can open it without the button.
        if (args.UiKey is StoreUiKey.Key && !IsOwner(ent, args.Actor))
            args.Cancel();
    }

    private void OnUnequippedHand(Entity<ContractorHubComponent> ent, ref GotUnequippedHandEvent args)
    {
        // The contract window closes by itself, but it does not know about the shop.
        _store.CloseUi(ent);
    }

    private void OnBuyFinished(ref StoreBuyFinishedEvent args)
    {
        if (!TryComp<ContractorHubComponent>(args.StoreUid, out var hub))
            return;

        var ent = new Entity<ContractorHubComponent>(args.StoreUid, hub);
        switch (args.PurchasedItem.ProductEvent)
        {
            case ContractorRerollEvent:
                var changed = RerollContracts(ent.AsNullable());
                if (changed == 0)
                    Refund(ent, args.PurchasedItem);

                NotifyOwner(ent,
                    Loc.GetString(changed > 0 ? RerollDone : RerollFailed, ("count", changed)),
                    changed > 0 ? ent.Comp.ConfirmSound : ent.Comp.DenySound);
                break;
            case ContractorSupportEvent support:
                if (!TryCallSupport(args.PurchasedItem.ID, support))
                {
                    Refund(ent, args.PurchasedItem);
                    NotifyOwner(ent, Loc.GetString(SupportFailed), ent.Comp.DenySound);
                }

                break;
        }

        // The reputation has changed.
        UpdateUi(ent);
    }

    /// <summary>
    /// Replaces the targets and the zones of all contracts that were not accepted yet. The rewards stay the same.
    /// </summary>
    /// <returns>Number of replaced contracts.</returns>
    [PublicAPI]
    public int RerollContracts(Entity<ContractorHubComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp) || ent.Comp.Owner is not { } owner)
            return 0;

        var hub = new Entity<ContractorHubComponent>(ent, ent.Comp);
        var replaced = new List<EntityUid>();
        var changed = 0;
        foreach (var contract in hub.Comp.Contracts)
        {
            var target = contract.TargetMind;
            if (contract.Status != ContractorContractStatus.Available || !TryWriteContract(hub, contract, owner))
                continue;

            changed++;
            if (target != null)
                replaced.Add(target.Value);
        }

        // Nobody touched them, so they can be offered again, but not right now.
        hub.Comp.UsedTargets.ExceptWith(replaced);

        UpdateUi(hub);
        return changed;
    }

    /// <summary>
    /// Gets the body of the target of the contract that a contractor is working on.
    /// </summary>
    /// <param name="mind">Mind of the contractor.</param>
    [PublicAPI]
    public EntityUid? GetActiveTarget(EntityUid mind)
    {
        var query = EntityQueryEnumerator<ContractorHubComponent>();
        while (query.MoveNext(out var uid, out var hub))
        {
            if (hub.Owner == mind && TryGetActiveContract((uid, hub), out var contract))
                return GetTargetBody(contract);
        }

        return null;
    }

    /// <summary>
    /// Whether a body is the target of the contract that the user is working on.
    /// </summary>
    [PublicAPI]
    public bool IsActiveTarget(EntityUid user, EntityUid body)
    {
        return _mind.TryGetMind(user, out var mind, out _) && GetActiveTarget(mind) == body;
    }

    private bool TryCallSupport(ProtoId<ListingPrototype> listing, ContractorSupportEvent support)
    {
        // The window does not let to do this, but it could be outdated.
        if (GetReadyTime(listing) > _timing.CurTime)
            return false;

        _ticker.StartGameRule(support.Rule, out var rule);

        var comp = EnsureComp<ContractorSupportRuleComponent>(rule);
        comp.Listing = listing;
        comp.ReadyTime = _timing.CurTime + support.Cooldown;

        // Other contractors have to wait as well.
        var query = EntityQueryEnumerator<ContractorHubComponent, StoreComponent>();
        while (query.MoveNext(out var uid, out _, out var store))
        {
            UpdateCooldowns((uid, store));
            _store.UpdateUserInterface(null, uid, store);
        }

        return true;
    }

    private TimeSpan GetReadyTime(ProtoId<ListingPrototype> listing)
    {
        var ready = TimeSpan.Zero;
        var query = EntityQueryEnumerator<ContractorSupportRuleComponent>();
        while (query.MoveNext(out var rule))
        {
            if (rule.Listing == listing && rule.ReadyTime > ready)
                ready = rule.ReadyTime;
        }

        return ready;
    }

    /// <summary>
    /// Shows in the shop when each support request can be used again.
    /// </summary>
    private void UpdateCooldowns(Entity<StoreComponent> ent)
    {
        foreach (var listing in ent.Comp.FullListingsCatalog)
        {
            if (listing.ProductEvent is not ContractorSupportEvent)
                continue;

            // The store counts time from the start of the round.
            var ready = GetReadyTime(listing.ID);
            listing.RestockTime = ready > _timing.CurTime ? ready - _ticker.RoundStartTimeSpan : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Returns the reputation and the stock for something that did not work.
    /// </summary>
    private void Refund(Entity<ContractorHubComponent> ent, ListingDataWithCostModifiers listing)
    {
        listing.PurchaseAmount--;

        var cost = listing.Cost.ToDictionary(pair => pair.Key.Id, pair => pair.Value);
        if (cost.Count > 0)
            _store.TryAddCurrency(cost, ent);
    }
}
