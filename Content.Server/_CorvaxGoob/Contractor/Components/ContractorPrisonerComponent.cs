// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Marks a body that is held in a Syndicate jail and will be returned to the station.
/// </summary>
[RegisterComponent, Access(typeof(ContractorJailSystem))]
public sealed partial class ContractorPrisonerComponent : Component
{
    /// <summary>
    /// The entity with <see cref="ContractorJailComponent"/> that keeps track of the sentence.
    /// </summary>
    [DataField]
    public EntityUid Jail;
}
