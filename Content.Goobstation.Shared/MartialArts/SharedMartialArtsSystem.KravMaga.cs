// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.MartialArts;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Goobstation.Shared.MartialArts.Components;
using Content.Goobstation.Shared.MartialArts.Events;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.IdentityManagement; // CorvaxGoob-Localization

namespace Content.Goobstation.Shared.MartialArts;

/// <summary>
/// This handles...
/// </summary>
public abstract partial class SharedMartialArtsSystem
{
    private void InitializeKravMaga()
    {
        SubscribeLocalEvent<KravMagaComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<KravMagaComponent, KravMagaActionEvent>(OnKravMagaAction);
        SubscribeLocalEvent<KravMagaComponent, MeleeHitEvent>(OnMeleeHitEvent);
        SubscribeLocalEvent<KravMagaComponent, ComponentShutdown>(OnKravMagaShutdown);
    }

    private void OnMeleeHitEvent(Entity<KravMagaComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count <= 0)
            return;

        foreach (var hitEntity in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hitEntity))
                continue;
            if (!TryComp<RequireProjectileTargetComponent>(hitEntity, out var isDowned))
                continue;

            DoKravMaga(ent, hitEntity, isDowned);
        }
    }

    private void DoKravMaga(Entity<KravMagaComponent> ent, EntityUid hitEntity, RequireProjectileTargetComponent reguireProjectileTargetComponent)
    {
        if (ent.Comp.SelectedMoveComp == null)
            return;
        var moveComp = ent.Comp.SelectedMoveComp;

        switch (ent.Comp.SelectedMove)
        {
            case KravMagaMoves.LegSweep:
                if(_netManager.IsClient)
                    return;

                if (_standingState.IsDown(hitEntity))
                    break;
                _stun.TryKnockdown(hitEntity, TimeSpan.FromSeconds(4), true); // okay buddy
                // _stamina.TakeStaminaDamage(hitEntity, moveComp.StaminaDamage, applyResistances: true);
                break;
            case KravMagaMoves.NeckChop:
                var comp = EnsureComp<KravMagaSilencedComponent>(hitEntity);
                comp.SilencedTime = _timing.CurTime + TimeSpan.FromSeconds(moveComp.EffectTime);
                break;
            case KravMagaMoves.LungPunch:
                _stamina.TakeStaminaDamage(hitEntity, moveComp.StaminaDamage);
                var blockedBreathingComponent = EnsureComp<KravMagaBlockedBreathingComponent>(hitEntity);
                blockedBreathingComponent.BlockedTime = _timing.CurTime + TimeSpan.FromSeconds(moveComp.EffectTime);
                break;
            case null:
                var damage = ent.Comp.BaseDamage;
                if (reguireProjectileTargetComponent.Active)
                    damage *= ent.Comp.DownedDamageModifier;

                DoDamage(ent.Owner, hitEntity, "Blunt", damage, out _);
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        ent.Comp.SelectedMove = null;
        ent.Comp.SelectedMoveComp = null;
    }

    private void OnKravMagaAction(Entity<KravMagaComponent> ent, ref KravMagaActionEvent args)
    {
        var actionEnt = args.Action.Owner;
        if (!TryComp<KravMagaActionComponent>(actionEnt, out var kravActionComp))
            return;

        args.Handled = true;

        _popupSystem.PopupClient(Loc.GetString("krav-maga-ready", /*CorvaxGoob-Localization-start*/("user", Identity.Entity(ent, EntityManager)), ("action", Loc.GetString("ent-Action" + kravActionComp.Name.Replace(" ", "")).ToLowerInvariant())/*kravActionComp.Name -> Loc.GetString("ent-Action" + kravActionComp.Name.Replace(" ", "")).ToLowerInvariant() *//*CorvaxGoob-Localization-end*/), ent, ent);
        ent.Comp.SelectedMove = kravActionComp.Configuration;
        ent.Comp.SelectedMoveComp = kravActionComp;
    }

    private void OnMapInit(Entity<KravMagaComponent> ent, ref MapInitEvent args)
    {
        // CorvaxGoob start
        if (TryComp<MartialArtsKnowledgeComponent>(ent, out var knowledge) && knowledge.MartialArtsForm == MartialArtsForms.CorporateJudo)
        {
            RestoreCorporateJudoDamage(ent, knowledge);

            if (_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var enumerator))
            {
                while (enumerator.MoveNext(out var slot))
                {
                    if (slot.ContainedEntity is { } item && HasComp<GrantCorporateJudoComponent>(item))
                    {
                        ent.Comp.SuppressedCorporateJudoBelt = item;
                        break;
                    }
                }
            }

            RemComp<MartialArtsKnowledgeComponent>(ent);
            RemComp<CanPerformComboComponent>(ent);
        }
        // CorvaxGoob end

        if (HasComp<MartialArtsKnowledgeComponent>(ent) || HasComp<ChangelingComponent>(ent))
            return;

        foreach (var actionId in ent.Comp.BaseKravMagaMoves)
        {
            var actions = _actions.AddAction(ent, actionId);
            if (actions != null)
                ent.Comp.KravMagaMoveEntities.Add(actions.Value);
        }
    }

    private void OnKravMagaShutdown(Entity<KravMagaComponent> ent, ref ComponentShutdown args)
    {
        foreach (var action in ent.Comp.KravMagaMoveEntities)
        {
            _actions.RemoveAction(action);
        }

        // CorvaxGoob start
        if (ent.Comp.SuppressedCorporateJudoBelt is not { } belt)
            return;

        ent.Comp.SuppressedCorporateJudoBelt = null;

        if (!_netManager.IsServer || TerminatingOrDeleted(ent))
            return;

        if (HasComp<ChangelingComponent>(ent) || HasComp<CanPerformComboComponent>(ent) || HasComp<MartialArtsKnowledgeComponent>(ent))
            return;

        if (!TryComp<GrantCorporateJudoComponent>(belt, out var grantComp))
            return;

        if (_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var slotEnumerator))
        {
            while (slotEnumerator.MoveNext(out var slot))
            {
                if (slot.ContainedEntity == belt)
                {
                    GrantMartialArt(grantComp, ent);
                    break;
                }
            }
        }
        // CorvaxGoob end
    }
}