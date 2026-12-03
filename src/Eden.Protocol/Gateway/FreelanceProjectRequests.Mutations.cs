using System.Globalization;
using System.Net;
using Eden.Gameplay.Corporations;
using Eden.Protocol.Gateway.Freelance;
using Eden.Protocol.Gateway.Freelance.Contributionmethod;
using Eden.Protocol.Gateway.Freelance.ContributionmethodDefinition;
using Google.Protobuf;
using DeliveryApi = Eden.Protocol.Gateway.Freelance.ContributionmethodItemdeliveryApi;
using DeliveryTypes = Eden.Protocol.Gateway.Freelance.ContributionmethodItemdelivery;

namespace Eden.Protocol.Gateway;

internal static partial class FreelanceProjectRequests
{
    private static GatewayReply Create(CreateRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        try
        {
            var configuration = request.Configuration ?? throw new InvalidDataException("Choose a contribution method.");
            if (!FreelanceProjectDefinitions.Version().Equals(configuration.Version))
            {
                return new(HttpStatusCode.Conflict, new CreateResponse { OutdatedContributionMethods = new() });
            }

            var (kind, method) = FreelanceProjectDefinitions.Find(configuration.ContributionMethod?.Name ?? "");
            var (filters, coverImplants, requireCapsuleer) = Filters(configuration, method);
            var modifiers = request.ContributionModifiers;
            decimal multiplier =
                modifiers?.ContributionMultiplierCase == ContributionModifiers.ContributionMultiplierOneofCase.ScalarMultiplier
                    ? (decimal)modifiers.ScalarMultiplier
                    : 1;
            ulong? perParticipant =
                modifiers?.MaxContributionsPerParticipantCase
                == ContributionModifiers.MaxContributionsPerParticipantOneofCase.ContributionsPerParticipantLimit
                    ? modifiers.ContributionsPerParticipantLimit
                    : null;
            ulong? perContribution =
                modifiers?.MaxProgressPerContributionCase
                == ContributionModifiers.MaxProgressPerContributionOneofCase.ProgressPerContributionLimit
                    ? modifiers.ProgressPerContributionLimit
                    : null;
            if (
                (!method.ContributionMultiplierAllowed && multiplier != 1)
                || (!method.MaxContributionsPerParticipantAllowed && perParticipant is not null)
                || (!method.MaxProgressPerContributionAllowed && perContribution is not null)
            )
            {
                throw new InvalidDataException("This freelance job does not permit the requested contribution modifiers.");
            }
            var restrictions = request.ParticipationRestrictions;
            var age = restrictions?.AgeRestriction;
            var expected = request.ExpectedCost ?? throw new InvalidDataException("An expected project cost is required.");
            var cost = new FreelanceProjectCost(Cents(expected.BaseFee), Cents(expected.BroadcastingFee), Cents(expected.RewardDeposit));
            if (Cents(expected.TotalCost) != cost.Total)
            {
                throw new FreelanceProjectException(FreelanceFailure.StaleCost);
            }
            var project = projects.Create(
                owner,
                new(
                    request.Name,
                    request.Description,
                    (int)request.Career,
                    request.Deadline?.ToDateTime().ToFileTimeUtc() ?? 0,
                    request.TargetProgress,
                    Cents(request.Reward?.PayoutPerUnit),
                    kind,
                    filters,
                    configuration.ToByteArray(),
                    checked((int)(restrictions?.MaxCommittedParticipants ?? 0)),
                    perParticipant,
                    perContribution,
                    multiplier,
                    age?.MinRestrictionCase == CharacterAgeRestriction.MinRestrictionOneofCase.MinAge ? checked((int)age.MinAge) : null,
                    age?.MaxRestrictionCase == CharacterAgeRestriction.MaxRestrictionOneofCase.MaxAge ? checked((int)age.MaxAge) : null,
                    request.Acl?.Sequential,
                    request.BroadcastLocations?.SolarSystems.Select(system => checked((int)system.Sequential)).Distinct().ToArray() ?? [],
                    coverImplants,
                    requireCapsuleer,
                    cost
                )
            );
            return Ok(new CreateResponse { Created = new() { Project = Id(project.Id) } });
        }
        catch (UnauthorizedAccessException)
        {
            return new(HttpStatusCode.Forbidden, new CreateResponse { CannotManageProjects = new() });
        }
        catch (FreelanceProjectException error)
        {
            return error.Cause switch
            {
                FreelanceFailure.Capacity => new(
                    HttpStatusCode.Conflict,
                    new CreateResponse
                    {
                        MaxActiveProjectsPerCorporationReached = new() { Limit = FreelanceProjectRules.MaxActivePerCorporation },
                    }
                ),
                FreelanceFailure.BroadcastLocation => new(
                    HttpStatusCode.BadRequest,
                    new CreateResponse
                    {
                        InvalidBroadcastingLocations = new() { SolarSystems = { error.Systems.Select(SystemIdentifier) } },
                    }
                ),
                FreelanceFailure.BroadcastCapacity => new(
                    HttpStatusCode.Conflict,
                    new CreateResponse
                    {
                        MaxActiveProjectsBroadcastPerSystemReached = new()
                        {
                            Limit = FreelanceProjectRules.MaxBroadcastPerSystem,
                            SolarSystems = { error.Systems.Select(SystemIdentifier) },
                        },
                    }
                ),
                FreelanceFailure.DeliveryLocation => new(
                    HttpStatusCode.BadRequest,
                    new CreateResponse { InvalidDeliveryLocations = new() }
                ),
                FreelanceFailure.StaleCost => new(HttpStatusCode.Conflict, new CreateResponse { OutdatedProjectCost = new() }),
                FreelanceFailure.AccessList => new(HttpStatusCode.Forbidden, new CreateResponse { CannotManageAcl = new() }),
                _ => new(HttpStatusCode.BadRequest, new CreateResponse { UnspecifiedError = true }),
            };
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or ArgumentException or InvalidOperationException)
        {
            return new(HttpStatusCode.BadRequest, new CreateResponse { UnspecifiedError = true });
        }
    }

