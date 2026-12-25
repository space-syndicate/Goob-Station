// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._CorvaxGoob.Contractor.Components;
using Content.Server.MassMedia.Systems;
using JetBrains.Annotations;
using Robust.Shared.Utility;

namespace Content.Server._CorvaxGoob.Contractor.Systems;

/// <summary>
/// Publishes news about the kidnappings after the targets are returned to the station.
/// </summary>
public sealed partial class ContractorNewsSystem : EntitySystem
{
    [Dependency] private ContractorHubSystem _hub = default!;
    [Dependency] private NewsSystem _news = default!;

    private static readonly LocId Author = "contractor-news-author";
    private static readonly LocId KidnappingTitle = "contractor-news-kidnapping-title";
    private static readonly LocId KidnappingContent = "contractor-news-kidnapping-content";
    private static readonly LocId ResignationTitle = "contractor-news-resignation-title";
    private static readonly LocId ResignationContent = "contractor-news-resignation-content";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContractorNewsComponent, ContractorPrisonerReturnedEvent>(OnPrisonerReturned);
    }

    /// <summary>
    /// Prepares a story that is published when the target leaves the jail.
    /// </summary>
    /// <param name="jail">The jail that holds the target.</param>
    /// <param name="hub">The hub with the contract.</param>
    /// <param name="station">Station whose crew reads the news.</param>
    /// <param name="contract">The completed contract.</param>
    [PublicAPI]
    public void PrepareStory(EntityUid jail, EntityUid hub, EntityUid? station, ContractorContract contract)
    {
        // The contract can be gone by the time of the return, so everything is copied.
        var news = EnsureComp<ContractorNewsComponent>(jail);
        news.Station = station;
        news.Hub = hub;
        news.Initials = GetInitials(contract.TargetName);
        news.Job = contract.TargetJob;
        news.Reason = contract.Reason;
    }

    /// <summary>
    /// Shortens a name to its initials, for example "Urist McHands" to "U. M.".
    /// </summary>
    [PublicAPI]
    public static string GetInitials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(' ', words.Select(word => $"{word.EnumerateRunes().First()}."));
    }

    private void OnPrisonerReturned(Entity<ContractorNewsComponent> ent, ref ContractorPrisonerReturnedEvent args)
    {
        ent.Comp.Published = true;
        if (ent.Comp.Station is not { } station || TerminatingOrDeleted(station))
            return;

        // Articles support markup, but names must not.
        var stationName = FormattedMessage.EscapeText(Name(station));
        var reason = ent.Comp.Reason is { } reasonId ? Loc.GetString(reasonId) : string.Empty;

        Publish(station,
            KidnappingTitle,
            Loc.GetString(KidnappingContent,
                ("station", stationName),
                ("job", FormattedMessage.EscapeText(ent.Comp.Job)),
                ("initials", FormattedMessage.EscapeText(ent.Comp.Initials)),
                ("reason", FormattedMessage.EscapeText(reason))));

        if (ent.Comp.Hub is not { } hub || TerminatingOrDeleted(hub) || !_hub.HasCompletedAllContracts(hub) || HasPendingStories(hub))
            return;

        var stationNews = EnsureComp<ContractorStationNewsComponent>(station);
        if (stationNews.ResignationPublished)
            return;

        stationNews.ResignationPublished = true;
        Publish(station, ResignationTitle, Loc.GetString(ResignationContent, ("station", stationName)));
    }

    /// <summary>
    /// Whether some targets of the hub are still in jail.
    /// </summary>
    private bool HasPendingStories(EntityUid hub)
    {
        var query = EntityQueryEnumerator<ContractorNewsComponent>();
        while (query.MoveNext(out var news))
        {
            if (news.Hub == hub && !news.Published)
                return true;
        }

        return false;
    }

    private void Publish(EntityUid station, LocId title, string content)
    {
        // Does nothing on stations without a news network.
        _news.TryAddNews(station, Loc.GetString(title), content, out _, Loc.GetString(Author));
    }
}
