// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// An agent who was called to help a contractor.
/// </summary>
[RegisterComponent]
[Access(typeof(ContractorPartnerSystem))]
public sealed partial class ContractorPartnerComponent : Component
{
    /// <summary>
    /// Mind of the contractor who called the partner.
    /// </summary>
    [DataField]
    public EntityUid? Contractor;

    /// <summary>
    /// Whether the partner already knows who they work for.
    /// </summary>
    [DataField]
    public bool Briefed;
}

/// <summary>
/// A device that calls a <see cref="ContractorPartnerComponent"/>.
/// </summary>
[RegisterComponent]
[Access(typeof(ContractorPartnerSystem))]
public sealed partial class ContractorPartnerBeaconComponent : Component
{
    /// <summary>
    /// Mind of the contractor who bought the device.
    /// </summary>
    [DataField]
    public EntityUid? Contractor;
}
