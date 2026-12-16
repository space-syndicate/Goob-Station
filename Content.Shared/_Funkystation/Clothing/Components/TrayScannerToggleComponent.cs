using Content.Shared.Actions;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Funkystation.Clothing.Components;

// CorvaxGoob-Start
public enum TrayScannerMode : byte
{
    TrayScanner,
    EyeProtection
}
// CorvaxGoob-End

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)] // CorvaxGoob
public sealed partial class TrayScannerToggleComponent : Component
{
    // CorvaxGoob-Start
    [DataField]
    public EntProtoId ScannerAction = "ActionToggleTrayScanner";

    [DataField]
    public EntProtoId WeldingAction = "ActionToggleWelding";
    // CorvaxGoob-End

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    [DataField]
    public SlotFlags RequiredSlot = SlotFlags.EYES;

    [DataField]
    public SoundSpecifier? SoundOn;

    [DataField]
    public SoundSpecifier? SoundOff;

    // CorvaxGoob-Start
    [DataField, AutoNetworkedField]
    public TrayScannerMode CurrentMode = TrayScannerMode.EyeProtection; 
    // CorvaxGoob-End
}

public sealed partial class ToggleTrayScannerEvent : InstantActionEvent;