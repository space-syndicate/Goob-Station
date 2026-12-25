// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using JetBrains.Annotations;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Shared._CorvaxGoob.Contractor;

/// <summary>
/// Installs upgrades into contractor batons, removes them and keeps batons with the antidrop upgrade in hands.
/// </summary>
public sealed partial class ContractorBatonSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly LocId Installed = "contractor-baton-popup-installed";
    private static readonly LocId InstalledCuffs = "contractor-baton-popup-installed-cuffs";
    private static readonly LocId Removed = "contractor-baton-popup-removed";
    private static readonly LocId AlreadyInstalled = "contractor-baton-popup-already-installed";
    private static readonly LocId NoCuffsUpgrade = "contractor-baton-popup-no-cuffs-upgrade";
    private static readonly LocId CuffsFull = "contractor-baton-popup-cuffs-full";
    private static readonly LocId CuffsLoaded = "contractor-baton-popup-cuffs-loaded";
    private static readonly LocId ExamineRemove = "contractor-baton-examine-remove";
    private static readonly LocId ExamineCuffs = "contractor-baton-examine-cuffs";
    private static readonly LocId ExamineMute = "contractor-baton-examine-mute";
    private static readonly LocId ExamineFocus = "contractor-baton-examine-focus";
    private static readonly LocId ExamineAntidrop = "contractor-baton-examine-antidrop";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContractorBatonComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<ContractorBatonComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ContractorBatonComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<ContractorBatonComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ContractorBatonComponent, ContainerGettingRemovedAttemptEvent>(OnRemoveAttempt);
    }

    /// <summary>
    /// Whether an upgrade is installed into the baton.
    /// </summary>
    [PublicAPI]
    public bool HasUpgrade(Entity<ContractorBatonComponent> ent, ContractorBatonUpgrades upgrade)
    {
        return (ent.Comp.Upgrades & upgrade) == upgrade;
    }

    /// <summary>
    /// Gets the restraints that are loaded into the baton.
    /// </summary>
    [PublicAPI]
    public BaseContainer GetCuffs(Entity<ContractorBatonComponent> ent)
    {
        return _container.EnsureContainer<Container>(ent, ContractorBatonComponent.CuffsContainer);
    }

    private void OnInit(Entity<ContractorBatonComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ContractorBatonComponent.UpgradesContainer);
        _container.EnsureContainer<Container>(ent, ContractorBatonComponent.CuffsContainer);
    }

    private void OnInteractUsing(Entity<ContractorBatonComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<ContractorBatonUpgradeComponent>(args.Used, out var upgrade))
        {
            args.Handled = true;
            InstallUpgrade(ent, (args.Used, upgrade), args.User);
        }
        else if (Prototype(args.Used) is { } proto && ent.Comp.AllowedCuffs.Contains(proto.ID))
        {
            args.Handled = true;
            LoadCuffs(ent, args.Used, args.User);
        }
    }

    private void InstallUpgrade(Entity<ContractorBatonComponent> ent, Entity<ContractorBatonUpgradeComponent> upgrade, EntityUid user)
    {
        if (HasUpgrade(ent, upgrade.Comp.Upgrade))
        {
            _popup.PopupClient(Loc.GetString(AlreadyInstalled), ent, user);
            return;
        }

        var container = _container.EnsureContainer<Container>(ent, ContractorBatonComponent.UpgradesContainer);
        if (!_container.Insert(upgrade.Owner, container))
            return;

        ent.Comp.Upgrades |= upgrade.Comp.Upgrade;
        Dirty(ent);
        UpdateVisuals(ent);

        // This one does nothing until it is loaded.
        var message = upgrade.Comp.Upgrade == ContractorBatonUpgrades.Cuffs ? InstalledCuffs : Installed;
        _popup.PopupClient(Loc.GetString(message), ent, user);
    }

    private void OnGetVerbs(Entity<ContractorBatonComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        var container = _container.EnsureContainer<Container>(ent, ContractorBatonComponent.UpgradesContainer);
        foreach (var uid in container.ContainedEntities)
        {
            if (!TryComp<ContractorBatonUpgradeComponent>(uid, out var upgrade))
                continue;

            args.Verbs.Add(new Verb
            {
                Text = Name(uid),
                Category = VerbCategory.Eject,
                IconEntity = GetNetEntity(uid),
                Act = () => RemoveUpgrade(ent, (uid, upgrade), user),
            });
        }
    }

    private void RemoveUpgrade(Entity<ContractorBatonComponent> ent, Entity<ContractorBatonUpgradeComponent> upgrade, EntityUid user)
    {
        var container = _container.EnsureContainer<Container>(ent, ContractorBatonComponent.UpgradesContainer);
        if (!container.Contains(upgrade) || !_container.Remove(upgrade.Owner, container))
            return;

        ent.Comp.Upgrades &= ~upgrade.Comp.Upgrade;
        Dirty(ent);
        UpdateVisuals(ent);

        // The restraints cannot be used without the upgrade.
        if (upgrade.Comp.Upgrade == ContractorBatonUpgrades.Cuffs)
            _container.EmptyContainer(GetCuffs(ent), destination: Transform(user).Coordinates);

        _hands.PickupOrDrop(user, upgrade);
        _popup.PopupClient(Loc.GetString(Removed), ent, user);
    }

    private void UpdateVisuals(Entity<ContractorBatonComponent> ent)
    {
        _appearance.SetData(ent, ContractorBatonVisuals.Cuffs, HasUpgrade(ent, ContractorBatonUpgrades.Cuffs));
        _appearance.SetData(ent, ContractorBatonVisuals.Mute, HasUpgrade(ent, ContractorBatonUpgrades.Mute));
        _appearance.SetData(ent, ContractorBatonVisuals.Focus, HasUpgrade(ent, ContractorBatonUpgrades.Focus));
        _appearance.SetData(ent, ContractorBatonVisuals.Antidrop, HasUpgrade(ent, ContractorBatonUpgrades.Antidrop));
    }

    private void LoadCuffs(Entity<ContractorBatonComponent> ent, EntityUid cuffs, EntityUid user)
    {
        if (!HasUpgrade(ent, ContractorBatonUpgrades.Cuffs))
        {
            _popup.PopupClient(Loc.GetString(NoCuffsUpgrade), ent, user);
            return;
        }

        var container = GetCuffs(ent);
        if (container.Count >= ent.Comp.MaxCuffs)
        {
            _popup.PopupClient(Loc.GetString(CuffsFull), ent, user);
            return;
        }

        if (_container.Insert(cuffs, container))
            _popup.PopupClient(Loc.GetString(CuffsLoaded, ("count", container.Count), ("max", ent.Comp.MaxCuffs)), ent, user);
    }

    private void OnExamined(Entity<ContractorBatonComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Upgrades == ContractorBatonUpgrades.None)
            return;

        using (args.PushGroup(nameof(ContractorBatonComponent)))
        {
            if (HasUpgrade(ent, ContractorBatonUpgrades.Cuffs))
                args.PushMarkup(Loc.GetString(ExamineCuffs, ("count", GetCuffs(ent).Count), ("max", ent.Comp.MaxCuffs)));

            if (HasUpgrade(ent, ContractorBatonUpgrades.Mute))
                args.PushMarkup(Loc.GetString(ExamineMute));

            if (HasUpgrade(ent, ContractorBatonUpgrades.Focus))
                args.PushMarkup(Loc.GetString(ExamineFocus));

            if (HasUpgrade(ent, ContractorBatonUpgrades.Antidrop))
                args.PushMarkup(Loc.GetString(ExamineAntidrop));

            args.PushMarkup(Loc.GetString(ExamineRemove), -1);
        }
    }

    private void OnRemoveAttempt(Entity<ContractorBatonComponent> ent, ref ContainerGettingRemovedAttemptEvent args)
    {
        // The state from the server has to be applied as it is.
        if (!_timing.ApplyingState && IsLocked(ent, args.Container.Owner))
            args.Cancel();
    }

    /// <summary>
    /// Whether an extended baton is locked in the hand of its holder.
    /// Anyone can take it from a corpse or from a restrained holder.
    /// </summary>
    private bool IsLocked(Entity<ContractorBatonComponent> ent, EntityUid holder)
    {
        return HasUpgrade(ent, ContractorBatonUpgrades.Antidrop)
               && _toggle.IsActivated(ent.Owner)
               && _hands.IsHolding(holder, ent)
               && !_mobState.IsDead(holder)
               && !(TryComp<CuffableComponent>(holder, out var cuffable) && cuffable.CuffedHandCount > 0);
    }
}
