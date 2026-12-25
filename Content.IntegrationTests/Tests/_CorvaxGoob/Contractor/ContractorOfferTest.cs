// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared.ManifestListings;
using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server._CorvaxGoob.Contractor.Systems;
using Content.Server.Antag;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Store.Systems;
using Content.Server.Traitor.Uplink;
using Content.Shared._CorvaxGoob.CCCVars;
using Content.Shared._CorvaxGoob.Contractor;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.StoreDiscount.Components;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._CorvaxGoob.Contractor;

[TestFixture]
[TestOf(typeof(ContractorOfferSystem))]
public sealed class ContractorOfferTest
{
    private const string Listing = "UplinkContractorKit";
    private static readonly ProtoId<CurrencyPrototype> Telecrystal = "Telecrystal";

    private static readonly string[] KitItems =
    {
        "ContractorContractUplink",
        "ContractorBaton",
        "ClothingOuterHardsuitContractor",
        "ClothingMaskGasVoiceChameleon",
        "ClothingUniformJumpsuitChameleon",
        "AgentIDCard",
        "DoubleEmergencyOxygenTankFilled",
        "DoubleEmergencyNitrogenTankFilled",
        "DoubleEmergencyPlasmaTankFilled",
    };

    private const int Zipties = 3;
    private const int RandomItems = 3;

    private sealed record Traitor(EntityUid Mind, EntityUid Body, EntityUid Uplink);

    private static Traitor SpawnTraitor(IEntityManager entMan, EntityCoordinates coords, int balance, bool traitor = true)
    {
        var (mind, body) = ContractorHubTest.SpawnCrew(entMan, coords, "Passenger");
        if (traitor)
            entMan.System<SharedRoleSystem>().MindAddRole(mind, "MindRoleTraitor", silent: true);

        var pda = entMan.SpawnEntity("PassengerPDA", coords);
        Assert.That(entMan.System<UplinkSystem>().AddUplink(body, balance, null, out _, out _, pda, true));
        return new Traitor(mind, body, pda);
    }

    private static ListingDataWithCostModifiers? GetOffer(IEntityManager entMan, Traitor traitor)
    {
        var store = entMan.GetComponent<StoreComponent>(traitor.Uplink);
        return entMan.System<StoreSystem>()
            .GetAvailableListings(traitor.Body, traitor.Uplink, store)
            .FirstOrDefault(l => l.ID == Listing);
    }

    private static void Buy(IEntityManager entMan, Traitor traitor, string listing, EntityUid? buyer = null)
    {
        entMan.EventBus.RaiseLocalEvent(traitor.Uplink, new StoreBuyListingMessage(listing) { Actor = buyer ?? traitor.Body });
    }

    private static List<EntityUid> FindHubs(IEntityManager entMan)
    {
        var hubs = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<ContractorHubComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            hubs.Add(uid);
        }

