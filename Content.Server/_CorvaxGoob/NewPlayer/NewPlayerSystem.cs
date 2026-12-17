using Content.Server._CorvaxGoob.Ghost;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._CorvaxGoob.CCCVars;
using Content.Shared._CorvaxGoob.NewPlayer;
using Content.Shared.CCVar;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Player;


namespace Content.Server._CorvaxGoob.NewPlayer;

public sealed partial class NewPlayerSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private PlayTimeTrackingManager _playtimeManager = default!;

    private TimeSpan _newPlayerTimeTotal;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCCVars.NewPlayerTimeTotalMinutes, v => _newPlayerTimeTotal = TimeSpan.FromMinutes(v), true);
    }

    [SubscribeLocalEvent]
    private void Examined(Entity<NewPlayerIconComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner == ent.Owner)
            return;

        args.PushMarkup(Loc.GetString("new-player-examine-message"));
    }

    [SubscribeLocalEvent]
    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        // Give the players who should have it
        try
        {
            var totalTime = _playtimeManager.GetOverallPlaytime(ev.Player);

            if (totalTime < _newPlayerTimeTotal)
                EnsureComp<NewPlayerIconComponent>(ev.Mob);
        }
        catch (Exception e)
        {
            Log.Error($"Error getting new player playtime:\n{e}");
        }
    }
}
