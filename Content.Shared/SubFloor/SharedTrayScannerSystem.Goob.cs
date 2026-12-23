using Content.Shared._Funkystation.Clothing.Components; // CorvaxGoob
using Content.Shared.Actions;
using Content.Shared.Actions.Components; // CorvaxGoob
using Robust.Shared.Audio.Systems;
using Content.Shared.Eye.Blinding.Components; // CorvaxGoob
using Content.Shared.SubFloor;

namespace Content.Shared.SubFloor;

public abstract partial class SharedTrayScannerSystem
{
    [Dependency] private SharedAudioSystem _goobAudio = default!;

    private void GoobInitialize()
    {
        // CorvaxGoob-Start
        SubscribeLocalEvent<TrayScannerToggleComponent, GetItemActionsEvent>(OnToggleGetActions);
        SubscribeLocalEvent<TrayScannerToggleComponent, ToggleTrayScannerEvent>(OnToggleAction);
        SubscribeLocalEvent<TrayScannerToggleComponent, MapInitEvent>(OnMapInit);
        // CorvaxGoob-End
    }

    // CorvaxGoob-Start
    private void OnMapInit(Entity<TrayScannerToggleComponent> ent, ref MapInitEvent args)
    {
        SetMode(ent, ent.Comp.CurrentMode);
    }

    private void OnToggleGetActions(Entity<TrayScannerToggleComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags is not { } slot || (slot & ent.Comp.RequiredSlot) == 0)
            return;

        var actionProto = ent.Comp.CurrentMode == TrayScannerMode.TrayScanner 
            ? ent.Comp.ScannerAction 
            : ent.Comp.WeldingAction;
            
        args.AddAction(actionProto, ent.Comp.ActionEntity);
    }

    private void OnToggleAction(Entity<TrayScannerToggleComponent> ent, ref ToggleTrayScannerEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        var nextMode = ent.Comp.CurrentMode == TrayScannerMode.TrayScanner 
            ? TrayScannerMode.EyeProtection 
            : TrayScannerMode.TrayScanner;

        SetMode(ent, nextMode);
        
        _goobAudio.PlayPredicted(nextMode == TrayScannerMode.TrayScanner ? ent.Comp.SoundOn : ent.Comp.SoundOff, ent, args.Performer);
    }

    private void SetMode(Entity<TrayScannerToggleComponent> ent, TrayScannerMode mode)
    {
        ent.Comp.CurrentMode = mode;
        Dirty(ent.Owner, ent.Comp);

        if (TryComp<TrayScannerComponent>(ent, out var scanner))
        {
            SetScannerEnabled(ent, mode == TrayScannerMode.TrayScanner, scanner);
        }

        if (mode == TrayScannerMode.EyeProtection)
        {
            EnsureComp<EyeProtectionComponent>(ent); 
        }
        else
        {
            RemComp<EyeProtectionComponent>(ent);
        }

        if (ent.Comp.ActionEntity is { } actionUid && TryComp<ActionComponent>(actionUid, out var action))
        {
            var newActionProto = mode == TrayScannerMode.TrayScanner 
                ? ent.Comp.ScannerAction 
                : ent.Comp.WeldingAction;

            if (action.Prototype != newActionProto)
            {
                action.Prototype = newActionProto;
                Dirty(actionUid, action);
            }
        }
    }
    // CorvaxGoob-End
}