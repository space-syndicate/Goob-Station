// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._CorvaxGoob.CCCVars; //Corvax-Goob-Client-Music
using Content.Shared.Audio.Jukebox;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Audio.Components; //Corvax-Goob-Client-Music
using Robust.Shared.Configuration; //Corvax-Goob-Client-Music
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.Audio.Jukebox;


public sealed class JukeboxSystem : SharedJukeboxSystem
{
    [Dependency] private readonly IPrototypeManager _protoManager = default!;
    [Dependency] private readonly AnimationPlayerSystem _animationPlayer = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _uiSystem = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<JukeboxComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<JukeboxComponent, AnimationCompletedEvent>(OnAnimationCompleted);
        SubscribeLocalEvent<JukeboxComponent, AfterAutoHandleStateEvent>(OnJukeboxAfterState);

        _protoManager.PrototypesReloaded += OnProtoReload;

        //Corvax-Goob-Entity-Music-Start
        AudioInitialize();
        //Corvax-Goob-Entity-Music-end
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _protoManager.PrototypesReloaded -= OnProtoReload;
    }

    private void OnProtoReload(PrototypesReloadedEventArgs obj)
    {
        if (!obj.WasModified<JukeboxPrototype>())
            return;

        var query = AllEntityQuery<JukeboxComponent, UserInterfaceComponent>();

        while (query.MoveNext(out var uid, out _, out var ui))
        {
            if (!_uiSystem.TryGetOpenUi<JukeboxBoundUserInterface>((uid, ui), JukeboxUiKey.Key, out var bui))
                continue;

            bui.PopulateMusic();
        }
    }

    private void OnJukeboxAfterState(Entity<JukeboxComponent> ent, ref AfterAutoHandleStateEvent args)
    {

        //Corvax-Goob-Entity-Music-Start
        if (ent.Comp.AudioStream != null)
            AddAudio(ent.Comp.AudioStream.Value, _volume);
        //Corvax-Goob-Entity-Music-end

        if (!_uiSystem.TryGetOpenUi<JukeboxBoundUserInterface>(ent.Owner, JukeboxUiKey.Key, out var bui))
            return;

        bui.Reload();
    }

    private void OnAnimationCompleted(EntityUid uid, JukeboxComponent component, AnimationCompletedEvent args)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (!TryComp<AppearanceComponent>(uid, out var appearance) ||
            !_appearanceSystem.TryGetData<JukeboxVisualState>(uid, JukeboxVisuals.VisualState, out var visualState, appearance))
        {
            visualState = JukeboxVisualState.On;
        }

        UpdateAppearance((uid, sprite), visualState, component);
    }

    private void OnAppearanceChange(EntityUid uid, JukeboxComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (!args.AppearanceData.TryGetValue(JukeboxVisuals.VisualState, out var visualStateObject) ||
            visualStateObject is not JukeboxVisualState visualState)
        {
            visualState = JukeboxVisualState.On;
        }

        UpdateAppearance((uid, args.Sprite), visualState, component);
    }

    private void UpdateAppearance(Entity<SpriteComponent> entity, JukeboxVisualState visualState, JukeboxComponent component)
    {
        SetLayerState(JukeboxVisualLayers.Base, component.OffState, entity);

        switch (visualState)
        {
            case JukeboxVisualState.On:
                SetLayerState(JukeboxVisualLayers.Base, component.OnState, entity);
                break;

            case JukeboxVisualState.Off:
                SetLayerState(JukeboxVisualLayers.Base, component.OffState, entity);
                break;

            case JukeboxVisualState.Select:
                PlayAnimation(entity.Owner, JukeboxVisualLayers.Base, component.SelectState, 1.0f, entity);
                break;
        }
    }

    private void PlayAnimation(EntityUid uid, JukeboxVisualLayers layer, string? state, float animationTime, SpriteComponent sprite)
    {
        if (string.IsNullOrEmpty(state))
            return;

        if (!_animationPlayer.HasRunningAnimation(uid, state))
        {
            var animation = GetAnimation(layer, state, animationTime);
            _sprite.LayerSetVisible((uid, sprite), layer, true);
            _animationPlayer.Play(uid, animation, state);
        }
    }

    private static Animation GetAnimation(JukeboxVisualLayers layer, string state, float animationTime)
    {
        return new Animation
        {
            Length = TimeSpan.FromSeconds(animationTime),
            AnimationTracks =
                {
                    new AnimationTrackSpriteFlick
                    {
                        LayerKey = layer,
                        KeyFrames =
                        {
                            new AnimationTrackSpriteFlick.KeyFrame(state, 0f)
                        }
                    }
                }
        };
    }

    private void SetLayerState(JukeboxVisualLayers layer, string? state, Entity<SpriteComponent> sprite)
    {
        if (string.IsNullOrEmpty(state))
            return;

        _sprite.LayerSetVisible(sprite.AsNullable(), layer, true);
        _sprite.LayerSetAutoAnimated(sprite.AsNullable(), layer, true);
        _sprite.LayerSetRsiState(sprite.AsNullable(), layer, state);
    }

    #region Corvax-Goob
    [Dependency] private IConfigurationManager _configManager = default!;

    private readonly HashSet<EntityUid> _audio = new();

    private float _volume;

    private void AudioInitialize()
    {
        Subs.CVar(_configManager, CCCVars.EntityMusicVolume, MusicCVarChanged, true);

        _volume = _configManager.GetCVar(CCCVars.EntityMusicVolume);

        SubscribeLocalEvent<JukeboxComponent, ComponentStartup>(OnJukeboxStartup);
        SubscribeNetworkEvent<JukeboxStartPlaying>(OnJukeboxStartPlaying);
    }

    private void OnJukeboxStartup(Entity<JukeboxComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.AudioStream != null)
        {
            AddAudio(ent.Comp.AudioStream.Value, _volume);
        }
    }

    private void OnJukeboxStartPlaying(JukeboxStartPlaying args)
    {
        var ent = GetEntity(args.AudioSource);

        AddAudio(ent, _volume);
    }

    private void MusicCVarChanged(float volume)
    {
        _volume = volume;
        foreach (var item in _audio)
        {
            if (TerminatingOrDeleted(item))
            {
                _audio.Remove(item);
                continue;
            }

            ChangeGain(item, volume);
        }
    }

    private void AddAudio(EntityUid ent, float volume)
    {
        _audio.Add(ent);

        ChangeGain(ent, _volume);
    }

    private void ChangeGain(EntityUid entity, float volume)
    {

        if (!TryComp<AudioComponent>(entity, out var audioComp))
            return;

        audioComp.ClientGain = _volume;
    }

    #endregion
}
