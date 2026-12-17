using Content.Shared.StatusIcon;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._CorvaxGoob.NewPlayer;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NewPlayerIconComponent : Component
{
    /// <summary>
    /// The status icon corresponding to the new player icon.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SecurityIconPrototype> StatusIcon { get; set; } = "NewPlayerIcon";
}
