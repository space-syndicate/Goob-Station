// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Marks the uplink of a traitor who was offered to become a contractor.
/// </summary>
[RegisterComponent, Access(typeof(ContractorOfferSystem)), AutoGenerateComponentPause]
public sealed partial class ContractorOfferComponent : Component
{
    /// <summary>
    /// When the offer is withdrawn.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;
}
