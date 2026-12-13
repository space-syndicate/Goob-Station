using Content.Shared._CorvaxGoob.NewPlayer;
using Content.Shared.Examine;
using Content.Shared.StatusIcon.Components;
using Robust.Client.Player;

namespace Content.Client._CorvaxGoob.NewPlayer;

/// <summary>
/// Used to visualize <see cref="NewPlayerIconComponent"/> status icons, if enabled on the server.
/// </summary>
public sealed partial class NewPlayerSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    [SubscribeLocalEvent]
    private void GetNewPlayerIcon(Entity<NewPlayerIconComponent> ent, ref GetStatusIconsEvent args)
    {
        if (_player.LocalEntity == ent)
            return;

        if (!ProtoMan.Resolve(ent.Comp.StatusIcon, out var iconPrototype))
            return;

        args.StatusIcons.Add(iconPrototype);
    }
}
