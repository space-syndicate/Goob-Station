// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Shared.Store;

namespace Content.Server._CorvaxGoob.Contractor;

/// <summary>
/// Only allows a listing to be bought while the store has an open offer to become a contractor.
/// </summary>
public sealed partial class ContractorOfferCondition : ListingCondition
{
    public override bool Condition(ListingConditionArgs args)
    {
        return args.EntityManager.HasComponent<ContractorOfferComponent>(args.StoreEntity);
    }
}