        return hubs;
    }

    [Test]
    public async Task OfferCostsWholeBalanceAndIsLimited()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, 0));

        await server.WaitAssertion(() =>
        {
            var coords = testMap.GridCoords;
            var roles = entMan.System<ContractorRoleSystem>();
            var traitors = new[] { 100, 90, 60 }.Select(b => SpawnTraitor(entMan, coords, b)).ToArray();

            foreach (var (traitor, price) in traitors.Zip(new[] { 100, 90, 60 }))
            {
                var offer = GetOffer(entMan, traitor);
                Assert.That(offer, Is.Not.Null);
                Assert.That(offer!.Cost[Telecrystal].Int(), Is.EqualTo(price));
                Assert.That(offer.IsCostModified, Is.False, "The price must not look like a discount.");
                Assert.That(entMan.GetComponent<StoreDiscountComponent>(traitor.Uplink).Discounts.Any(d => d.ListingId == Listing), Is.False);
            }

            // Nobody else is offered this.
            Assert.That(GetOffer(entMan, SpawnTraitor(entMan, coords, 100, traitor: false)), Is.Null);
            Assert.That(GetOffer(entMan, SpawnTraitor(entMan, coords, 0)), Is.Null);

            // An uplink without an owner.
            var radio = entMan.SpawnEntity("BaseUplinkRadio100TC", coords);
            Assert.That(entMan.HasComponent<StoreComponent>(radio));
            Assert.That(entMan.HasComponent<ContractorOfferComponent>(radio), Is.False);

            Buy(entMan, traitors[0], Listing);
            Assert.That(roles.IsContractor(traitors[0].Mind));
            Assert.That(GetOffer(entMan, traitors[0]), Is.Null);
            Assert.That(GetOffer(entMan, traitors[1]), Is.Not.Null);

            Buy(entMan, traitors[1], Listing);
            Assert.That(roles.IsContractor(traitors[1].Mind));
            Assert.That(entMan.GetComponent<StoreComponent>(traitors[1].Uplink).Balance[Telecrystal].Int(), Is.Zero);

            // There are only two vacancies.
            Assert.That(GetOffer(entMan, traitors[2]), Is.Null);
            Buy(entMan, traitors[2], Listing);
            Assert.That(roles.IsContractor(traitors[2].Mind), Is.False);
            Assert.That(entMan.GetComponent<StoreComponent>(traitors[2].Uplink).Balance[Telecrystal].Int(), Is.EqualTo(60));
            Assert.That(GetOffer(entMan, SpawnTraitor(entMan, coords, 100)), Is.Null);
            Assert.That(roles.GetContractorCount(), Is.EqualTo(2));

            // The purchases are complete and nothing fell out of the bags.
            var hubs = FindHubs(entMan);
            Assert.That(hubs, Has.Count.EqualTo(2));
            foreach (var hub in hubs)
            {
                Assert.That(entMan.System<SharedContainerSystem>().TryGetContainingContainer(hub, out var bag));
                var items = bag!.ContainedEntities.Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID).ToList();
                Assert.That(KitItems, Is.SubsetOf(items));
                Assert.That(items, Has.Count.EqualTo(KitItems.Length + Zipties + RandomItems));
                Assert.That(items.Count(i => i == "Zipties"), Is.EqualTo(Zipties));
                Assert.That(items.Where(i => i != "Zipties"), Is.Unique);
            }
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, CCCVars.ContractorMinTargets.DefaultValue));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OfferNeedsEnoughTargets()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.CfgMan.GetCVar(CCCVars.ContractorMinTargets), Is.EqualTo(10));

            // The former owner of the hub is a passenger as well, so there are 9 possible targets.
            var setup = ContractorHubTest.CreateSetup(entMan, server.ProtoMan, testMap.Grid, 8);
            var first = SpawnTraitor(entMan, setup.Center, 100);
            Assert.That(GetOffer(entMan, first), Is.Null);

            // The first traitor is a target for the second one.
            Assert.That(GetOffer(entMan, SpawnTraitor(entMan, setup.Center, 100)), Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OfferEndsWithTimeOrPurchase()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, 0));
        Traitor buyer = default!;
        Traitor waiting = default!;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCCVars.ContractorOfferDuration, 7f);
            buyer = SpawnTraitor(entMan, testMap.GridCoords, 100);
            waiting = SpawnTraitor(entMan, testMap.GridCoords, 100);

            Buy(entMan, buyer, "UplinkSoapSyndie");
            Assert.That(entMan.GetComponent<StoreComponent>(buyer.Uplink).Balance[Telecrystal].Int(), Is.LessThan(100));
            Assert.That(GetOffer(entMan, buyer), Is.Null);
            Assert.That(GetOffer(entMan, waiting), Is.Not.Null);
        });

        await server.WaitRunTicks(server.Timing.TickRate * 6);
        await server.WaitAssertion(() => Assert.That(GetOffer(entMan, waiting), Is.Not.Null));

        await server.WaitRunTicks(server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(GetOffer(entMan, waiting), Is.Null);
            Buy(entMan, waiting, Listing);
            Assert.That(FindHubs(entMan), Is.Empty);
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorOfferDuration, CCCVars.ContractorOfferDuration.DefaultValue));
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, CCCVars.ContractorMinTargets.DefaultValue));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The hub belongs to whoever owns the uplink, even if it was bought by a thief, and the contracts get into the round summary.
    /// </summary>
    [Test]
    public async Task HubIsBoundToTheOwnerOfTheUplink()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, 0));

        await server.WaitAssertion(() =>
        {
            var setup = ContractorHubTest.CreateSetup(entMan, server.ProtoMan, testMap.Grid, 8);
            entMan.DeleteEntity(setup.Hub);

            var owner = SpawnTraitor(entMan, setup.Center, 100);
            var thief = SpawnTraitor(entMan, setup.Center, 100);
            Buy(entMan, owner, Listing, thief.Body);

            var hub = FindHubs(entMan).Single();
            var comp = entMan.GetComponent<ContractorHubComponent>(hub);
            var hubs = entMan.System<ContractorHubSystem>();
            var roles = entMan.System<ContractorRoleSystem>();
            Assert.That(roles.IsContractor(owner.Mind));
            Assert.That(roles.IsContractor(thief.Mind), Is.False);

            void Open(Traitor user)
            {
                entMan.EventBus.RaiseLocalEvent(hub, new ContractorHubRequestUpdateMessage { Actor = user.Body, UiKey = ContractorHubUiKey.Key });
            }

            Open(thief);
            Assert.That(comp.Owner, Is.Null);
            Assert.That(hubs.TrySetupHub(hub, thief.Mind), Is.False);
            Open(owner);
            Assert.That(comp.Owner, Is.EqualTo(owner.Mind));
            Assert.That(roles.GetContractorCount(), Is.EqualTo(1));

            var rewards = new List<int>();
            var names = new List<string>();
            foreach (var dead in new[] { false, true })
            {
                var contract = comp.Contracts.First(c => c.Status == ContractorContractStatus.Available);
                var before = comp.UnclaimedTelecrystals;
                Assert.That(hubs.TryAcceptContract(hub, contract.Id, contract.Zones.Keys.First()));
                Assert.That(hubs.TryCompleteContract(hub, dead));
                rewards.Add(comp.UnclaimedTelecrystals - before);
                names.Add(contract.TargetName);
            }

            // The summary does not need the uplink.
            entMan.DeleteEntity(hub);

            var ev = new PrependObjectivesSummaryTextEvent();
            entMan.EventBus.RaiseLocalEvent(owner.Mind, ref ev);
            Assert.That(ev.Text, Does.Contain(Loc(server, "contractor-round-end-header", ("count", 2), ("reward", rewards.Sum()))));
            Assert.That(ev.Text, Does.Contain($"{names[0]} "));
            Assert.That(ev.Text, Does.Not.Contain("contractor-round-end"));
            Assert.That(ev.Text.TrimEnd().Split('\n').Count(l => l.StartsWith("- ")), Is.EqualTo(2));

            var other = new PrependObjectivesSummaryTextEvent();
            entMan.EventBus.RaiseLocalEvent(thief.Mind, ref other);
            Assert.That(other.Text, Does.Not.Contain(names[0]).And.Not.Contain("[color=crimson]"));
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, CCCVars.ContractorMinTargets.DefaultValue));
        await pair.CleanReturnAsync();
    }

    private static string Loc(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server,
        string id,
        params (string, object)[] args)
    {
        return server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString(id, args);
    }

    /// <summary>
    /// The whole way of a real player: they are made a traitor, open their uplink and buy the kit.
    /// </summary>
    [Test]
    public async Task PlayerBecomesContractor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, 0));
        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));

        Traitor player = default!;
        await server.WaitAssertion(() =>
        {
            var (mind, body) = ContractorHubTest.SpawnCrew(entMan, testMap.GridCoords, "Passenger");
            var inventory = entMan.System<InventorySystem>();
            var pda = entMan.SpawnEntity("PassengerPDA", testMap.GridCoords);
            Assert.That(inventory.TryEquip(body, entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", testMap.GridCoords), "jumpsuit", silent: true, force: true));
            Assert.That(inventory.TryEquip(body, pda, "id", silent: true, force: true));
            entMan.System<SharedMindSystem>().SetUserId(mind, pair.Player!.UserId);
            player = new Traitor(mind, body, pda);
        });
        await pair.RunTicksSync(15);
        Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(player.Body));

        await server.WaitAssertion(() =>
        {
            entMan.System<AntagSelectionSystem>().ForceMakeAntag<TraitorRuleComponent>(pair.Player, "Traitor");

            // Where the uplink is depends on the preferences of the player.
            var query = entMan.EntityQueryEnumerator<ContractorOfferComponent>();
            Assert.That(query.MoveNext(out var uplink, out _));
            Assert.That(entMan.GetComponent<StoreComponent>(uplink).AccountOwner, Is.EqualTo(player.Mind));
            player = player with { Uplink = uplink };

            var ui = entMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(uplink, StoreUiKey.Key, player.Body));
            entMan.System<StoreSystem>().UpdateUserInterface(player.Body, uplink);
            Assert.That(GetOffer(entMan, player), Is.Not.Null);
        });

        // Long enough for the message about the offer.
        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ContractorOfferComponent>(player.Uplink).NotifyTime, Is.Null);
            Buy(entMan, player, Listing);
            Assert.That(entMan.System<ContractorRoleSystem>().IsContractor(player.Mind));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var hub = FindHubs(entMan).Single();
            Assert.That(entMan.System<SharedContainerSystem>().TryGetOuterContainer(hub, entMan.GetComponent<TransformComponent>(hub), out var outer));
            Assert.That(outer!.Owner, Is.EqualTo(player.Body), "The kit should be in the hands of the player.");
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(client.Session?.Status, Is.EqualTo(SessionStatus.InGame));
            Assert.That(client.AttachedEntity, Is.EqualTo(pair.ToClientUid(player.Body)));
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, false));
        await server.WaitPost(() => server.CfgMan.SetCVar(CCCVars.ContractorMinTargets, CCCVars.ContractorMinTargets.DefaultValue));
        await pair.CleanReturnAsync();
    }
}