    private static GatewayReply Close(CloseRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        try
        {
            _ = projects.Close(owner, ReadId(request.Project?.Uuid));
            return Ok(new CloseResponse { Closed = new() });
        }
        catch (UnauthorizedAccessException)
        {
            return new(HttpStatusCode.Forbidden, new CloseResponse { CannotManageProjects = new() });
        }
        catch (FreelanceProjectException)
        {
            return new(HttpStatusCode.Conflict, new CloseResponse { InvalidProjectState = new() });
        }
    }

    private static GatewayReply Commit(CommitRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        try
        {
            _ = projects.Commit(owner, ReadId(request.Project?.Uuid));
            return Ok(new CommitResponse { Committed = new() });
        }
        catch (FreelanceProjectException error)
        {
            var response = error.Cause switch
            {
                FreelanceFailure.ProjectState => new CommitResponse { InvalidProjectState = new() },
                FreelanceFailure.ParticipationState => new CommitResponse { InvalidParticipationState = new() },
                FreelanceFailure.CommitmentLimit => new CommitResponse { MaxProjectsCommittedPerParticipant = new() },
                FreelanceFailure.ParticipantLimit => new CommitResponse { MaxCommittedParticipantsPerProject = new() },
                FreelanceFailure.Restricted => new CommitResponse { Restricted = new() },
                FreelanceFailure.Age => new CommitResponse
                {
                    InvalidCharacterAge = new() { CharacterAgeRestriction = Age(error.MinAge, error.MaxAge) },
                },
                _ => new CommitResponse { UnspecifiedError = true },
            };
            return new(error.Cause == FreelanceFailure.Restricted ? HttpStatusCode.Forbidden : HttpStatusCode.Conflict, response);
        }
    }

    private static GatewayReply Leave(ResignRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        try
        {
            _ = projects.Leave(owner, ReadId(request.Project?.Uuid), kicked: null);
            return Ok(new ResignResponse { Resigned = new() });
        }
        catch (FreelanceProjectException error)
        {
            return new(
                HttpStatusCode.Conflict,
                error.Cause == FreelanceFailure.ProjectState
                    ? new ResignResponse { InvalidProjectState = new() }
                    : new ResignResponse { InvalidParticipationState = new() }
            );
        }
    }

