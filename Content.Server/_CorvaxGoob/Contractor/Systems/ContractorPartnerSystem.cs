// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server._Goobstation.Wizard.Store;
using Content.Server.Antag;
using Content.Server.Ghost.Roles.Events;
using Content.Shared.Mind;
using Robust.Shared.Player;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

/// <summary>
/// Tells the partners of contractors who they work for.
/// </summary>
public sealed partial class ContractorPartnerSystem : EntitySystem
{
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private SharedMindSystem _mind = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContractorPartnerBeaconComponent, ItemPurchasedEvent>(OnPurchased);
        SubscribeLocalEvent<ContractorPartnerComponent, GhostRoleSpawnerUsedEvent>(OnSpawned);
        SubscribeLocalEvent<ContractorPartnerComponent, PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void OnPurchased(Entity<ContractorPartnerBeaconComponent> ent, ref ItemPurchasedEvent args)
    {
        if (_mind.TryGetMind(args.Buyer, out var mind, out _))
            ent.Comp.Contractor = mind;
    }

    private void OnSpawned(Entity<ContractorPartnerComponent> ent, ref GhostRoleSpawnerUsedEvent args)
    {
        if (TryComp<ContractorPartnerBeaconComponent>(args.Spawner, out var beacon))
            ent.Comp.Contractor = beacon.Contractor;
    }

    private void OnPlayerAttached(Entity<ContractorPartnerComponent> ent, ref PlayerAttachedEvent args)
    {
        if (ent.Comp.Briefed)
            return;

        ent.Comp.Briefed = true;

        var briefing = TryComp<MindComponent>(ent.Comp.Contractor, out var mind) && mind.CharacterName is { } name
            ? Loc.GetString("contractor-partner-briefing", ("name", name))
            : Loc.GetString("contractor-partner-briefing-unknown");

        _antag.SendBriefing(args.Player, briefing, Color.Crimson, null);
    }
}
