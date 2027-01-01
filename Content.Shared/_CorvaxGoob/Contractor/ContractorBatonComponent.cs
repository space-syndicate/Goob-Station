// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._CorvaxGoob.Contractor;

/// <summary>
/// A baton that accepts <see cref="ContractorBatonUpgradeComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ContractorBatonSystem))]
public sealed partial class ContractorBatonComponent : Component
{
    /// <summary>
    /// Container with the installed upgrades.
    /// </summary>
    public const string UpgradesContainer = "contractor_baton_upgrades";

    /// <summary>
    /// Container with the loaded restraints.
    /// </summary>
    public const string CuffsContainer = "contractor_baton_cuffs";

    /// <summary>
    /// Upgrades that are already installed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContractorBatonUpgrades Upgrades;

    /// <summary>
    /// Restraints that can be loaded into a baton with <see cref="ContractorBatonUpgrades.Cuffs"/>.
    /// </summary>
    [DataField]
    public List<EntProtoId> AllowedCuffs = new() { "Zipties", "Cablecuffs" };

    /// <summary>
    /// How many restraints fit into the baton.
    /// </summary>
    [DataField]
    public int MaxCuffs = 3;

    /// <summary>
    /// How long it takes to restrain an exhausted target.
    /// </summary>
    [DataField]
    public TimeSpan CuffDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a target cannot speak after a hit with <see cref="ContractorBatonUpgrades.Mute"/>.
    /// </summary>
    [DataField]
    public TimeSpan MuteTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Additional stamina damage to the target of the active contract with <see cref="ContractorBatonUpgrades.Focus"/>.
    /// </summary>
    [DataField]
    public float FocusStaminaDamage = 30f;

    /// <summary>
    /// <see cref="ContractorBatonUpgrades.Focus"/> does not exhaust the target beyond this fraction of their stamina.
    /// It makes up for armor, but never knocks out with the first hit and leaves enough stamina to stand up.
    /// </summary>
    [DataField]
    public float FocusStaminaLimit = 0.85f;
}

/// <summary>
/// An item that improves a baton with <see cref="ContractorBatonComponent"/> when used on it.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ContractorBatonSystem))]
public sealed partial class ContractorBatonUpgradeComponent : Component
{
    /// <summary>
    /// What the item adds to the baton.
    /// </summary>
    [DataField(required: true)]
    public ContractorBatonUpgrades Upgrade;
}

/// <summary>
/// Upgrades of the contractor baton.
/// </summary>
[Flags]
[Serializable, NetSerializable]
public enum ContractorBatonUpgrades : byte
{
    None = 0,

    /// <summary>
    /// Restrains exhausted targets.
    /// </summary>
    Cuffs = 1 << 0,

    /// <summary>
    /// Makes targets unable to speak for a while.
    /// </summary>
    Mute = 1 << 1,

    /// <summary>
    /// Deals more stamina damage to the target of the active contract.
    /// </summary>
    Focus = 1 << 2,

    /// <summary>
    /// An extended baton cannot be dropped.
    /// </summary>
    Antidrop = 1 << 3,
}

/// <summary>
/// Appearance data of the installed upgrades, also used as the keys of their sprite layers.
/// </summary>
[Serializable, NetSerializable]
public enum ContractorBatonVisuals : byte
{
    Cuffs,
    Mute,
    Focus,
    Antidrop,
}

/// <summary>
/// Raised on the baton when its owner finishes restraining a target with it.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ContractorBatonCuffDoAfterEvent : SimpleDoAfterEvent;
