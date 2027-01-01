// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Contractor.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._CorvaxGoob.Contractor.Components;

/// <summary>
/// A pinpointer that shows the target of the active contract, but only to its owner.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(ContractorPinpointerSystem))]
public sealed partial class ContractorPinpointerComponent : Component
{
    /// <summary>
    /// Mind of the owner. Set to the buyer, or to the first one who turns the pinpointer on.
    /// </summary>
    [DataField]
    public EntityUid? Owner;

    /// <summary>
    /// How often the pinpointer checks who the current target is.
    /// </summary>
    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// When the next check happens.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
