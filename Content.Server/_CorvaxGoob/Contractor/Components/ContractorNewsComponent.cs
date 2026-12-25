// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// Added to the jail of a contract target. Holds what the press learns about the kidnapping once it is over.
/// </summary>
[RegisterComponent, Access(typeof(ContractorNewsSystem))]
public sealed partial class ContractorNewsComponent : Component
{
    /// <summary>
    /// Station whose crew reads the news.
    /// </summary>
    [DataField]
    public EntityUid? Station;

    /// <summary>
    /// The hub with the contract.
    /// </summary>
    [DataField]
    public EntityUid? Hub;

    /// <summary>
    /// Initials of the target. The full name is not published.
    /// </summary>
    [DataField]
    public string Initials = string.Empty;

    /// <summary>
    /// Localized job title of the target.
    /// </summary>
    [DataField]
    public string Job = string.Empty;

    /// <summary>
    /// Why the Syndicate wanted the target.
    /// </summary>
    [DataField]
    public LocId? Reason;

    /// <summary>
    /// Whether the target is back and the story is out.
    /// </summary>
    [DataField]
    public bool Published;
}
