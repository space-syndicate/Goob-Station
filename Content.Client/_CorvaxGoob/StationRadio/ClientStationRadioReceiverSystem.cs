using Content.Goobstation.Shared.StationRadio.Components;
using Content.Shared._CorvaxGoob.CCCVars;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;

namespace Content.Client._CorvaxGoob.Audio;

public sealed partial class ClientStationRadioReceiverSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configManager = default!;

    private readonly HashSet<EntityUid> _audio = new();
    private float _volume;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_configManager, CCCVars.EntityMusicVolume, MusicCVarChanged, true);

        _volume = _configManager.GetCVar(CCCVars.EntityMusicVolume);
    }

    [SubscribeLocalEvent]
    private void OnRadioAfterState(Entity<StationRadioReceiverComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.SoundEntity != null)
        {
            AddAudio(ent.Comp.SoundEntity.Value, _volume);
        }
    }

    [SubscribeLocalEvent]
    private void OnRadioStartup(Entity<StationRadioReceiverComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.SoundEntity != null)
        {
            AddAudio(ent.Comp.SoundEntity.Value, _volume);
        }
    }

    [SubscribeNetworkEvent]
    private void OnRadioStartPlaying(RadioStartPlaying args)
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
}
