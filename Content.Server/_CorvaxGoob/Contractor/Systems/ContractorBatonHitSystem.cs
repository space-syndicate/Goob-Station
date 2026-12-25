// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Popups;
using Content.Shared._CorvaxGoob.Contractor;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.Muting;
using Content.Shared.StatusEffect;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

/// <summary>
/// Applies the effects of contractor baton upgrades to the targets of the baton.
/// </summary>
public sealed partial class ContractorBatonHitSystem : EntitySystem
{
    [Dependency] private ContractorBatonSystem _baton = default!;
    [Dependency] private ContractorHubSystem _hub = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    private static readonly ProtoId<StatusEffectPrototype> Muted = "Muted";
    private static readonly LocId MutedUser = "contractor-baton-popup-muted-user";
    private static readonly LocId MutedTarget = "contractor-baton-popup-muted-target";
    private static readonly LocId NoCuffs = "contractor-baton-popup-no-cuffs";
    private static readonly LocId CuffingUser = "contractor-baton-popup-cuffing-user";
    private static readonly LocId CuffingTarget = "contractor-baton-popup-cuffing-target";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContractorBatonComponent, MeleeHitEvent>(OnMeleeHit, after: [typeof(SharedStaminaSystem)]);
        SubscribeLocalEvent<ContractorBatonComponent, ContractorBatonCuffDoAfterEvent>(OnCuffDoAfter);
    }

    private void OnMeleeHit(Entity<ContractorBatonComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !_toggle.IsActivated(ent.Owner))
            return;

        foreach (var target in args.HitEntities)
        {
            if (TerminatingOrDeleted(target))
                continue;

            if (_baton.HasUpgrade(ent, ContractorBatonUpgrades.Mute))
                Mute(ent, args.User, target);

            if (target == args.User)
                continue;

            if (_baton.HasUpgrade(ent, ContractorBatonUpgrades.Focus)
                && TryComp<StaminaComponent>(target, out var stamina)
                && _hub.IsActiveTarget(args.User, target))
            {
                // Some species have less stamina than others.
                var limit = stamina.CritThreshold * ent.Comp.FocusStaminaLimit;
                var bonus = MathF.Min(ent.Comp.FocusStaminaDamage, limit - stamina.StaminaDamage);
                if (bonus > 0f)
                    _stamina.TakeStaminaDamage(target, bonus, stamina, source: args.User, with: ent);
            }

            if (_baton.HasUpgrade(ent, ContractorBatonUpgrades.Cuffs))
                TryStartCuffing(ent, args.User, target);
        }
    }

    private void Mute(Entity<ContractorBatonComponent> ent, EntityUid user, EntityUid target)
    {
        var alreadyMuted = HasComp<MutedComponent>(target);
        if (!_statusEffects.TryAddStatusEffect<MutedComponent>(target, Muted, ent.Comp.MuteTime, true) || alreadyMuted)
            return;

        _popup.PopupEntity(Loc.GetString(MutedTarget), target, target, PopupType.MediumCaution);
        if (user != target)
            _popup.PopupEntity(Loc.GetString(MutedUser, ("target", Identity.Entity(target, EntityManager, user))), target, user);
    }

    private void TryStartCuffing(Entity<ContractorBatonComponent> ent, EntityUid user, EntityUid target)
    {
        var cuffs = _baton.GetCuffs(ent);
        if (!CanCuff(target))
            return;

        if (cuffs.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString(NoCuffs), ent, user);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.CuffDelay, new ContractorBatonCuffDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            BreakOnWeightlessMove = false,
            NeedHand = true,
            // Another hit must not start it over.
            CancelDuplicate = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        if (TryComp<HandcuffComponent>(cuffs.ContainedEntities[0], out var handcuff))
            _audio.PlayPvs(handcuff.StartCuffSound, target);

        _popup.PopupEntity(Loc.GetString(CuffingUser, ("target", Identity.Entity(target, EntityManager, user))), target, user);
        _popup.PopupEntity(Loc.GetString(CuffingTarget, ("user", Identity.Entity(user, EntityManager, target))),
            target,
            target,
            PopupType.LargeCaution);
    }

    private void OnCuffDoAfter(Entity<ContractorBatonComponent> ent, ref ContractorBatonCuffDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;

        var container = _baton.GetCuffs(ent);
        if (container.Count == 0 || !CanCuff(target))
            return;

        var cuffs = container.ContainedEntities[0];
        if (!_container.Remove(cuffs, container, destination: Transform(target).Coordinates))
            return;

        if (!_cuffable.TryAddNewCuffs(target, args.User, cuffs))
        {
            _container.Insert(cuffs, container);
            return;
        }

        if (TryComp<HandcuffComponent>(cuffs, out var handcuff))
            _audio.PlayPvs(handcuff.EndCuffSound, target);
    }

    /// <summary>
    /// Whether a target is too weak to resist and is not restrained yet.
    /// </summary>
    private bool CanCuff(EntityUid target)
    {
        return TryComp<CuffableComponent>(target, out var cuffable)
               && TryComp<HandsComponent>(target, out var hands)
               && hands.Count > cuffable.CuffedHandCount
               && (_mobState.IsIncapacitated(target)
                   || TryComp<StaminaComponent>(target, out var stamina) && stamina.Critical);
    }
}
