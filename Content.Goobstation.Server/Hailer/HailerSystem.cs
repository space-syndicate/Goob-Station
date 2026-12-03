// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Hailer;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared._CorvaxGoob.TTS;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Chat;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using NetCord;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Linq;

namespace Content.Goobstation.Server.Hailer;

public sealed partial class HailerSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actionsSystem = default!;
    // CorvaxGoob-HailerRework-Start
    //[Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EmagSystem _emag = default!;
    // CorvaxGoob-HailerRework-End
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActionsComponent, HailerActionEvent>(OnHail);
        SubscribeLocalEvent<HailerComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<HailerComponent, GotUnequippedEvent>(OnGotUnequipped);

        // CorvaxGoob-HailerRework-Start
        SubscribeLocalEvent<HailerComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerb);
        SubscribeLocalEvent<HailerComponent, GotEmaggedEvent>(OnHailerEmagged);
        SubscribeLocalEvent<HailerComponent, InventoryRelayedEvent<TransformSpeakerVoiceEvent>>(OnSpeakerVoiceTransform);
        // CorvaxGoob-HailerRework-End
    }
    private void OnGotEquipped(EntityUid uid, HailerComponent component, GotEquippedEvent args)
    {
        if (args.SlotFlags == SlotFlags.MASK)
        {
            _actionsSystem.AddAction(args.Equipee, ref component.HailActionEntity, component.HailerAction, args.Equipee);
        }
    }
    private void OnGotUnequipped(EntityUid uid, HailerComponent component, GotUnequippedEvent args)
    {
        if (args.SlotFlags == SlotFlags.MASK)
        {
            _actionsSystem.RemoveAction(args.Equipee, component.HailActionEntity);
        }
    }

    // CorvaxGoob-HailerRework
/*    string[] _sounds = [
        "/Audio/_Goobstation/Hailer/asshole.ogg",
        "/Audio/_Goobstation/Hailer/bash.ogg",
        "/Audio/_Goobstation/Hailer/bobby.ogg",
        "/Audio/_Goobstation/Hailer/compliance.ogg",
        "/Audio/_Goobstation/Hailer/dontmove.ogg",
        "/Audio/_Goobstation/Hailer/dredd.ogg",
        "/Audio/_Goobstation/Hailer/floor.ogg",
        "/Audio/_Goobstation/Hailer/freeze.ogg",
        "/Audio/_Goobstation/Hailer/halt.ogg",
    ];*/
    Dictionary<EntityUid, TimeSpan> _delays = new Dictionary<EntityUid, TimeSpan>();
    TimeSpan _fixed_delay = TimeSpan.FromSeconds(2);
    private void OnHail(EntityUid uid, ActionsComponent component, ref HailerActionEvent args)
    {
        if (args.Handled)
            return;
        // No hail spam check.
        if (_delays.ContainsKey(uid))
        {
            if (_timing.CurTime < _delays[uid])
            {
                return;
            }
        }

        // CorvaxGoob-HailerRework-Start
        _delays[uid] = _timing.CurTime.Add(_fixed_delay);

        var inv = EntityManager.System<InventorySystem>();

        if (!inv.TryGetSlotEntity(uid, "mask", out var maskUid) || !TryComp<HailerComponent>(maskUid, out var hailer))
            return;

        int i = 1;
        string? protoId = null;
        foreach (var mode in hailer.AvailableModes)
        {
            if (i == hailer.SelectedId)
            {
                protoId = mode.Key;
                break;
            }
            i++;
        }


        if (protoId is null || !hailer.AvailableModes.TryGetValue(protoId, out var selectedModeDataset))
            return;

        if (!_proto.Resolve(selectedModeDataset, out var messages))
            return;

        _chat.TrySendInGameICMessage(uid, Loc.GetString(_random.Pick(messages.Values)), InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit, checkRadioPrefix: false);
        /*
                int rInt = (int) _random.NextDouble(0, _sounds.Length);
                _audio.PlayPvs(_sounds[rInt], uid);
                _chat.TrySendInGameICMessage(uid, Loc.GetString("hail-" + rInt), InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit, nameOverride: Name(uid) + "(SecMask)", checkRadioPrefix: false);*/
        // CorvaxGoob-HailerRework-End
    }

    // CorvaxGoob-HailerRework-Stat
    private void OnSpeakerVoiceTransform(Entity<HailerComponent> entity, ref InventoryRelayedEvent<TransformSpeakerVoiceEvent> ev)
    {
        if (!HasComp<EmaggedComponent>(entity))
            return;

        if (entity.Comp.EmaggedTTS is null)
            return;

        ev.Args.VoiceId = entity.Comp.EmaggedTTS;
    }

    private void OnHailerEmagged(Entity<HailerComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        if (_emag.CheckFlag(ent, EmagType.Interaction))
            return;

        if (ent.Comp.EmagedModes is null)
            return;

        foreach (var emagMode in ent.Comp.EmagedModes.Keys)
        {
            if (ent.Comp.AvailableModes.ContainsKey(emagMode))
                continue;

            ent.Comp.AvailableModes.Add(emagMode, ent.Comp.EmagedModes[emagMode]);
        }

        args.Handled = true;
    }

    private void OnGetVerb(Entity<HailerComponent> entity, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || !args.CanComplexInteract)
            return;

        var user = args.User;
        AlternativeVerb verb = new()
        {
            Text = Loc.GetString("hailer-select-mode"),
            Priority = 30,
            Act = () =>
            {
                entity.Comp.SelectedId++;

                if (entity.Comp.SelectedId > entity.Comp.AvailableModes.Count)
                    entity.Comp.SelectedId = 1;

                int i = 1;
                foreach (var mode in entity.Comp.AvailableModes)
                {
                    if (i == entity.Comp.SelectedId)
                    {
                        _popup.PopupEntity(Loc.GetString("hailer-mode-changed", ("mode", Loc.GetString($"hail-mode-{mode.Key}-name"))), user, user);
                        return;
                    }
                    i++;
                }
            }
        };
        args.Verbs.Add(verb);
    }
    // CorvaxGoob-HailerRework-End
}
