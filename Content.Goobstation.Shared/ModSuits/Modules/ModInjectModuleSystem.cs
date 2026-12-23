using Content.Goobstation.Shared.ModSuits.Components;
using Content.Goobstation.Shared.ModSuits.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared.ModSuits.Modules;

public sealed partial class ModInjectModuleSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<EntityUid> _autoInjectedThisTick = new();
    private GameTick _autoInjectTick;
    private bool _autoInjecting;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (_net.IsClient || args.NewMobState != MobState.Critical || args.OldMobState == MobState.Critical)
            return;

        if (_autoInjectTick != _timing.CurTick)
        {
            _autoInjectTick = _timing.CurTick;
            _autoInjectedThisTick.Clear();
        }

        if (_autoInjectedThisTick.Contains(args.Target))
            return;

        if (!_inventory.TryGetContainerSlotEnumerator(args.Target, out var enumerator))
            return;

        while (enumerator.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } item
                || !TryComp<ModSuitComponent>(item, out var suit)
                || suit.Wearer != args.Target)
                continue;

            foreach (var module in suit.ModulesContainer.ContainedEntities)
            {
                if (TryComp<ModInjectModuleComponent>(module, out var injectComp) && injectComp.AutoInjectOnCrit)
                {
                    _autoInjectedThisTick.Add(args.Target);
                    _autoInjecting = true;
                    try
                    {
                        _modSuit.TryUseModule(module, args.Target);
                    }
                    finally
                    {
                        _autoInjecting = false;
                    }
                    return;
                }
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnUsed(Entity<ModInjectModuleComponent> ent, ref ModModuleUsedEvent args)
    {
        if (_mobState.IsDead(args.User))
            return;

        if (ent.Comp.Solution.Volume > 0
            && !_bloodstream.TryAddToBloodstream(args.User, ent.Comp.Solution.Clone()))
            return;

        args.Handled = true;

        if (_autoInjecting)
            _audio.PlayPvs(ent.Comp.Sound, args.User);
        else
            _audio.PlayPredicted(ent.Comp.Sound, args.User, args.User);

        if (_net.IsClient)
            return;

        if (ent.Comp.ClearStuns)
        {
            _stun.TryUnstun(args.User);
            _stun.TryStanding(args.User);
        }
    }
}