using Robust.Shared.GameStates;
namespace Content.Server.Heretic.Components;

/// <summary>
/// Whether this entity has orbiting blades
/// </summary>
// CorvaxGoob - heretic rebalance start
[RegisterComponent, AutoGenerateComponentState]
public sealed partial class ProtectiveBladesComponent : Component
{
    [DataField]
    public float ProjectileSpeed = 7f;
}
// CorvaxGoob - heretic rebalance end
