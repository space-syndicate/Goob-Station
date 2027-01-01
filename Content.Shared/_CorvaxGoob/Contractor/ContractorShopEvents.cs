// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Shared._CorvaxGoob.Contractor;

/// <summary>
/// Product of a reputation shop listing that replaces the available contracts with new ones.
/// </summary>
[DataDefinition]
public sealed partial class ContractorRerollEvent : EntityEventArgs;

/// <summary>
/// Product of a reputation shop listing that starts a game rule to help the contractor.
/// The cooldown is shared between all contractors.
/// </summary>
[DataDefinition]
public sealed partial class ContractorSupportEvent : EntityEventArgs
{
    /// <summary>
    /// The game rule to start.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Rule;

    /// <summary>
    /// How long it takes until any contractor can request this again.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(10);
}
