using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.StationRecords.Systems;
using Content.Shared.Database;
using Content.Shared.DetailExaminable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Pinpointer;
using Content.Shared.Roles;
using Content.Shared.Station;
using Content.Shared.StationRecords;
using Robust.Shared.Player;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private StationRecordsSystem _records = default!;

    private readonly int MaxDeeds = 6;
    private readonly int MaxPlaces = 30;
    private readonly int MaxFlavorLength = 150;

    // admin logs save the username of entities controlled by users :durr:
    private static readonly Regex LogBrackets = new(@"\s*\([^()]*\)", RegexOptions.Compiled);

    private IEnumerable<EntityUid> KnownPeople(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        var people = Nearby(body).ToList();
        if (mind.Friend is { } owner && Exists(owner) && !people.Contains(owner))
            people.Add(owner);

        return people;
    }

    /// <summary>
    /// The newest notable things the people around did this round, from the admin logs.
    /// </summary>
    private async Task<List<string>> RecentDeeds(List<EntityUid> people)
    {
        var players = people
            .Select(uid => CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId.UserId)
            .OfType<Guid>()
            .ToArray();

        if (players.Length == 0)
            return new List<string>();

        var logs = await _adminLogs.CurrentRoundLogs(new LogFilter
        {
            AnyPlayers = players,
            Impacts = [LogImpact.Medium, LogImpact.High, LogImpact.Extreme],
            Limit = MaxDeeds,
        });

        return logs.Select(log => LogBrackets.Replace(log.Message, string.Empty)).ToList();
    }

    private void DescribeKnowledge(Entity<VerityComponent> body, VerityMindComponent mind, List<string> deeds, StringBuilder context)
    {
        var known = new List<string>();
        foreach (var person in KnownPeople(body, mind))
        {
            if (KnownAbout(body, person) is { } about)
                known.Add(about);
        }

        if (known.Count > 0)
        {
            context.AppendLine();
            context.AppendLine(Loc.GetString("verity-context-known"));
            foreach (var line in known)
                context.AppendLine($"- {line}");
        }

        if (deeds.Count > 0)
        {
            context.AppendLine();
            context.AppendLine(Loc.GetString("verity-context-deeds"));
            foreach (var line in deeds)
                context.AppendLine($"- {line}");
        }

        if (mind.Friend is { } owner && Exists(owner))
        {
            var held = _hands.EnumerateHeld(owner).Select(item => Name(item)).ToList();
            if (held.Count > 0)
                context.AppendLine(Loc.GetString("verity-context-owner-holding", ("items", string.Join(", ", held))));
        }

        var places = StationPlaces(body);
        if (places.Count > 0)
            context.AppendLine(Loc.GetString("verity-context-places", ("places", string.Join(", ", places))));
    }

    private string? KnownAbout(EntityUid body, EntityUid person)
    {
        var facts = new List<string>();

        var name = Identity.Name(person, EntityManager);
        if (_station.GetOwningStation(body) is { } station)
        {
            foreach (var (_, record) in _records.GetRecordsOfType<GeneralStationRecord>(station))
            {
                if (record.Name != name)
                    continue;

                facts.Add(Loc.GetString("verity-known-record",
                    ("age", record.Age), ("species", record.Species), ("job", record.JobTitle)));
                break;
            }
        }

        if (TryComp<DetailExaminableComponent>(person, out var detail) && detail.Content.Length > 0)
        {
            var flavor = detail.Content.Length > MaxFlavorLength ? detail.Content[..MaxFlavorLength] + "..." : detail.Content;
            facts.Add(Loc.GetString("verity-known-flavor", ("text", flavor)));
        }

        if (_mind.TryGetMind(person, out var personMind, out _))
        {
            var secrets = _roles.MindGetAllRoleInfo(personMind)
                .Where(role => role.Antagonist)
                .Select(role => Loc.GetString(role.Name))
                .ToList();

            if (secrets.Count > 0)
                facts.Add(Loc.GetString("verity-known-secret", ("roles", string.Join(", ", secrets))));
        }

        return facts.Count == 0 ? null : $"{name}: {string.Join("; ", facts)}";
    }

    private List<string> StationPlaces(EntityUid body)
    {
        var grid = Transform(body).GridUid;
        var places = new List<string>();
        var query = EntityQueryEnumerator<NavMapBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var beacon, out var xform) && places.Count < MaxPlaces)
        {
            if (beacon.Enabled && xform.GridUid == grid && beacon.Text is { } text)
                places.Add(Robust.Shared.Utility.FormattedMessage.RemoveMarkupPermissive(text));
        }

        return places;
    }
}
