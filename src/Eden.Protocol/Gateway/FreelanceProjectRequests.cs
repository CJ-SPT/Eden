using System.Globalization;
using System.Net;
using Eden.Gameplay.Corporations;
using Eden.Protocol.Gateway.Freelance;
using Eden.Protocol.Gateway.Freelance.Contributionmethod;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using DefinitionApi = Eden.Protocol.Gateway.Freelance.ContributionmethodDefinitionApi;
using DeliveryApi = Eden.Protocol.Gateway.Freelance.ContributionmethodItemdeliveryApi;
using DeliveryTypes = Eden.Protocol.Gateway.Freelance.ContributionmethodItemdelivery;
using ProjectAttributes = Eden.Protocol.Gateway.Freelance.Attributes;

namespace Eden.Protocol.Gateway;

internal static partial class FreelanceProjectRequests
{
    private const string Api = "eve_public.freelance.project.api.";
    private const string Definition = "eve_public.freelance.contributionmethod.definition.api.";
    private const string Delivery = "eve_public.freelance.contributionmethod.itemdelivery.api.";

    internal static GatewayReply? Read(
        string type,
        ByteString payload,
        AuthoritativeContext? context,
        long? account,
        IFreelanceProjects? projects,
        TimeProvider clock
    )
    {
        if (projects is null || !IsKnown(type))
        {
            return null;
        }
        long pilot = context?.Identity?.Character?.Sequential ?? 0;
        if (account is not > 0 || pilot <= 0)
        {
            return new(HttpStatusCode.Unauthorized);
        }
        var owner = new CorporationGoalOwner(account.Value, pilot);
        try
        {
            return type switch
            {
                Api + "GetCreationLimitsRequest" => Limits(GetCreationLimitsRequest.Parser.ParseFrom(payload)),
                Api + "GetCreationPricesRequest" => Prices(GetCreationPricesRequest.Parser.ParseFrom(payload)),
                Api + "GetCommitLimitsRequest" => CommitLimits(GetCommitLimitsRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetAllActiveRequest" => Active(GetAllActiveRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetAllInactiveRequest" => Inactive(GetAllInactiveRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetAllActiveForCorporationRequest" => Corporation(
                    GetAllActiveForCorporationRequest.Parser.ParseFrom(payload),
                    projects,
                    owner
                ),
                Api + "GetAllBroadcastedRequest" => Broadcast(GetAllBroadcastedRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetAllCommittedRequest" => Committed(GetAllCommittedRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetAllUnredeemedRequest" => Unredeemed(GetAllUnredeemedRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetRequest" => Get(GetRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetForManagerRequest" => GetManaged(GetForManagerRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "GetParticipationDetailsRequest" => Participants(
                    GetParticipationDetailsRequest.Parser.ParseFrom(payload),
                    projects,
                    owner
                ),
                Api + "GetStatsRequest" => Stats(GetStatsRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "CreateRequest" => Create(CreateRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "CloseRequest" => Close(CloseRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "CommitRequest" => Commit(CommitRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "ResignRequest" => Leave(ResignRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "KickRequest" => Kick(KickRequest.Parser.ParseFrom(payload), projects, owner),
                Api + "RedeemRewardRequest" => Redeem(RedeemRewardRequest.Parser.ParseFrom(payload), projects, owner),
                Definition + "GetAllLatestRequest" => Latest(DefinitionApi.GetAllLatestRequest.Parser.ParseFrom(payload)),
                Definition + "GetAllLatestWithinMajorRequest" => WithinMajor(
                    DefinitionApi.GetAllLatestWithinMajorRequest.Parser.ParseFrom(payload)
                ),
                Delivery + "DeliverRequest" => Deliver(DeliveryApi.DeliverRequest.Parser.ParseFrom(payload), projects, owner, clock),
                Delivery + "GetStatusRequest" => DeliveryStatus(DeliveryApi.GetStatusRequest.Parser.ParseFrom(payload), projects, owner),
                _ => null,
            };
        }
        catch (UnauthorizedAccessException)
        {
            return Error(type, HttpStatusCode.Forbidden);
        }
        catch (KeyNotFoundException)
        {
            return Error(type, HttpStatusCode.NotFound);
        }
        catch (Exception error)
            when (error
                    is InvalidDataException
                        or InvalidProtocolBufferException
                        or OverflowException
                        or ArgumentException
                        or InvalidOperationException
            )
        {
            return Error(type, HttpStatusCode.BadRequest);
        }
    }

    private static GatewayReply Error(string type, HttpStatusCode status) =>
        new(
            status,
            type switch
            {
                Api + "CreateRequest" => new CreateResponse { UnspecifiedError = true },
                Api + "CloseRequest" => status == HttpStatusCode.NotFound
                    ? new CloseResponse { InvalidProjectState = new() }
                    : new CloseResponse { UnspecifiedError = true },
                Api + "CommitRequest" => status == HttpStatusCode.NotFound
                    ? new CommitResponse { InvalidProjectState = new() }
                    : new CommitResponse { UnspecifiedError = true },
                Api + "ResignRequest" => status == HttpStatusCode.NotFound
                    ? new ResignResponse { InvalidProjectState = new() }
                    : new ResignResponse { UnspecifiedError = true },
                Api + "KickRequest" => status == HttpStatusCode.NotFound
                    ? new KickResponse { InvalidProjectState = new() }
                    : new KickResponse { UnspecifiedError = true },
                Api + "RedeemRewardRequest" => new RedeemRewardResponse(),
                Delivery + "DeliverRequest" => new DeliveryApi.DeliverResponse { UnspecifiedError = true },
                _ => null,
            }
        );

    private static bool IsKnown(string type) =>
        type
            is Api + "GetCreationLimitsRequest"
                or Api + "GetCreationPricesRequest"
                or Api + "GetCommitLimitsRequest"
                or Api + "GetAllActiveRequest"
                or Api + "GetAllInactiveRequest"
                or Api + "GetAllActiveForCorporationRequest"
                or Api + "GetAllBroadcastedRequest"
                or Api + "GetAllCommittedRequest"
                or Api + "GetAllUnredeemedRequest"
                or Api + "GetRequest"
                or Api + "GetForManagerRequest"
                or Api + "GetParticipationDetailsRequest"
                or Api + "GetStatsRequest"
                or Api + "CreateRequest"
                or Api + "CloseRequest"
                or Api + "CommitRequest"
                or Api + "ResignRequest"
                or Api + "KickRequest"
                or Api + "RedeemRewardRequest"
                or Definition + "GetAllLatestRequest"
                or Definition + "GetAllLatestWithinMajorRequest"
                or Delivery + "DeliverRequest"
                or Delivery + "GetStatusRequest";

    private static GatewayReply Limits(GetCreationLimitsRequest _) =>
        Ok(
            new GetCreationLimitsResponse
            {
                MaxActiveProjectsPerCorporation = FreelanceProjectRules.MaxActivePerCorporation,
                MaxActiveProjectsBroadcastPerSystem = FreelanceProjectRules.MaxBroadcastPerSystem,
                MaxCharacterAgeDays = FreelanceProjectRules.MaxAgeDays,
                MaxBroadcastingLocationsPerProject = FreelanceProjectRules.MaxBroadcastLocations,
                MaxCommittedParticipantsPerProject = FreelanceProjectRules.MaxParticipants,
                MaxContributionMultiplier = (double)FreelanceProjectRules.MaxMultiplier,
                MaxProjectDuration = Duration.FromTimeSpan(TimeSpan.FromDays(FreelanceProjectRules.MaxDurationDays)),
            }
        );

    private static GatewayReply Prices(GetCreationPricesRequest _) =>
        Ok(
            new GetCreationPricesResponse
            {
                Prices = new()
                {
                    BaseFeePerDay = Currency(FreelanceProjectRules.BaseFeePerDay),
                    BroadcastingFeePerDayPerLocation = Currency(FreelanceProjectRules.BroadcastFeePerDay),
                },
            }
        );

    private static GatewayReply CommitLimits(GetCommitLimitsRequest _, IFreelanceProjects projects, CorporationGoalOwner owner) =>
        Ok(
            new GetCommitLimitsResponse
            {
                MaxActiveProjectsPerParticipant = (uint)projects.CommitLimit(owner),
                MaxCommittedParticipantsPerProject = FreelanceProjectRules.MaxParticipants,
            }
        );

    private static GatewayReply Active(GetAllActiveRequest _, IFreelanceProjects projects, CorporationGoalOwner owner) =>
        Ok(new GetAllActiveResponse { Projects = { projects.Managed(owner, true).Select(project => Id(project.Id)) } });

    private static GatewayReply Inactive(GetAllInactiveRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        if ((request.StartTime is null) != (request.Duration is null))
        {
            throw new InvalidDataException("A freelance history range requires both a start and duration.");
        }
        var span = request.Duration?.ToTimeSpan();
        if (span <= TimeSpan.Zero)
        {
            throw new InvalidDataException("A freelance history duration must be positive.");
        }
        var from = request.StartTime?.ToDateTime().ToFileTimeUtc();
        long? until = from is long start ? checked(start + span!.Value.Ticks) : null;
        var (items, next) = Slice(projects.Managed(owner, false, from, until), request.Page);
        return Ok(new GetAllInactiveResponse { Projects = { items.Select(project => Id(project.Id)) }, NextPage = next });
    }

    private static GatewayReply Corporation(
        GetAllActiveForCorporationRequest request,
        IFreelanceProjects projects,
        CorporationGoalOwner owner
    ) =>
        Ok(
            new GetAllActiveForCorporationResponse
            {
                Projects =
                {
                    projects.Corporation(owner, checked((int)(request.Corporation?.Sequential ?? 0))).Select(project => Id(project.Id)),
                },
            }
        );

    private static GatewayReply Broadcast(GetAllBroadcastedRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        if (request.SolarSystems.Count > FreelanceProjectRules.MaxDiscoverySystems)
        {
            throw new InvalidDataException("Too many freelance broadcast systems.");
        }
        int[] systems = request.SolarSystems.Select(system => checked((int)system.Sequential)).Distinct().ToArray();
        var response = new GetAllBroadcastedResponse();
        response.Broadcasted.Add(
            projects
                .Broadcasted(owner, systems)
                .Select(group => new GetAllBroadcastedResponse.Types.Broadcasted
                {
                    SolarSystem = new() { Sequential = (uint)group.Key },
                    Projects = { group.Value.Select(Id) },
                })
        );
        return Ok(response);
    }

    private static GatewayReply Committed(GetAllCommittedRequest _, IFreelanceProjects projects, CorporationGoalOwner owner) =>
        Ok(new GetAllCommittedResponse { Projects = { projects.Commitments(owner, false).Select(Id) } });

    private static GatewayReply Unredeemed(GetAllUnredeemedRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        var (items, next) = Slice(projects.Commitments(owner, true), request.Page);
        return Ok(new GetAllUnredeemedResponse { Projects = { items.Select(Id) }, NextPage = next });
    }

    private static GatewayReply Get(GetRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        var view = projects.Read(owner, ReadId(request.Project?.Uuid));
        return Ok(
            new GetResponse
            {
                Project = Attributes(view.Project),
                State = (ParticipationState)(view.Participant?.State ?? 0),
                Progress = view.Participant?.Progress ?? 0,
                UnitsUnredeemed = view.Participant?.Unredeemed ?? 0,
            }
        );
    }

    private static GatewayReply GetManaged(GetForManagerRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        var view = projects.Read(owner, ReadId(request.Project?.Uuid), manager: true);
        return Ok(
            new GetForManagerResponse
            {
                Project = Attributes(view.Project),
                AdminProjectDetails = Admin(view.Project),
                State = (ParticipationState)(view.Participant?.State ?? 0),
                Progress = view.Participant?.Progress ?? 0,
                UnitsUnredeemed = view.Participant?.Unredeemed ?? 0,
            }
        );
    }

    private static GatewayReply Participants(
        GetParticipationDetailsRequest request,
        IFreelanceProjects projects,
        CorporationGoalOwner owner
    )
    {
        var (items, next) = Slice(projects.Participants(owner, ReadId(request.Project?.Uuid)), request.Page);
        return Ok(
            new GetParticipationDetailsResponse
            {
                Participants =
                {
                    items.Select(participant => new GetParticipationDetailsResponse.Types.LimitedParticipantView
                    {
                        Character = Character(participant.CharacterId),
                        State = (ParticipationState)participant.State,
                        Progress = participant.Progress,
                    }),
                },
                NextPage = next,
            }
        );
    }

    private static GatewayReply Stats(GetStatsRequest request, IFreelanceProjects projects, CorporationGoalOwner owner)
    {
        if (request.Projects.Count > 100)
        {
            throw new InvalidDataException("Too many freelance projects.");
        }
        var response = new GetStatsResponse();
        foreach (var identifier in request.Projects)
        {
            try
            {
                var project = projects.Read(owner, ReadId(identifier.Uuid)).Project;
                response.ProjectStats.Add(
                    new GetStatsResponse.Types.ProjectStats
                    {
                        Project = identifier,
                        CurrentProgress = project.Progress,
                        CommittedParticipants = (uint)project.Committed,
                        TotalParticipants = (uint)project.Participants,
                        TotalContributors = (uint)project.Contributors,
                    }
                );
            }
            catch (KeyNotFoundException)
            {
                response.Redacted.Add(identifier);
            }
        }
        return Ok(response);
    }

    private static GatewayReply Latest(DefinitionApi.GetAllLatestRequest request) =>
        FreelanceProjectDefinitions.Version().Equals(request.KnownVersion)
            ? new(HttpStatusCode.NotModified)
            : Ok(FreelanceProjectDefinitions.Latest(request));

    private static GatewayReply WithinMajor(DefinitionApi.GetAllLatestWithinMajorRequest request) =>
        request.Major != FreelanceProjectDefinitions.Version().Major ? new(HttpStatusCode.NotFound)
        : FreelanceProjectDefinitions.Version().Equals(request.KnownVersion) ? new(HttpStatusCode.NotModified)
        : Ok(FreelanceProjectDefinitions.WithinMajor(request));

    private static ProjectAttributes Attributes(FreelanceProject project)
    {
        var draft = project.Draft;
        var modifiers = new ContributionModifiers();
        if (draft.ProgressPerParticipant is ulong participant)
        {
            modifiers.ContributionsPerParticipantLimit = participant;
        }
        else
        {
            modifiers.ContributionsPerParticipantUnlimited = true;
        }
        if (draft.ProgressPerContribution is ulong contribution)
        {
            modifiers.ProgressPerContributionLimit = contribution;
        }
        else
        {
            modifiers.ProgressPerContributionUnlimited = true;
        }
        if (draft.Multiplier == 1)
        {
            modifiers.DefaultMultiplier = true;
        }
        else
        {
            modifiers.ScalarMultiplier = (double)draft.Multiplier;
        }
        var attributes = new ProjectAttributes
        {
            Owner = new() { Sequential = (uint)project.CorporationId },
            Creator = Character(project.CreatorId),
            State = (State)project.State,
            Name = draft.Name,
            Description = draft.Description,
            Career = (Freelance.Career.Path)draft.Career,
            Deadline = Time(draft.Deadline),
            Created = Time(project.CreatedAt),
            TargetProgress = draft.Target,
            CurrentProgress = project.Progress,
            CommittedParticipants = (uint)project.Committed,
            TotalParticipants = (uint)project.Participants,
            TotalContributors = (uint)project.Contributors,
            ContributionModifiers = modifiers,
            ParticipationRestrictions = new()
            {
                MaxCommittedParticipants = (uint)draft.ParticipantLimit,
                AgeRestriction = Age(draft.MinAge, draft.MaxAge),
            },
            BroadcastLocations = new()
            {
                SolarSystems = { draft.BroadcastSystems.Select(system => new SolarSystems.Identifier { Sequential = (uint)system }) },
            },
            Reward = new() { PayoutPerUnit = Currency(draft.PayoutCents) },
            Configuration = Configuration.Parser.ParseFrom(draft.Configuration),
        };
        if (project.FinishedAt is long finished)
        {
            attributes.FinishTime = Time(finished);
        }
        else
        {
            attributes.NotFinished = true;
        }
        return attributes;
    }

    private static CharacterAgeRestriction Age(int? min, int? max)
    {
        var age = new CharacterAgeRestriction();
        if (min is int floor)
        {
            age.MinAge = (ulong)floor;
        }
        else
        {
            age.NoMinAge = true;
        }
        if (max is int ceiling)
        {
            age.MaxAge = (ulong)ceiling;
        }
        else
        {
            age.NoMaxAge = true;
        }
        return age;
    }

    private static AdminDetails Admin(FreelanceProject project) =>
        project.Draft.AccessListId is long acl ? new() { Acl = new() { Sequential = checked((uint)acl) } } : new() { NoAcl = true };

    private static (IEnumerable<T> Items, NextPage? Next) Slice<T>(IReadOnlyList<T> items, Page? page)
    {
        int size = page?.Size is > 0 ? checked((int)page.Size) : 25;
        int offset = 0;
        if (
            size > 100
            || (page?.Token is { Length: > 0 } token && !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
        )
        {
            throw new InvalidDataException("Invalid freelance page.");
        }
        return (
            items.Skip(offset).Take(size),
            (long)offset + size < items.Count ? new() { Token = (offset + size).ToString(CultureInfo.InvariantCulture) } : null
        );
    }

    private static Timestamp Time(long timestamp) => Timestamp.FromDateTime(DateTime.FromFileTimeUtc(timestamp));

    private static Isk.Currency Currency(long cents) => new() { Units = cents / 100, Nanos = checked((int)((cents % 100) * 10_000_000)) };

    private static Freelance.Identifier Id(Guid id) => new() { Uuid = Uuid(id) };

    private static PublicCharacter.Identifier Character(long id) => new() { Sequential = checked((uint)id) };

    private static ByteString Uuid(Guid id) => ByteString.CopyFrom(id.ToByteArray(bigEndian: true));

    private static Guid ReadId(ByteString? data) =>
        data?.Length == 16
            ? new Guid(data.Span, bigEndian: true)
            : throw new InvalidDataException("A freelance identifier must be a UUID.");

    private static GatewayReply Ok(IMessage body) => new(HttpStatusCode.OK, body);

    internal static Notice WriteChange(FreelanceProjectChange change)
    {
        var project = change.Project;
        var participant = change.Participant;
        var id = Id(project.Id);
        IMessage payload = change.Kind switch
        {
            FreelanceProjectChangeKind.Created => new CreatedNotice
            {
                Project = id,
                Attributes = Attributes(project),
                AdminProjectDetails = Admin(project),
            },
            FreelanceProjectChangeKind.Closed => new ClosedNotice { Project = id },
            FreelanceProjectChangeKind.Completed => new CompletedNotice { Project = id },
            FreelanceProjectChangeKind.Expired => new ExpiredNotice { Project = id },
            FreelanceProjectChangeKind.Progressed => new ProgressedNotice
            {
                Project = id,
                TotalProjectProgress = project.Progress,
                TotalContributors = (uint)project.Contributors,
            },
            FreelanceProjectChangeKind.ParticipantContributed => new ParticipantContributedNotice
            {
                Project = id,
                Participant = Character(participant!.CharacterId),
                TotalParticipantProgress = participant.Progress,
            },
            FreelanceProjectChangeKind.ParticipantAdded => new ParticipantAddedNotice
            {
                Project = id,
                CommittedParticipants = (uint)project.Committed,
                TotalParticipants = (uint)project.Participants,
            },
            FreelanceProjectChangeKind.ParticipantRemoved => new ParticipantRemovedNotice
            {
                Project = id,
                CommittedParticipants = (uint)project.Committed,
            },
            FreelanceProjectChangeKind.ParticipantKicked => new ParticipantKickedNotice
            {
                Project = id,
                Participant = Character(participant!.CharacterId),
            },
            FreelanceProjectChangeKind.RewardRedeemed => new ParticipantRewardRedeemedNotice
            {
                Project = id,
                Participant = Character(participant!.CharacterId),
            },
            FreelanceProjectChangeKind.AccessListDeleted => new AclDeletedNotice
            {
                Project = id,
                Acl = new() { Sequential = checked((uint)project.Draft.AccessListId!.Value) },
            },
            _ => throw new InvalidDataException("Unknown freelance project notice."),
        };
        return MakeNotice(change.RecipientId, Time(change.At), payload);
    }

    private static GatewayReply NoticeReply(IMessage body, long pilot, TimeProvider clock, params IMessage[] updates) =>
        new(
            HttpStatusCode.OK,
            body,
            updates.Select(update => MakeNotice(pilot, Timestamp.FromDateTimeOffset(clock.GetUtcNow()), update)).ToArray()
        );

    private static Notice MakeNotice(long pilot, Timestamp dispatched, IMessage message) =>
        new()
        {
            Uuid = Uuid(Guid.NewGuid()),
            Dispatched = dispatched,
            InternalOrigin = "eden",
            Payload = Any.Pack(message),
            TargetGroup = new() { Character = checked((uint)pilot) },
        };
}
