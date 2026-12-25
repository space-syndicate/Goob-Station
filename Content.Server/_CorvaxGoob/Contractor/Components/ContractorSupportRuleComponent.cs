// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Content.Shared.Store;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Marks a game rule that was requested by a contractor. Keeps the cooldown of the request for all contractors.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(ContractorHubSystem))]
public sealed partial class ContractorSupportRuleComponent : Component
{
    /// <summary>
    /// The listing that started the rule.
    /// </summary>
    [DataField]
    public ProtoId<ListingPrototype> Listing;

    /// <summary>
    /// When the listing can be bought again.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyTime;
}
