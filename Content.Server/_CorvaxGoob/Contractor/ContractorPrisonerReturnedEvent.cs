// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Components;

namespace Content.Server._CorvaxGoob.Contractor;

/// <summary>
/// Raised on an entity with <see cref="ContractorJailComponent"/> after the sentence is over
/// and everything that was held there is back on the station.
/// </summary>
/// <param name="Prisoner">The returned body. Null if there was nobody to return.</param>
[ByRefEvent]
public readonly record struct ContractorPrisonerReturnedEvent(EntityUid? Prisoner);
