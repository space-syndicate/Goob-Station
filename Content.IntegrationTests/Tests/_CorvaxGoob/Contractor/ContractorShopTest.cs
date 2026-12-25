// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._CorvaxGoob.Store;
using Content.Client.Store.Ui;
using Content.Goobstation.Shared.ItemToggle;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxGoob.Contractor;
using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server._CorvaxGoob.Contractor.Systems;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Radio;
using Content.Server.StationEvents;
using Content.Server.StationEvents.Components;
using Content.Server.Store.Systems;
using Content.Shared._CorvaxGoob.Contractor;
using Content.Shared.Contraband;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Item.ItemToggle;
using Content.Shared.MassMedia.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Roles;
using Content.Shared.Salvage.Fulton;
using Content.Shared.Speech.Muting;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._CorvaxGoob.Contractor;

[TestFixture]
[TestOf(typeof(ContractorHubSystem))]
public sealed class ContractorShopTest
{
    private const string Reputation = "ContractorReputation";
    private const string Blackout = "ContractorHubBlackout";
    private const string Comms = "ContractorHubCommsBlackout";
    private const string Reroll = "ContractorHubReroll";
    private const string Flippo = "ContractorHubFlippo";
    private const string Balloon = "ContractorHubBalloon";

    private static readonly ProtoId<ContractorDifficultyPrototype> Easy = "ContractorEasy";
    private static readonly ProtoId<ContractorDifficultyPrototype> Hard = "ContractorHard";
    private static readonly ProtoId<StoreCategoryPrototype> Sabotage = "ContractorSabotage";
    private static readonly ProtoId<StoreCategoryPrototype> Equipment = "ContractorEquipment";

