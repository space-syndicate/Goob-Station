// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Marks the untouched uplink of a traitor who was not offered to become a contractor yet.
/// </summary>
[RegisterComponent, Access(typeof(ContractorOfferSystem)), AutoGenerateComponentPause]
public sealed partial class ContractorCandidateComponent : Component
{
    /// <summary>
    /// When the traitor can get the offer.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyTime;

    /// <summary>
    /// How much the traitor started with. This is the price of the offer.
    /// </summary>
    [DataField]
    public FixedPoint2 StartingBalance;
}