    private static GatewayReply Kick(KickRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        try
        {
            if (request.Participant is null || request.Participant.Sequential == 0)
            {
                throw new InvalidDataException("Choose a freelance participant.");
            }
            _ = projects.Leave(owner, ReadId(request.Project?.Uuid), kicked: checked((long)request.Participant.Sequential));
            return Ok(new KickResponse { Kicked = new() });
        }
        catch (UnauthorizedAccessException)
        {
            return new(HttpStatusCode.Forbidden, new KickResponse { CannotManageProjects = new() });
        }
        catch (FreelanceProjectException error)
        {
            return new(
                HttpStatusCode.Conflict,
                error.Cause == FreelanceFailure.ProjectState
                    ? new KickResponse { InvalidProjectState = new() }
                    : new KickResponse { InvalidParticipationState = new() }
            );
        }
    }

    private static GatewayReply Redeem(RedeemRewardRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        _ = projects.Redeem(owner, ReadId(request.Project?.Uuid));
        return Ok(new RedeemRewardResponse());
    }

    private static GatewayReply Deliver(
        DeliveryApi.DeliverRequest request,
        IFreelanceProjects projects,
        CorporationGoalOwner owner,
        TimeProvider clock
    )
    {
        try
        {
            ulong station = request.DeliveryLocation?.Station?.Sequential ?? request.DeliveryLocation?.Structure?.Sequential ?? 0;
            var delivery = new FreelanceDelivery(
                ReadId(request.Project?.Uuid),
                checked((long)station),
                checked((long)(request.Item?.Sequential ?? 0)),
                checked((long)(request.ItemLocation?.Item?.Sequential ?? 0)),
                checked((int)(request.ItemLocation?.Flag?.Value ?? 0)),
                request.Quantity
            );
            Guid id = projects.Deliver(owner, delivery);
            var identifier = new DeliveryTypes.Identifier { Uuid = Uuid(id) };
            return NoticeReply(
                new DeliveryApi.DeliverResponse { Escrowed = new() { Delivery = identifier } },
                owner.PilotId,
                clock,
                new DeliveryApi.ContributionSucceededNotice { Delivery = identifier, Contributed = request.Quantity }
            );
        }
        catch (KeyNotFoundException)
        {
            return new(HttpStatusCode.NotFound, new DeliveryApi.DeliverResponse { ProjectDoesNotExist = new() });
        }
        catch (FreelanceProjectException error)
        {
            var response = error.Cause switch
            {
                FreelanceFailure.DeliveryLocation => new DeliveryApi.DeliverResponse { DeliveryLocationDoesNotExist = new() },
                FreelanceFailure.DeliveryLocationPower => new DeliveryApi.DeliverResponse { DeliveryLocationNotInFullPower = new() },
                FreelanceFailure.NotDocked => new DeliveryApi.DeliverResponse { CharacterNotDocked = new() },
                FreelanceFailure.ItemOwner => new DeliveryApi.DeliverResponse { ItemNotOwnedByDeliverer = new() },
                FreelanceFailure.InvalidItemLocation => new DeliveryApi.DeliverResponse { InvalidItemLocation = new() },
                FreelanceFailure.ItemMissing => new DeliveryApi.DeliverResponse { ItemNotFoundAtLocation = new() },
                FreelanceFailure.ItemType => new DeliveryApi.DeliverResponse { InvalidItemType = new() },
                FreelanceFailure.Quantity => new DeliveryApi.DeliverResponse
                {
                    QuantityTooHigh = new() { MaxRemainingProjectContributions = new() { MaxQuantity = error.MaximumQuantity } },
                },
                FreelanceFailure.ParticipationState => new DeliveryApi.DeliverResponse { CharacterNotCommitted = new() },
                FreelanceFailure.ProjectState => new DeliveryApi.DeliverResponse { ProjectDoesNotAllowItemDelivery = new() },
                _ => new DeliveryApi.DeliverResponse { UnspecifiedError = true },
            };
            return new(HttpStatusCode.Conflict, response);
        }
    }

    private static GatewayReply DeliveryStatus(
        DeliveryApi.GetStatusRequest request,
        IFreelanceProjects projects,
        CorporationGoalOwner owner
    ) =>
        Ok(
            new DeliveryApi.GetStatusResponse
            {
                Succeeded = new() { QuantityDelivered = projects.DeliveryStatus(owner, ReadId(request.Delivery?.Uuid)) },
            }
        );

