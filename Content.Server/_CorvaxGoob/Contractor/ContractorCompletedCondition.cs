// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Content.Shared._CorvaxGoob.Contractor;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._CorvaxGoob.Contractor;

/// <summary>
/// Only shows a listing to a contractor who completed every single contract of the hub.
/// </summary>
public sealed partial class ContractorCompletedCondition : ListingCondition
{
    /// <summary>
    /// If set, all contracts also have to be completed at this difficulty.
    /// </summary>
    [DataField]
    public ProtoId<ContractorDifficultyPrototype>? Difficulty;

    public override bool Condition(ListingConditionArgs args)
    {
        return args.StoreEntity is { } store
               && args.EntityManager.System<ContractorHubSystem>().HasCompletedAllContracts(store, Difficulty);
    }
}
