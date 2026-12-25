// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Marks the place where the Syndicate is about to open an extraction portal.
/// </summary>
[RegisterComponent, Access(typeof(ContractorHubSystem))]
[AutoGenerateComponentPause]
public sealed partial class ContractorFlareComponent : Component
{
    /// <summary>
    /// How long the flare burns before the portal opens.
    /// </summary>
    [DataField]
    public TimeSpan OpenDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The portal to open.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Portal;

    /// <summary>
    /// The hub that called for the extraction.
    /// </summary>
    [DataField]
    public EntityUid? Hub;

    /// <summary>
    /// The contract the extraction was called for.
    /// </summary>
    [DataField]
    public int ContractId;

    /// <summary>
    /// When the portal opens.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan OpenTime;
}
