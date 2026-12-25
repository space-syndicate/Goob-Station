// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.ManifestListings;
using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server.Administration.Logs;
using Content.Server.Antag;
using Content.Server.Roles;
using Content.Server.Store.Systems;
using Content.Server.StoreDiscount.Systems;
using Content.Shared._CorvaxGoob.CCCVars;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

/// <summary>
/// Offers random traitors to become contractors in exchange for everything on their untouched uplink.
/// Those who refuse or buy something else lose the offer to another traitor.
/// </summary>
public sealed partial class ContractorOfferSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private ContractorHubSystem _hub = default!;
    [Dependency] private ContractorRoleSystem _contractor = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RoleSystem _role = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StoreSystem _store = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<ListingPrototype> Listing = "UplinkContractorKit";
    private static readonly ProtoId<CurrencyPrototype> Currency = "Telecrystal";
    private static readonly EntProtoId Kit = "ClothingBackpackDuffelContractorKit";
    private static readonly EntProtoId<ContractorHubComponent> Hub = "ContractorContractUplink";
    private static readonly LocId OfferMessage = "contractor-offer-message";
    private static readonly SoundSpecifier OfferSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>
    /// Gives all traitors of the round time to appear, and to read their briefing before they are told about the offer.
    /// </summary>
    private static readonly TimeSpan ReadyDelay = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan UpdateDelay = TimeSpan.FromSeconds(2);

    private int _maxContractors;
    private int _minTargets;
    private TimeSpan _offerDuration;
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, CCCVars.ContractorMaxPerRound, value => _maxContractors = value, true);
        Subs.CVar(_cfg, CCCVars.ContractorMinTargets, value => _minTargets = value, true);
        Subs.CVar(_cfg, CCCVars.ContractorOfferDuration, value => _offerDuration = TimeSpan.FromSeconds(value), true);

        SubscribeLocalEvent<StoreInitializedEvent>(OnStoreInitialized);
        SubscribeLocalEvent<ContractorOfferComponent, ListingPurchasedEvent>(OnListingPurchased);
        SubscribeLocalEvent<StoreBuyFinishedEvent>(OnBuyFinished);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateDelay;

        var expired = new List<EntityUid>();
        var open = 0;
        var query = EntityQueryEnumerator<ContractorOfferComponent>();
        while (query.MoveNext(out var uid, out var offer))
        {
            if (_timing.CurTime >= offer.EndTime)
                expired.Add(uid);
            else
                open++;
        }

        foreach (var uid in expired)
        {
            WithdrawOffer(uid);
        }

        FillVacancies(_maxContractors - _contractor.GetContractorCount() - open);
    }

    /// <summary>
    /// Makes the offer to random traitors who did not get it before and did not buy anything.
    /// </summary>
    private void FillVacancies(int vacancies)
    {
        if (vacancies <= 0)
            return;

        var candidates = new List<Entity<ContractorCandidateComponent, StoreComponent>>();
        var query = EntityQueryEnumerator<ContractorCandidateComponent, StoreComponent>();
        while (query.MoveNext(out var uid, out var candidate, out var store))
        {
            if (_timing.CurTime >= candidate.ReadyTime)
                candidates.Add((uid, candidate, store));
        }

        _random.Shuffle(candidates);

        foreach (var candidate in candidates)
        {
            if (!TryMakeOffer(candidate))
                continue;

            vacancies--;
            if (vacancies <= 0)
                return;
        }
    }

    private bool TryMakeOffer(Entity<ContractorCandidateComponent, StoreComponent> ent)
    {
        var price = ent.Comp1.StartingBalance;

        // Those who cannot be hired now stay candidates, because this can change.
        if (ent.Comp2.AccountOwner is not { } mind
            || !_role.MindHasRole<TraitorRoleComponent>(mind)
            || _contractor.IsContractor(mind)
            || CompOrNull<MindComponent>(mind)?.OwnedEntity is not { } body
            || !HasComp<MobStateComponent>(body)
            || _mobState.IsDead(body)
            || !ent.Comp2.Balance.TryGetValue(Currency, out var balance)
            || balance < price
            || _hub.CountPossibleTargets(Hub, mind) < _minTargets)
            return false;

        SetPrice(ent.Comp2, price);
        RemComp<ContractorCandidateComponent>(ent);

        var offer = EnsureComp<ContractorOfferComponent>(ent);
        offer.EndTime = _timing.CurTime + _offerDuration;

        UpdateStoreUi(ent);

        var minutes = (int) Math.Ceiling(_offerDuration.TotalMinutes);
        _antag.SendBriefing(body, Loc.GetString(OfferMessage, ("minutes", minutes)), Color.Crimson, OfferSound);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(body):player} was offered to become a contractor");
        return true;
    }

    private void OnStoreInitialized(ref StoreInitializedEvent args)
    {
        // Uplink radios do not belong to anyone.
        if (!HasComp<MindComponent>(args.TargetUser)
            || !_role.MindHasRole<TraitorRoleComponent>(args.TargetUser)
            || !TryComp<StoreComponent>(args.Store, out var store)
            || !store.Balance.TryGetValue(Currency, out var balance)
            || balance <= FixedPoint2.Zero)
            return;

        var candidate = EnsureComp<ContractorCandidateComponent>(args.Store);
        candidate.ReadyTime = _timing.CurTime + ReadyDelay;
        candidate.StartingBalance = balance;
    }

    /// <summary>
    /// The offer costs everything the traitor started with, which depends on their job and the kind of uplink.
    /// A cost modifier is not used because the store would show it as a discount.
    /// </summary>
    private void SetPrice(StoreComponent store, FixedPoint2 price)
    {
        store.FullListingsCatalog.RemoveWhere(l => l.ID == Listing);
        store.FullListingsCatalog.Add(new ListingDataWithCostModifiers(_prototype.Index(Listing))
        {
            OriginalCost = new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2> { { Currency, price } },
        });
    }

    private void OnListingPurchased(Entity<ContractorOfferComponent> ent, ref ListingPurchasedEvent args)
    {
        // Someone else could be using a stolen uplink. They get the items, but the contracts are still for its owner.
        if (args.Data.ID != Listing || CompOrNull<StoreComponent>(ent)?.AccountOwner is not { } mind)
            return;

        _contractor.EnsureContractor(mind);

        var kit = Spawn(Kit, Transform(args.User).Coordinates);
        foreach (var container in _container.GetAllContainers(kit))
        {
            foreach (var item in container.ContainedEntities)
            {
                _hub.ReserveHub(item, mind);
            }
        }

        _hands.PickupOrDrop(args.User, kit);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(args.User):player} bought a contractor kit for {ToPrettyString(mind)}");
    }

    private void OnBuyFinished(ref StoreBuyFinishedEvent args)
    {
        // The offer is only for those who did not buy anything yet.
        RemComp<ContractorCandidateComponent>(args.StoreUid);
        RemComp<ContractorOfferComponent>(args.StoreUid);

        if (args.PurchasedItem.ID != Listing || _contractor.GetContractorCount() < _maxContractors)
            return;

        var offers = new List<EntityUid>();
        var query = EntityQueryEnumerator<ContractorOfferComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            offers.Add(uid);
        }

        foreach (var uid in offers)
        {
            WithdrawOffer(uid);
        }
    }

    private void WithdrawOffer(EntityUid store)
    {
        RemComp<ContractorOfferComponent>(store);
        UpdateStoreUi(store);
    }

    private void UpdateStoreUi(EntityUid store)
    {
        foreach (var actor in _ui.GetActors(store, StoreUiKey.Key).ToArray())
        {
            _store.UpdateUserInterface(actor, store);
        }
    }
}