    private static (IReadOnlyList<FreelanceFilter>, bool CoverImplants, bool RequireCapsuleer) Filters(
        Configuration configuration,
        Freelance.ContributionmethodDefinition.Attributes method
    )
    {
        if (configuration.Parameters.Count > method.Parameters.Count)
        {
            throw new InvalidDataException("Too many freelance contribution parameters.");
        }
        var supplied = configuration.Parameters.ToDictionary(parameter => parameter.Key);
        var filters = new List<FreelanceFilter>();
        bool coverImplants = false;
        bool requireCapsuleer = false;
        foreach (var definition in method.Parameters)
        {
            if (definition.Matcher is { } matcher)
            {
                supplied.Remove(matcher.Key, out var current);
                var filter = ReadFilter(current?.Matcher, matcher.AcceptedValueTypes, matcher.MaxEntries, matcher.Optional);
                if (filter is not null)
                {
                    filters.Add(filter);
                }
            }
            else if (definition.Boolean is { } boolean)
            {
                supplied.Remove(boolean.Key, out var current);
                if (current is not null && current.Boolean is null)
                {
                    throw new InvalidDataException("Expected a freelance Boolean parameter.");
                }
                bool value = current?.Boolean.Value ?? boolean.Default;
                if (boolean.Key == "cover_implants")
                {
                    coverImplants = value;
                }
                else
                {
                    requireCapsuleer = value;
                }
            }
            else if (definition.CorporationItemDelivery is { } delivery)
            {
                supplied.Remove(delivery.Key, out var current);
                filters.Add(ReadFilter(current?.CorporationItemDelivery?.ItemType, delivery.InventoryType.AcceptedValueTypes, 1, false)!);
                filters.Add(
                    ReadFilter(
                        current?.CorporationItemDelivery?.CorporationOfficeLocation,
                        delivery.DeliveryLocation.AcceptedValueTypes,
                        delivery.DeliveryLocation.MaxEntries,
                        false
                    )!
                );
            }
        }
        if (supplied.Count != 0)
        {
            throw new InvalidDataException("Unknown freelance contribution parameter.");
        }
        return (filters, coverImplants, requireCapsuleer);
    }

    private static FreelanceFilter? ReadFilter(
        MatcherParameterConfiguration? input,
        ICollection<string> accepted,
        uint maximum,
        bool optional
    )
    {
        if (input is null || input.Values.Count == 0)
        {
            return optional ? null : throw new InvalidDataException("This freelance contribution requires an item type and office.");
        }
        var options = new List<FreelanceSelector>();
        foreach (var entry in input.Values)
        {
            if (!accepted.Contains(entry.ValueType))
            {
                throw new InvalidDataException("Unsupported freelance contribution selector.");
            }
            var kind = entry.ValueType switch
            {
                "solarsystem" => FreelanceMatchKind.SolarSystem,
                "constellation" => FreelanceMatchKind.Constellation,
                "region" => FreelanceMatchKind.Region,
                "item_type" or "ore_type" or "ship_type" => FreelanceMatchKind.Type,
                "item_group" or "ore_group" => FreelanceMatchKind.Group,
                "ship_class" => FreelanceMatchKind.ShipClass,
                "character" => FreelanceMatchKind.Character,
                "corporation" => FreelanceMatchKind.Corporation,
                "alliance" => FreelanceMatchKind.Alliance,
                "faction" => FreelanceMatchKind.Faction,
                "archetype" => FreelanceMatchKind.Archetype,
                "station" or "structure" => FreelanceMatchKind.DeliveryLocation,
                _ => throw new InvalidDataException("Unsupported freelance contribution selector."),
            };
            foreach (string value in entry.Values)
            {
                if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
                {
                    throw new InvalidDataException("A freelance contribution selector needs a valid identifier.");
                }
                options.Add(new(kind, id));
            }
        }
        if (options.Count == 0 || (uint)options.Count > maximum)
        {
            throw new InvalidDataException("Invalid number of freelance contribution selectors.");
        }
        return new(options);
    }

    private static long Cents(Isk.Currency? value)
    {
        if (value is null || value.Units < 0 || value.Nanos is < 0 or >= 1_000_000_000)
        {
            throw new InvalidDataException("Invalid freelance ISK amount.");
        }
        return checked(value.Units * 100 + (long)Math.Round(value.Nanos / 10_000_000m));
    }

    private static SolarSystems.Identifier SystemIdentifier(int id) => new() { Sequential = checked((uint)id) };
}