    private static ContractorHubTest.Setup CreateHub(TestPair pair, EntityUid grid, int crew, int reputation)
    {
        var entMan = pair.Server.EntMan;
        var setup = ContractorHubTest.CreateSetup(entMan, pair.Server.ProtoMan, grid, crew);
        Assert.That(entMan.System<ContractorHubSystem>().TrySetupHub(setup.Hub, setup.Owner));
        entMan.GetComponent<StoreComponent>(setup.Hub).Balance[Reputation] = reputation;
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(setup.OwnerBody, setup.Hub));
        return setup;
    }

    private static void Buy(IEntityManager entMan, EntityUid hub, EntityUid buyer, string listing)
    {
        entMan.EventBus.RaiseLocalEvent(hub, new StoreBuyListingMessage(listing) { Actor = buyer });
    }

    private static ListingDataWithCostModifiers GetListing(IEntityManager entMan, EntityUid hub, string listing)
    {
        return entMan.GetComponent<StoreComponent>(hub).FullListingsCatalog.Single(l => l.ID == listing);
    }

    private static int GetReputation(IEntityManager entMan, EntityUid hub)
    {
        return entMan.GetComponent<StoreComponent>(hub).Balance[Reputation].Int();
    }

    private static List<EntityUid> Find(IEntityManager entMan, string prototype)
    {
        var found = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }

    [Test]
    public async Task EveryItemIsSoldInLimitedAmounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var setup = CreateHub(pair, testMap.Grid, 1, 100);
            var store = entMan.GetComponent<StoreComponent>(setup.Hub);
            var items = store.FullListingsCatalog
                .Where(l => l.Categories.Contains(Equipment) && l.ProductEntity != null && l.ID is not (Flippo or Balloon))
                .ToList();
            var expected = new Dictionary<string, (int Price, int Stock)>
            {
                { "ContractorHubPartner", (3, 1) },
                { "ContractorHubModsuit", (4, 1) },
                { "ContractorHubFulton", (1, 1) },
                { "ContractorHubBatonCuffs", (1, 1) },
                { "ContractorHubBatonFocus", (1, 1) },
                { "ContractorHubBatonAntidrop", (1, 1) },
            };
            Assert.That(items, Has.Count.EqualTo(9));
            Assert.That(expected.Keys, Is.SubsetOf(items.Select(i => i.ID)));

            foreach (var item in items)
            {
                var bought = 0;
                var before = Find(entMan, item.ProductEntity!.Value).Count;
                var balance = GetReputation(entMan, setup.Hub);
                for (var i = 0; i < 4; i++)
                {
                    Buy(entMan, setup.Hub, setup.OwnerBody, item.ID);
                }

                bought = Find(entMan, item.ProductEntity!.Value).Count - before;
                Assert.That(bought, Is.InRange(1, 2), item.ID);
                if (expected.TryGetValue(item.ID, out var numbers))
                    Assert.That((item.Cost[Reputation].Int(), bought), Is.EqualTo(numbers), item.ID);

                Assert.That(item.PurchaseAmount, Is.EqualTo(bought), item.ID);
                Assert.That(item.IsCostModified, Is.False, item.ID);
                Assert.That(balance - GetReputation(entMan, setup.Hub), Is.EqualTo(bought * item.Cost[Reputation].Int()), item.ID);
            }

            var sabotage = store.FullListingsCatalog.Where(l => l.Categories.Contains(Sabotage)).Select(l => l.ID);
            Assert.That(sabotage, Is.EquivalentTo(new[] { Reroll, Blackout, Comms }));
            Assert.That(GetListing(entMan, setup.Hub, Blackout).Cost[Reputation].Int(), Is.EqualTo(2));
            Assert.That(GetListing(entMan, setup.Hub, Comms).Cost[Reputation].Int(), Is.EqualTo(1));

            // Nothing is sold without reputation.
            store.Balance[Reputation] = 0;
            Buy(entMan, setup.Hub, setup.OwnerBody, Blackout);
            Assert.That(GetListing(entMan, setup.Hub, Blackout).PurchaseAmount, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SouvenirsAreSoldForPerfectRecord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var entMan = pair.Server.EntMan;
        var testMap = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var setup = CreateHub(pair, testMap.Grid, 6, 100);
            var contracts = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts;
            Assert.That(contracts, Has.Count.EqualTo(6));

            void TryBuyBoth(int flippos, int balloons)
            {
                Buy(entMan, setup.Hub, setup.OwnerBody, Flippo);
                Buy(entMan, setup.Hub, setup.OwnerBody, Balloon);
                Assert.That(Find(entMan, "ContractorFlippo"), Has.Count.EqualTo(flippos));
                Assert.That(Find(entMan, "BalloonContractor"), Has.Count.EqualTo(balloons));
            }

            TryBuyBoth(0, 0);

            foreach (var contract in contracts)
            {
                contract.Status = ContractorContractStatus.Completed;
                contract.ChosenDifficulty = Hard;
            }

            contracts[1].Status = ContractorContractStatus.Failed;
            TryBuyBoth(0, 0);

            contracts[1].Status = ContractorContractStatus.Completed;
            contracts[1].ChosenDifficulty = Easy;
            TryBuyBoth(1, 0);

            contracts[1].ChosenDifficulty = Hard;
            TryBuyBoth(1, 1);
            Assert.That(GetReputation(entMan, setup.Hub), Is.EqualTo(88));

            // Only one of each.
            TryBuyBoth(1, 1);

            // The story about the whole series waits for the last target and is published once.
            var news = entMan.System<ContractorNewsSystem>();
            var station = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Station!.Value;
            var articles = entMan.GetComponent<StationNewsComponent>(station).Articles;
            var jails = contracts.Take(3).Select(contract =>
            {
                var jail = entMan.SpawnEntity("ContractorJail", MapCoordinates.Nullspace);
                news.PrepareStory(jail, setup.Hub, station, contract);
                return jail;
            }).ToList();

            foreach (var (jail, count) in jails.Zip(new[] { 1, 2, 4 }))
            {
                var ev = new ContractorPrisonerReturnedEvent(null);
                entMan.EventBus.RaiseLocalEvent(jail, ref ev);
                Assert.That(articles, Has.Count.EqualTo(count));
            }

            var late = entMan.SpawnEntity("ContractorJail", MapCoordinates.Nullspace);
            news.PrepareStory(late, setup.Hub, station, contracts[3]);
            var lateEv = new ContractorPrisonerReturnedEvent(null);
            entMan.EventBus.RaiseLocalEvent(late, ref lateEv);
            Assert.That(articles, Has.Count.EqualTo(5));

            // Nothing in the table of souvenirs is illegal or too big to be carried away.
            var table = (GroupSelector) entMan.GetComponent<ContractorJailComponent>(late).Souvenirs!;
            foreach (var child in table.Children.Cast<EntSelector>())
            {
                var souvenir = entMan.SpawnEntity(child.Id, setup.Center);
                Assert.That(entMan.HasComponent<ItemComponent>(souvenir), child.Id.Id);
                Assert.That(entMan.HasComponent<ContrabandComponent>(souvenir), Is.False, child.Id.Id);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RerollReplacesOnlyAvailableContracts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hubs = entMan.System<ContractorHubSystem>();
            var setup = CreateHub(pair, testMap.Grid, 2, 0);
            var contracts = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts;
            Assert.That(contracts, Has.Count.EqualTo(2));
            Assert.That(hubs.TryAcceptContract(setup.Hub, contracts[0].Id, Easy));
            var active = contracts[0].TargetMind;
            var old = contracts[1].TargetMind;
            var rewards = new Dictionary<ProtoId<ContractorDifficultyPrototype>, int>(contracts[1].Rewards);

            // Nobody is left on the station, so the attempt is not spent.
            Buy(entMan, setup.Hub, setup.OwnerBody, Reroll);
            Assert.That(contracts[1].TargetMind, Is.EqualTo(old));
            Assert.That(GetListing(entMan, setup.Hub, Reroll).PurchaseAmount, Is.Zero);

            var first = old;
            var fresh = ContractorHubTest.SpawnCrew(entMan, setup.Center, "Passenger").Mind;
            Buy(entMan, setup.Hub, setup.OwnerBody, Reroll);
            Assert.That(contracts[1].TargetMind, Is.EqualTo(fresh));

            // Nobody new has come, but the target that was never accepted is available again.
            Buy(entMan, setup.Hub, setup.OwnerBody, Reroll);
            Assert.That(contracts[1].TargetMind, Is.EqualTo(first));

            // It can only be done twice.
            Buy(entMan, setup.Hub, setup.OwnerBody, Reroll);
            Assert.That(contracts[1].TargetMind, Is.EqualTo(first));

            Assert.That(contracts[0].TargetMind, Is.EqualTo(active));
            Assert.That(contracts[0].Status, Is.EqualTo(ContractorContractStatus.Active));
            Assert.That(contracts[1].Rewards, Is.EquivalentTo(rewards));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SupportHasCommonCooldown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ticker = entMan.System<GameTicker>();
            var first = CreateHub(pair, testMap.Grid, 1, 10);
            var (mind, body) = ContractorHubTest.SpawnCrew(entMan, first.Center, "Passenger");
            var second = entMan.SpawnEntity("ContractorContractUplink", first.Center);
            Assert.That(entMan.System<ContractorHubSystem>().TrySetupHub(second, mind));
            entMan.GetComponent<StoreComponent>(second).Balance[Reputation] = 10;

            Assert.That(IsJammed(entMan, server.ProtoMan, first.OwnerBody, "Security"), Is.False);
            Buy(entMan, first.Hub, first.OwnerBody, Comms);
            Assert.That(ticker.IsGameRuleActive("ContractorCommsBlackout"));
            Assert.That(GetReputation(entMan, first.Hub), Is.EqualTo(9));
            foreach (var channel in new[] { "Common", "Security", "Command" })
            {
                Assert.That(IsJammed(entMan, server.ProtoMan, first.OwnerBody, channel), channel);
            }

            Assert.That(IsJammed(entMan, server.ProtoMan, first.OwnerBody, "Syndicate"), Is.False);

            // Nobody can repeat this for a while, but other requests are still available.
            foreach (var (hub, buyer, balance) in new[] { (first.Hub, first.OwnerBody, 9), (second, body, 10) })
            {
                var listing = GetListing(entMan, hub, Comms);
                var amount = listing.PurchaseAmount;
                Assert.That(listing.RestockTime, Is.GreaterThan(TimeSpan.Zero));
                Buy(entMan, hub, buyer, Comms);
                Assert.That(GetReputation(entMan, hub), Is.EqualTo(balance));
                Assert.That(listing.PurchaseAmount, Is.EqualTo(amount));
            }

            Assert.That(Find(entMan, "ContractorCommsBlackout"), Has.Count.EqualTo(1));
            Buy(entMan, second, body, Blackout);
            Assert.That(GetReputation(entMan, second), Is.EqualTo(8));
            Assert.That(Find(entMan, "PowerGridCheck"), Has.Count.EqualTo(1));

            // It never happens by itself.
            var proto = server.ProtoMan.Index<EntityPrototype>("ContractorCommsBlackout");
            Assert.That(proto.TryGetComponent<StationEventComponent>(out var stationEvent, entMan.ComponentFactory));
            Assert.That(stationEvent!.Weight, Is.Zero);
            Assert.That(entMan.System<EventManagerSystem>().CanRun(proto, stationEvent, 200, TimeSpan.FromHours(3)), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static bool IsJammed(IEntityManager entMan, IPrototypeManager protoMan, EntityUid user, string channel)
    {
        var ev = new RadioReceiveAttemptEvent(protoMan.Index<Content.Shared.Radio.RadioChannelPrototype>(channel), user, user);
        entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        return ev.Cancelled;
    }

    [Test]
    public async Task BatonUpgradesWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        var hands = entMan.System<SharedHandsSystem>();
        var toggle = entMan.System<ItemToggleSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();

        ContractorHubTest.Setup setup = default!;
        EntityUid baton = default;
        EntityUid target = default;
        EntityUid bystander = default;

        void Use(string prototype)
        {
            var item = entMan.SpawnEntity(prototype, setup.Center);
            interaction.InteractUsing(setup.OwnerBody, item, baton, setup.Center, checkCanInteract: false, checkCanUse: false);
        }

        void Hit(EntityUid victim)
        {
            entMan.EventBus.RaiseLocalEvent(baton,
                new MeleeHitEvent(new List<EntityUid> { victim }, setup.OwnerBody, baton, new DamageSpecifier(), null, setup.Center));
        }

        float Stamina(EntityUid victim) => entMan.GetComponent<StaminaComponent>(victim).StaminaDamage;

        await server.WaitAssertion(() =>
        {
            setup = CreateHub(pair, testMap.Grid, 1, 0);
            var contract = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts.Single();
            Assert.That(entMan.System<ContractorHubSystem>().TryAcceptContract(setup.Hub, contract.Id, Easy));
            target = contract.TargetBody!.Value;
            bystander = ContractorHubTest.SpawnCrew(entMan, setup.Center, "Passenger").Body;

            baton = entMan.SpawnEntity("ContractorBaton", setup.Center);
            var comp = entMan.GetComponent<ContractorBatonComponent>(baton);
            var cuffs = entMan.System<ContractorBatonSystem>().GetCuffs((baton, comp));
            Assert.That(hands.TryPickupAnyHand(setup.OwnerBody, baton));

            // Restraints do not fit without the upgrade.
            Use("Zipties");
            Assert.That(cuffs.Count, Is.Zero);

            foreach (var upgrade in new[] { "Cuffs", "Mute", "Focus" })
            {
                Use($"ContractorBatonUpgrade{upgrade}");
            }

            // A second copy is not wasted.
            Use("ContractorBatonUpgradeMute");
            Assert.That(Find(entMan, "ContractorBatonUpgradeMute").Count(e => !entMan.System<SharedTransformSystem>().ContainsEntity(baton, e)),
                Is.EqualTo(1));

            for (var i = 0; i < 4; i++)
            {
                Use("Zipties");
            }

            Assert.That(cuffs.Count, Is.EqualTo(3));

            // A folded baton does nothing special and can be dropped.
            Hit(bystander);
            Assert.That(entMan.HasComponent<MutedComponent>(bystander), Is.False);

            Assert.That(toggle.TryActivate(baton, setup.OwnerBody));
            Hit(bystander);
            Assert.That(entMan.HasComponent<MutedComponent>(bystander));

            // Contractors can hit themselves as well, which does not start restraining them.
            Hit(setup.OwnerBody);
            Assert.That(entMan.HasComponent<MutedComponent>(setup.OwnerBody));

            // The upgrade makes up for armor, but nobody is knocked out with one hit.
            Hit(target);
            Assert.That(entMan.GetComponent<StaminaComponent>(target).Critical, Is.False);
            Assert.That(Stamina(target), Is.EqualTo(Stamina(bystander)));
        });

        // Two hits are enough for anyone.
        await server.WaitPost(() =>
        {
            Hit(target);
            Assert.That(entMan.GetComponent<StaminaComponent>(target).Critical);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<CuffableComponent>(target).CuffedHandCount, Is.GreaterThan(0));
            Assert.That(entMan.GetComponent<CuffableComponent>(bystander).CuffedHandCount, Is.Zero);
            var comp = entMan.GetComponent<ContractorBatonComponent>(baton);
            Assert.That(entMan.System<ContractorBatonSystem>().GetCuffs((baton, comp)).Count, Is.EqualTo(2));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(hands.CanDrop(setup.OwnerBody, baton));

            // Installing the upgrade locks an already extended baton.
            Use("ContractorBatonUpgradeAntidrop");
            Assert.That(hands.TryDrop(setup.OwnerBody, baton), Is.False);
            Assert.That(toggle.TryDeactivate(baton, setup.OwnerBody));
            Assert.That(hands.TryDrop(setup.OwnerBody, baton));
            Assert.That(toggle.TryActivate(baton));

            // Taking an extended baton locks it, restraints and death release it.
            Assert.That(hands.TryPickupAnyHand(setup.OwnerBody, baton));
            Assert.That(hands.TryDrop(setup.OwnerBody, baton), Is.False);
            var restraints = entMan.SpawnEntity("Handcuffs", setup.Center);
            var cuffable = entMan.System<SharedCuffableSystem>();
            Assert.That(cuffable.TryAddNewCuffs(setup.OwnerBody, bystander, restraints));
            Assert.That(hands.IsHolding(setup.OwnerBody, baton), Is.False);
            cuffable.Uncuff(setup.OwnerBody, null, restraints);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(hands.TryPickupAnyHand(setup.OwnerBody, baton));
            Assert.That(hands.CanDrop(setup.OwnerBody, baton), Is.False);
            entMan.System<MobStateSystem>().ChangeMobState(setup.OwnerBody, MobState.Dead);
            Assert.That(hands.IsHolding(setup.OwnerBody, baton), Is.False, "It falls out of the hand of a corpse.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// How many hits it takes to knock out a target in different armor, without the focus upgrade and with it.
    /// </summary>
    [Test]
    public async Task FocusHelpsAgainstArmor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var entMan = pair.Server.EntMan;
        var testMap = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var hubs = entMan.System<ContractorHubSystem>();
            var setup = CreateHub(pair, testMap.Grid, 6, 0);
            var contracts = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts;

            var baton = entMan.SpawnEntity("ContractorBaton", setup.Center);
            Assert.That(entMan.System<ItemToggleSystem>().TryActivate(baton, setup.OwnerBody));
            var upgrade = entMan.SpawnEntity("ContractorBatonUpgradeFocus", setup.Center);
            entMan.System<SharedInteractionSystem>()
                .InteractUsing(setup.OwnerBody, upgrade, baton, setup.Center, checkCanInteract: false, checkCanUse: false);

            int CountHits(EntityUid victim, string? armor)
            {
                if (armor != null)
                    Assert.That(entMan.System<InventorySystem>().TryEquip(victim, entMan.SpawnEntity(armor, setup.Center), "outerClothing", true, true));

                var stamina = entMan.GetComponent<StaminaComponent>(victim);
                var count = 0;
                while (!stamina.Critical && count < 10)
                {
                    entMan.EventBus.RaiseLocalEvent(baton,
                        new MeleeHitEvent(new List<EntityUid> { victim }, setup.OwnerBody, baton, new DamageSpecifier(), null, setup.Center));
                    count++;
                }

                return count;
            }

            var cases = new (string? Armor, int Hits, int FocusedHits)[]
            {
                (null, 2, 2),
                ("ClothingOuterArmorBasic", 2, 2),
                ("ClothingOuterHardsuitSecurity", 2, 2),
                ("ClothingOuterHardsuitSecurityRed", 3, 2),
                ("ClothingOuterHardsuitSyndie", 3, 3),
            };

            Assert.That(contracts, Has.Count.EqualTo(cases.Length + 1));
            foreach (var (contract, (armor, hits, focusedHits)) in contracts.Zip(cases))
            {
                Assert.That(hubs.TryAcceptContract(setup.Hub, contract.Id, Easy));

                // The upgrade only affects the target of the contract.
                Assert.That(CountHits(ContractorHubTest.SpawnCrew(entMan, setup.Center, "Passenger").Body, armor), Is.EqualTo(hits), armor);
                Assert.That(CountHits(contract.TargetBody!.Value, armor), Is.EqualTo(focusedHits), armor);
                Assert.That(hubs.TryAbandonContract(setup.Hub));
            }

            // Tajarans are knocked out sooner, but not with the first hit through armor either.
            var last = contracts[^1];
            Assert.That(hubs.TryAcceptContract(setup.Hub, last.Id, Easy));
            var tajaran = entMan.SpawnEntity("MobTajaran", setup.Center);
            Assert.That(entMan.GetComponent<StaminaComponent>(tajaran).CritThreshold, Is.EqualTo(75f));
            entMan.System<SharedMindSystem>().TransferTo(last.TargetMind!.Value, tajaran);
            last.TargetBody = tajaran;
            Assert.That(CountHits(tajaran, "ClothingOuterArmorBasic"), Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every installed upgrade is visible on the baton, whether it is extended or not.
    /// </summary>
    [Test]
    public async Task UpgradesAreVisibleOnTheBaton()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        EntityUid body = default;
        EntityUid baton = default;

        await server.WaitAssertion(() =>
        {
            (_, body) = ContractorHubTest.SpawnPlayer(pair, testMap.GridCoords);
            baton = entMan.SpawnEntity("ContractorBaton", testMap.GridCoords);
        });
        await pair.RunTicksSync(15);

        async Task AssertVisible(string state, params ContractorBatonVisuals[] expected)
        {
            await pair.RunTicksSync(15);
            await client.WaitAssertion(() =>
            {
                var sprites = client.System<SpriteSystem>();
                var uid = pair.ToClientUid(baton);
                var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
                foreach (var visual in Enum.GetValues<ContractorBatonVisuals>())
                {
                    Assert.That(sprites.LayerMapTryGet((uid, sprite), visual, out var layer, false), visual.ToString());
                    Assert.That(sprite[layer].Visible, Is.EqualTo(expected.Contains(visual)), visual.ToString());
                }

                Assert.That(sprites.LayerMapTryGet((uid, sprite), ItemToggleVisuals.Layer, out var icon, false));
                Assert.That(sprites.LayerGetRsiState((uid, sprite), icon).Name, Is.EqualTo(state));
            });
        }

        await AssertVisible("icon-off");

        var installed = new List<ContractorBatonVisuals>();
        foreach (var visual in Enum.GetValues<ContractorBatonVisuals>())
        {
            await server.WaitPost(() =>
            {
                var upgrade = entMan.SpawnEntity($"ContractorBatonUpgrade{visual}", testMap.GridCoords);
                entMan.System<SharedInteractionSystem>()
                    .InteractUsing(body, upgrade, baton, testMap.GridCoords, checkCanInteract: false, checkCanUse: false);
            });
            installed.Add(visual);
            await AssertVisible("icon-off", installed.ToArray());
        }

        await server.WaitAssertion(() => Assert.That(entMan.System<ItemToggleSystem>().TryActivate(baton, body)));
        await AssertVisible("icon", installed.ToArray());

        // Every upgrade can be removed, and the loaded restraints are not lost with theirs.
        await server.WaitAssertion(() =>
        {
            var zipties = entMan.SpawnEntity("Zipties", testMap.GridCoords);
            entMan.System<SharedInteractionSystem>()
                .InteractUsing(body, zipties, baton, testMap.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(entMan.System<SharedTransformSystem>().ContainsEntity(baton, zipties));

            var verbSystem = entMan.System<SharedVerbSystem>();
            foreach (var visual in Enum.GetValues<ContractorBatonVisuals>())
            {
                var upgrade = Find(entMan, $"ContractorBatonUpgrade{visual}").Single();
                var verb = verbSystem.GetLocalVerbs(baton, body, typeof(Verb))
                    .Single(v => v.IconEntity == entMan.GetNetEntity(upgrade));
                verbSystem.ExecuteVerb(verb, body, baton);
                Assert.That(entMan.System<SharedTransformSystem>().ContainsEntity(baton, upgrade), Is.False, visual.ToString());
            }

            Assert.That(entMan.GetComponent<ContractorBatonComponent>(baton).Upgrades, Is.EqualTo(ContractorBatonUpgrades.None));
            Assert.That(entMan.EntityExists(zipties));
            Assert.That(entMan.System<SharedTransformSystem>().ContainsEntity(baton, zipties), Is.False);
        });
        await AssertVisible("icon");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LockedBatonIsConfiscated()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var coords = testMap.GridCoords;
            var body = ContractorHubTest.SpawnCrew(entMan, coords, "Passenger").Body;
            var baton = entMan.SpawnEntity("ContractorBaton", coords);
            var upgrade = entMan.SpawnEntity("ContractorBatonUpgradeAntidrop", coords);
            entMan.System<SharedInteractionSystem>().InteractUsing(body, upgrade, baton, coords, checkCanInteract: false, checkCanUse: false);
            Assert.That(entMan.System<ItemToggleSystem>().TryActivate(baton));
            Assert.That(hands.TryPickupAnyHand(body, baton));
            Assert.That(hands.CanDrop(body, baton), Is.False);

            // A balloon would take the prisoner out of the jail.
            entMan.AddComponent<FultonedComponent>(body);

            Assert.That(entMan.System<ContractorJailSystem>().TryImprison(body, "ContractorJail", coords, coords, 5f, null));
            Assert.That(entMan.EntityExists(baton));
            Assert.That(hands.EnumerateHeld(body), Does.Not.Contain(baton));
            Assert.That(entMan.HasComponent<FultonedComponent>(body), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PinpointerTracksContractForOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        ContractorHubTest.Setup setup = default!;
        EntityUid uid = default;
        PinpointerComponent pinpointer = default!;
        ContractorHubComponent hub = default!;

        await server.WaitAssertion(() =>
        {
            setup = CreateHub(pair, testMap.Grid, 1, 1);
            hub = entMan.GetComponent<ContractorHubComponent>(setup.Hub);
            Buy(entMan, setup.Hub, setup.OwnerBody, "ContractorHubPinpointer");
            uid = Find(entMan, "ContractorPinpointer").Single();
            pinpointer = entMan.GetComponent<PinpointerComponent>(uid);
            entMan.System<SharedTransformSystem>()
                .SetCoordinates(hub.Contracts[0].TargetBody!.Value, setup.Center.Offset(new Vector2(6f, 0f)));

            // Strangers cannot turn it on.
            var stranger = ContractorHubTest.SpawnCrew(entMan, setup.Center, "Passenger").Body;
            entMan.EventBus.RaiseLocalEvent(uid, new ActivateInWorldEvent(stranger, uid, true));
            Assert.That(pinpointer.IsActive, Is.False);
            entMan.EventBus.RaiseLocalEvent(uid, new ActivateInWorldEvent(setup.OwnerBody, uid, true));
            Assert.That(pinpointer.IsActive);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(pinpointer.Targets, Is.Empty, "There is no active contract yet.");
            Assert.That(entMan.System<ContractorHubSystem>().TryAcceptContract(setup.Hub, hub.Contracts[0].Id, Easy));
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(pinpointer.Targets, Is.EqualTo(new[] { hub.Contracts[0].TargetBody!.Value }));
            Assert.That(pinpointer.DistanceToTarget, Is.Not.EqualTo(Distance.Unknown));

            // It shows nothing to a thief, even if it was turned on.
            var hands = entMan.System<SharedHandsSystem>();
            var thief = ContractorHubTest.SpawnCrew(entMan, setup.Center, "Passenger").Body;
            Assert.That(hands.TryDrop(setup.OwnerBody, uid));
            Assert.That(hands.TryPickupAnyHand(thief, uid));
            Assert.That(pinpointer.IsActive, Is.False);
            Assert.That(pinpointer.Targets, Is.Empty);

            Assert.That(hands.TryDrop(thief, uid));
            Assert.That(hands.TryPickupAnyHand(setup.OwnerBody, uid));
            entMan.EventBus.RaiseLocalEvent(uid, new ActivateInWorldEvent(setup.OwnerBody, uid, true));
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(pinpointer.Targets, Has.Count.EqualTo(1));
            Assert.That(entMan.System<ContractorHubSystem>().TryAbandonContract(setup.Hub));
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(pinpointer.Targets, Is.Empty);
            Assert.That(pinpointer.DistanceToTarget, Is.EqualTo(Distance.Unknown));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FultonLiftsPeople()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();

        ContractorHubTest.Setup setup = default!;
        EntityUid target = default;

        await server.WaitAssertion(() =>
        {
            setup = CreateHub(pair, testMap.Grid, 1, 1);
            target = entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts[0].TargetBody!.Value;
            Buy(entMan, setup.Hub, setup.OwnerBody, "ContractorHubFulton");
            var fulton = Find(entMan, "ContractorFulton").Single();
            Assert.That(Find(entMan, "FultonBeacon"), Has.Count.EqualTo(1));

            // The beacon that is already placed somewhere else.
            var beacon = entMan.SpawnEntity("FultonBeacon", otherMap.GridCoords);
            entMan.System<Content.Shared.Foldable.FoldableSystem>()
                .SetFolded(beacon, entMan.GetComponent<Content.Shared.Foldable.FoldableComponent>(beacon), false);
            var hands = entMan.System<SharedHandsSystem>();
            hands.TryDrop(setup.OwnerBody, setup.Hub);
            foreach (var held in hands.EnumerateHeld(setup.OwnerBody).ToArray())
            {
                hands.TryDrop(setup.OwnerBody, held);
            }

            Assert.That(hands.TryPickupAnyHand(setup.OwnerBody, fulton));
            entMan.EventBus.RaiseLocalEvent(fulton, new AfterInteractEvent(setup.OwnerBody, fulton, beacon, otherMap.GridCoords, true));
            entMan.EventBus.RaiseLocalEvent(fulton, new AfterInteractEvent(setup.OwnerBody, fulton, target, setup.Center, true));
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            var fultoned = entMan.GetComponent<FultonedComponent>(target);
            fultoned.NextFulton = TimeSpan.Zero;
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<TransformComponent>(target).MapID, Is.EqualTo(otherMap.MapId)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PartnerKnowsTheContractor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        ContractorHubTest.Setup setup = default!;
        await server.WaitAssertion(() =>
        {
            setup = CreateHub(pair, testMap.Grid, 1, 3);
            Buy(entMan, setup.Hub, setup.OwnerBody, "ContractorHubPartner");
            var radio = Find(entMan, "ContractorPartnerBeacon").Single();
            Assert.That(entMan.HasComponent<GhostRoleComponent>(radio));

            var ev = new TakeGhostRoleEvent(pair.Player!);
            entMan.EventBus.RaiseLocalEvent(radio, ref ev);
            Assert.That(ev.TookRole);
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            var partner = Find(entMan, "MobHumanContractorPartner").Single();
            var comp = entMan.GetComponent<ContractorPartnerComponent>(partner);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(partner));
            Assert.That(comp.Contractor, Is.EqualTo(setup.Owner));
            Assert.That(comp.Briefed);
            Assert.That(Find(entMan, "ContractorPartnerBeacon"), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Opens the shop through the window with a real client.
    /// </summary>
    [Test]
    public async Task ShopOpensOnlyForOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var loc = client.ResolveDependency<ILocalizationManager>();
        ContractorHubTest.Setup setup = default!;
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            // Nobody to kidnap is not a reason to close the shop.
            setup = ContractorHubTest.CreateSetup(entMan, server.ProtoMan, testMap.Grid, 0);
            entMan.DeleteEntity(setup.OwnerBody);
            (var mind, body) = ContractorHubTest.SpawnPlayer(pair, setup.Center);
            entMan.System<SharedRoleSystem>().MindAddRole(mind, "MindRoleTraitor", silent: true);
            Assert.That(entMan.System<ContractorHubSystem>().TrySetupHub(setup.Hub, mind));
            Assert.That(hands.TryPickupAnyHand(body, setup.Hub));
        });
        await pair.RunTicksSync(15);
        await ContractorHubTest.UseInHand(pair);

        Assert.That(entMan.GetComponent<ContractorHubComponent>(setup.Hub).Contracts, Is.Empty);
        await client.WaitAssertion(() =>
            Assert.That(ContractorHubTest.FindControls<RichTextLabel>(client).Where(l => l.VisibleInTree).Select(l => l.GetMessage()),
                Does.Contain(loc.GetString("contractor-hub-ui-no-contracts"))));

        Button button = default!;
        await client.WaitPost(() => button = ContractorHubTest.FindControls<Button>(client)
            .First(b => b.VisibleInTree && b.Text == loc.GetString("contractor-hub-ui-shop")));
        await ContractorHubTest.Click(pair, button);
        await pair.RunTicksSync(15);

        Assert.That(ui.IsUiOpen(setup.Hub, StoreUiKey.Key, body));
        await client.WaitAssertion(() =>
        {
            Assert.That(ContractorHubTest.FindControls<StoreListingControl>(client), Has.Count.EqualTo(3));
            button = ContractorHubTest.FindControls<Button>(client)
                .First(b => b.VisibleInTree && b.Text == loc.GetString("store-category-contractor-equipment"));
        });
        await ContractorHubTest.Click(pair, button);
        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var listings = ContractorHubTest.FindControls<StoreListingControl>(client);
            Assert.That(listings, Has.Count.EqualTo(9));

            // Long names must not overlap the price.
            foreach (var header in ContractorHubTest.FindControls<StoreListingHeader>(client))
            {
                var children = header.Children.ToArray();
                for (var i = 1; i < children.Length; i++)
                {
                    var previous = children[i - 1];
                    Assert.That(previous.Position.X + previous.Width, Is.LessThanOrEqualTo(children[i].Position.X + 0.5f));
                    Assert.That(children[i].Position.X + children[i].Width, Is.LessThanOrEqualTo(header.Width + 0.5f));
                }

                Assert.That(children[^1].Width, Is.GreaterThan(0));
            }
        });

        // The shop closes when the terminal leaves the hand.
        await server.WaitAssertion(() =>
        {
            Assert.That(hands.TryDrop(body, setup.Hub));
            Assert.That(ui.IsUiOpen(setup.Hub, StoreUiKey.Key), Is.False);

            var (_, thief) = ContractorHubTest.SpawnPlayer(pair, setup.Center);
            Assert.That(hands.TryPickupAnyHand(thief, setup.Hub));
        });
        await pair.RunTicksSync(15);
        await ContractorHubTest.UseInHand(pair);

        // The window of a thief has no button, but a modified client can still send the message.
        await client.WaitPost(() => client.System<SharedUserInterfaceSystem>()
            .ClientSendUiMessage(pair.ToClientUid(setup.Hub), ContractorHubUiKey.Key, new ContractorHubShopMessage()));
        await pair.RunTicksSync(15);
        Assert.That(ui.IsUiOpen(setup.Hub, StoreUiKey.Key), Is.False);

        // Or open the shop and buy something directly.
        await client.WaitPost(() =>
        {
            var clientUi = client.System<SharedUserInterfaceSystem>();
            clientUi.ClientSendUiMessage(pair.ToClientUid(setup.Hub), StoreUiKey.Key, new OpenBoundInterfaceMessage());
            clientUi.ClientSendUiMessage(pair.ToClientUid(setup.Hub), StoreUiKey.Key, new StoreBuyListingMessage(Reroll));
        });
        await pair.RunTicksSync(15);
        Assert.That(ui.IsUiOpen(setup.Hub, StoreUiKey.Key), Is.False);
        Assert.That(GetListing(entMan, setup.Hub, Reroll).PurchaseAmount, Is.Zero);

        await pair.CleanReturnAsync();
    }
}
