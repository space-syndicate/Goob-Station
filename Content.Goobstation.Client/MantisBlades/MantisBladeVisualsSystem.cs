using Content.Goobstation.Shared.MantisBlades;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems; // CorvaxGoob
using Content.Shared.Emp; // CorvaxGoob
using Robust.Client.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client.MantisBlades;

public sealed partial class MantisBladeVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBodySystem _body = default!; // CorvaxGoob

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MantisBladeUserComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MantisBladeUserComponent, ComponentRemove>(OnRemove);
        SubscribeLocalEvent<MantisBladeUserComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    private void OnStartup(Entity<MantisBladeUserComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        foreach (var key in new[] { BladeLayerKey.Left, BladeLayerKey.Right })
        {
            if (_sprite.LayerMapTryGet((ent, sprite), key, out _, false))
                continue;

            var layer = _sprite.AddLayer((ent, sprite), new SpriteSpecifier.Rsi(ent.Comp.Rsi, "inhand-left"));
            _sprite.LayerMapSet((ent, sprite), key, layer);
        }

        UpdateLayers(ent, sprite);
    }

    private void OnRemove(Entity<MantisBladeUserComponent> ent, ref ComponentRemove args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.RemoveLayer((ent, sprite), BladeLayerKey.Left);
        _sprite.RemoveLayer((ent, sprite), BladeLayerKey.Right);
    }

    private void OnHandleState(Entity<MantisBladeUserComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            UpdateLayers(ent, sprite);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<MantisBladeUserComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var user, out var sprite))
        {
            if (!user.IsExtended) // CorvaxGoob-edit
                continue;

            // CorvaxGoob start
            var needsAnimUpdate = user.AnimationPlayed != IsAnimationPlayed(user);
            var needsPvsRetry = user.Blades.Count > 0 && !HasAnyVisibleBladeLayer((uid, sprite));

            if (needsAnimUpdate || needsPvsRetry)
            // CorvaxGoob end
                UpdateLayers((uid, user), sprite);
        }
        }

    // CorvaxGoob start
    private bool HasAnyVisibleBladeLayer(Entity<SpriteComponent?> ent)
    {
        foreach (var key in new[] { BladeLayerKey.Left, BladeLayerKey.Right })
        {
            if (_sprite.LayerMapTryGet(ent, key, out var layer, false) && _sprite.TryGetLayer(ent, layer, out var layerData, false) && layerData.Visible) return true;
        }
        return false;
    }
    // CorvaxGoob end

    private bool IsAnimationPlayed(MantisBladeUserComponent user)
        => _timing.CurTime >= user.ExtendedAt + user.AnimationTime;

    private void UpdateLayers(Entity<MantisBladeUserComponent> ent, SpriteComponent sprite)
    {
        var left = false;
        var right = false;

        if (ent.Comp.IsExtended)
            // CorvaxGoob start
            foreach (var arm in _body.GetBodyChildrenOfType(ent.Owner, BodyPartType.Arm))
            {
                if (!HasComp<MantisBladeArmComponent>(arm.Id) || HasComp<EmpDisabledComponent>(arm.Id))
                    continue;

                if (arm.Component.Symmetry == BodyPartSymmetry.Left)
                    left = true;
                else
                    right = true;
            }
            // CorvaxGoob end

        ent.Comp.AnimationPlayed = IsAnimationPlayed(ent.Comp);
        var prefix = ent.Comp.AnimationPlayed ? "inhand" : "popout-inhand";

        SetLayer(BladeLayerKey.Left, $"{prefix}-left", left);
        SetLayer(BladeLayerKey.Right, $"{prefix}-right", right);
        return;

        void SetLayer(BladeLayerKey key, string state, bool visible)
        {
            if (!_sprite.LayerMapTryGet((ent, sprite), key, out var layer, false))
                return;

            _sprite.LayerSetRsiState((ent, sprite), layer, state);
            _sprite.LayerSetVisible((ent, sprite), layer, visible);
        }
    }
}
