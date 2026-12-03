using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Gateway;
using Eden.Protocol.Gateway.Freelance;
using Eden.Protocol.Tests.Alliances;
using Eden.Server;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Storage;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.DependencyInjection;
using Definition = Eden.Protocol.Gateway.Freelance.ContributionmethodDefinitionApi;
using Delivery = Eden.Protocol.Gateway.Freelance.ContributionmethodItemdeliveryApi;
using JobCareer = Eden.Protocol.Gateway.Freelance.Career.Path;
using Parameter = Eden.Protocol.Gateway.Freelance.Contributionmethod.ParameterConfiguration;

namespace Eden.Protocol.Tests.Gateway;

public sealed class FreelanceProjectTests
{
    private const long Manager = AllianceCreationTests.Ceo;
    private const long Participant = AllianceCreationTests.Other;
    private const long ManagerAccount = 1000001;
    private const long ParticipantAccount = 1000002;
    private const long Budget = 250_000_000;
    private const int Payout = 2;

    [Fact]
    public void DeletedFreelanceAccessListPreservesExistingParticipationAndDeniesNewCommits()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int corporation = AllianceCreationTests.Corporation(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var gateway = world.Services.GetRequiredService<GatewayRequests>();
        var lists = world.Services.GetRequiredService<IPilotAccessGroups>();
        Fund(live, corporation);
        var list = lists.Create(Manager, "Freelance group", "");
        lists.ChangeMembers(Manager, list.Id, [new(Participant, AccessGroupRole.Member)]);
        var request = Draft(clock, "KillNPC");
        request.Acl = new() { Sequential = checked((uint)list.Id) };
        var first = Send(gateway, request);
        Assert.Equal(200u, first.StatusCode);
        var committed = first.Payload.Unpack<CreateResponse>().Created.Project;
        request.Name = "Second freelance job";
        var second = Send(gateway, request);
        Assert.Equal(200u, second.StatusCode);
        var uncommitted = second.Payload.Unpack<CreateResponse>().Created.Project;
        Assert.Equal(200u, Send(gateway, new CommitRequest { Project = committed }, Participant, ParticipantAccount).StatusCode);

        lists.Delete(Manager, list.Id);
        Assert.Equal(2, gateway.FreelanceProjectNotices(ManagerAccount).Count(notice => notice.Payload.Is(AclDeletedNotice.Descriptor)));
        Assert.Equal(200u, Send(gateway, new GetRequest { Project = committed }, Participant, ParticipantAccount).StatusCode);
        Assert.Equal(404u, Send(gateway, new GetRequest { Project = uncommitted }, Participant, ParticipantAccount).StatusCode);
        var response = Send(gateway, new CommitRequest { Project = uncommitted }, Participant, ParticipantAccount);
        Assert.Equal(403u, response.StatusCode);
        Assert.NotNull(response.Payload.Unpack<CommitResponse>().Restricted);
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            ProjectContributions.Record(action, new(ProjectContributionKind.KillNpc, Participant, 1), clock.Now);
            action.Commit();
        }
        var contribution = Send(gateway, new GetRequest { Project = committed }, Participant, ParticipantAccount);
        Assert.Equal(200u, contribution.StatusCode);
        Assert.Equal(1UL, contribution.Payload.Unpack<GetResponse>().UnitsUnredeemed);
    }

    [Fact]
    public async Task NativeFreelanceLifecycleSettlesTrackedRewardsAndUnusedEscrowExactlyOnce()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int corporation = AllianceCreationTests.Corporation(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var gateway = world.Services.GetRequiredService<GatewayRequests>();
        var projects = world.Services.GetRequiredService<IFreelanceProjects>();
        var wallet = world.Services.GetRequiredService<IPilotWalletReader>();
        long walletBefore = wallet.Balance(Participant);
        Fund(live, corporation);
        var definitions = Send(gateway, new Definition.GetAllLatestRequest { NoKnownVersion = true })
            .Payload.Unpack<Definition.GetAllLatestResponse>();
        Assert.Equal(10, definitions.Definitions.Count);
        Assert.Equal(304u, Send(gateway, new Definition.GetAllLatestRequest { KnownVersion = definitions.Version }).StatusCode);
        Assert.Equal(404u, Send(gateway, new Definition.GetAllLatestWithinMajorRequest { Major = 2, NoKnownVersion = true }).StatusCode);
        var request = Draft(clock, "MineOre");
        request.Configuration.Parameters.Add(
            new Parameter
            {
                Key = "ore",
                Matcher = new()
                {
                    Values =
                    {
                        new Protocol.Gateway.Freelance.Contributionmethod.MatcherParameterConfiguration.Types.ValueEntry
                        {
                            ValueType = "ore_type",
                            Values = { "1230" },
                        },
                    },
                },
            }
        );
        Assert.Equal(401u, gateway.Handle(new() { Payload = Any.Pack(request) }).StatusCode);
        Assert.Equal(403u, Send(gateway, request, Participant, ParticipantAccount).StatusCode);

        request.ExpectedCost.TotalCost.Units++;
        Assert.NotNull(Send(gateway, request).Payload.Unpack<CreateResponse>().OutdatedProjectCost);
        Assert.Equal(Budget, CorporateBalance(live, corporation));
        request.ExpectedCost.TotalCost.Units--;
        var id = Assert.IsType<CreateResponse.Types.Created>(Send(gateway, request).Payload.Unpack<CreateResponse>().Created).Project;
        Assert.Equal(id, Assert.Single(gateway.FreelanceProjectNotices(ManagerAccount)).Payload.Unpack<CreatedNotice>().Project);
        Assert.Equal(Budget - FreelanceProjectRules.BaseFeePerDay - 1000, CorporateBalance(live, corporation));
        Assert.Equal(id, Send(gateway, request).Payload.Unpack<CreateResponse>().Created.Project);
        Assert.Equal(Budget - FreelanceProjectRules.BaseFeePerDay - 1000, CorporateBalance(live, corporation));
        Assert.Empty(gateway.FreelanceProjectNotices(ManagerAccount));
        Assert.Equal(
            id,
            Assert.Single(
                Send(
                    gateway,
                    new GetAllActiveForCorporationRequest { Corporation = new() { Sequential = (uint)corporation } },
                    Participant,
                    ParticipantAccount
                )
                    .Payload.Unpack<GetAllActiveForCorporationResponse>()
                    .Projects
            )
        );
        Assert.Equal(403u, Send(gateway, new GetForManagerRequest { Project = id }, Participant, ParticipantAccount).StatusCode);
        var commit = Send(gateway, new CommitRequest { Project = id }, Participant, ParticipantAccount);
        Assert.Equal(200u, commit.StatusCode);
        Assert.NotNull(
            Send(gateway, new CommitRequest { Project = id }, Participant, ParticipantAccount)
                .Payload.Unpack<CommitResponse>()
                .InvalidParticipationState
        );
        Assert.Single(gateway.FreelanceProjectNotices(ParticipantAccount));
        Assert.Single(gateway.FreelanceProjectNotices(ManagerAccount));

        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            ProjectContributions.Record(action, new(ProjectContributionKind.MineOre, Participant, 5, TypeId: 1228), clock.Now);
            ProjectContributions.Record(action, new(ProjectContributionKind.MineOre, Participant, 2.5m, TypeId: 1230), clock.Now);
            ProjectContributions.Record(action, new(ProjectContributionKind.MineOre, Participant, .5m, TypeId: 1230), clock.Now);
            action.Commit();
        }
        var changes = gateway.FreelanceProjectNotices(ParticipantAccount).Select(notice => notice.Payload).ToArray();
        Assert.Equal(
            3UL,
            changes
                .Last(change => change.Is(ParticipantContributedNotice.Descriptor))
                .Unpack<ParticipantContributedNotice>()
                .TotalParticipantProgress
        );
        var progress = Send(gateway, new GetRequest { Project = id }, Participant, ParticipantAccount).Payload.Unpack<GetResponse>();
        Assert.Equal(3UL, progress.Project.CurrentProgress);
        Assert.Equal(3UL, progress.UnitsUnredeemed);
        Assert.Equal(
            id,
            Assert.Single(
                Send(gateway, new GetAllUnredeemedRequest(), Participant, ParticipantAccount)
                    .Payload.Unpack<GetAllUnredeemedResponse>()
                    .Projects
            )
        );

        clock.UtcNow = request.Deadline.ToDateTimeOffset();
        projects.SettleExpired();
        projects.SettleExpired();
        Assert.Equal(
            id,
            Assert
                .Single(gateway.FreelanceProjectNotices(ManagerAccount), notice => notice.Payload.Is(ExpiredNotice.Descriptor))
                .Payload.Unpack<ExpiredNotice>()
                .Project
        );
        Assert.Equal(Budget - FreelanceProjectRules.BaseFeePerDay - 600, CorporateBalance(live, corporation));
        Assert.Equal(200u, Send(gateway, new RedeemRewardRequest { Project = id }, Participant, ParticipantAccount).StatusCode);
        Assert.Equal(200u, Send(gateway, new RedeemRewardRequest { Project = id }, Participant, ParticipantAccount).StatusCode);
        Assert.Equal(walletBefore + 600, wallet.Balance(Participant));

        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), clock: clock, liveWorld: true);
        var resumed = Send(reopened.GetRequiredService<GatewayRequests>(), new GetRequest { Project = id }, Participant, ParticipantAccount)
            .Payload.Unpack<GetResponse>();
        Assert.Equal(State.Expired, resumed.Project.State);
        Assert.Equal(3UL, resumed.Progress);
        Assert.Equal(0UL, resumed.UnitsUnredeemed);
        Assert.Equal(walletBefore + 600, reopened.GetRequiredService<IPilotWalletReader>().Balance(Participant));
    }

    [Fact]
    public async Task NativeFreelanceDeliveryTransfersOnlySelectedItemsAndSavesOwnerScopedReceipt()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int corporation = AllianceCreationTests.Corporation(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var gateway = world.Services.GetRequiredService<GatewayRequests>();
        Fund(live, corporation);
        var storage = world.Services.GetRequiredService<ICorporationStorage>();
        var office = storage.Rent(Manager, storage.Quote(Manager));
        long item;
        using (var action = live.Economy.Begin(new(pilots: [Participant])))
        {
            var pilot = action.Pilots.Find(Participant)!;
            var ship = action.Ships.Find(pilot.ActiveShipId)!;
            ship.StationId = (int)office.StationId;
            ship.StructureId = null;
            ship.Position = null;
            item = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = item,
                    OwnerId = Participant,
                    TypeId = InventoryDefinitions.CivilianMinerType,
                    LocationId = office.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 6,
                }
            );
            action.Commit();
        }
        var draft = Draft(clock, "DeliverItem");
        draft.BroadcastLocations = new()
        {
            SolarSystems = { new Protocol.Gateway.SolarSystems.Identifier { Sequential = (uint)office.SystemId } },
        };
        draft.ExpectedCost.BroadcastingFee.Units = FreelanceProjectRules.BroadcastFeePerDay / 100;
        draft.ExpectedCost.TotalCost.Units += draft.ExpectedCost.BroadcastingFee.Units;
        draft.Configuration.Parameters.Add(
            new Parameter
            {
                Key = "corporation_item_delivery",
                CorporationItemDelivery = new()
                {
                    ItemType = new()
                    {
                        Values =
                        {
                            new Protocol.Gateway.Freelance.Contributionmethod.MatcherParameterConfiguration.Types.ValueEntry
                            {
                                ValueType = "item_type",
                                Values = { InventoryDefinitions.CivilianMinerType.ToString() },
                            },
                        },
                    },
                    CorporationOfficeLocation = new()
                    {
                        Values =
                        {
                            new Protocol.Gateway.Freelance.Contributionmethod.MatcherParameterConfiguration.Types.ValueEntry
                            {
                                ValueType = "station",
                                Values = { office.StationId.ToString() },
                            },
                        },
                    },
                },
            }
        );
        var project = Assert.IsType<CreateResponse.Types.Created>(Send(gateway, draft).Payload.Unpack<CreateResponse>().Created).Project;
        var broadcast = Send(
            gateway,
            new GetAllBroadcastedRequest { SolarSystems = { draft.BroadcastLocations.SolarSystems } },
            Participant,
            ParticipantAccount
        )
            .Payload.Unpack<GetAllBroadcastedResponse>();
        Assert.Equal(project, Assert.Single(Assert.Single(broadcast.Broadcasted).Projects));
        var delivery = new Delivery.DeliverRequest
        {
            Project = project,
            Item = new() { Sequential = (ulong)item },
            DeliveryLocation = new() { Station = new() { Sequential = (ulong)office.StationId } },
            ItemLocation = new()
            {
                Item = new() { Sequential = (ulong)office.StationId },
                Flag = new() { Value = (ulong)InventoryFlag.Hangar },
            },
            Quantity = 5,
        };
        Assert.NotNull(
            Send(gateway, delivery, Participant, ParticipantAccount).Payload.Unpack<Delivery.DeliverResponse>().CharacterNotCommitted
        );
        Assert.Equal(200u, Send(gateway, new CommitRequest { Project = project }, Participant, ParticipantAccount).StatusCode);
        long child;
        using (var action = live.Economy.Begin(new(pilots: [Participant])))
        {
            child = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = child,
                    OwnerId = Participant,
                    TypeId = InventoryDefinitions.CivilianMinerType,
                    LocationId = item,
                    Quantity = 1,
                }
            );
            action.Commit();
        }
        Assert.NotNull(
            Send(gateway, delivery, Participant, ParticipantAccount).Payload.Unpack<Delivery.DeliverResponse>().InvalidItemLocation
        );
        using (var action = live.Economy.Begin(new(pilots: [Participant])))
        {
            action.Remove(action.Set<OwnedItem>().Find(child)!);
            action.Commit();
        }
        var delivered = Assert.IsType<Delivery.DeliverResponse.Types.Escrowed>(
            Send(gateway, delivery, Participant, ParticipantAccount).Payload.Unpack<Delivery.DeliverResponse>().Escrowed
        );
        Assert.Equal(
            delivered.Delivery,
            Assert.Single(gateway.DrainPendingNotices(ParticipantAccount)).Payload.Unpack<Delivery.ContributionSucceededNotice>().Delivery
        );
        Assert.Equal(404u, Send(gateway, new Delivery.GetStatusRequest { Delivery = delivered.Delivery }).StatusCode);
        var result = Send(gateway, new Delivery.GetStatusRequest { Delivery = delivered.Delivery }, Participant, ParticipantAccount)
            .Payload.Unpack<Delivery.GetStatusResponse>();
        Assert.Equal(5u, result.Succeeded.QuantityDelivered);
        Assert.Equal(
            State.Completed,
            Send(gateway, new GetRequest { Project = project }, Participant, ParticipantAccount).Payload.Unpack<GetResponse>().Project.State
        );
        live.Economy.Inspect(action =>
        {
            Assert.Equal(1, action.Set<OwnedItem>().Find(item)!.Quantity);
            var received = Assert.Single(action.Filter<OwnedItem>(row => row.OwnerId == corporation && row.LocationId == office.StationId));
            Assert.Equal(5, received.Quantity);
            Assert.Equal(CorporationStorageRules.CapsuleerDeliveriesFlag, received.FlagId);
            return true;
        });
        await live.FlushAsync();
        world.Services.Dispose();
        using var restored = ServerServices.Build(new(world.Path), clock: clock, liveWorld: true);
        var receipt = Send(
            restored.GetRequiredService<GatewayRequests>(),
            new Delivery.GetStatusRequest { Delivery = delivered.Delivery },
            Participant,
            ParticipantAccount
        )
            .Payload.Unpack<Delivery.GetStatusResponse>();
        Assert.Equal(5u, receipt.Succeeded.QuantityDelivered);
    }

    private static Response Send(GatewayRequests gateway, IMessage message, long pilot = Manager, long account = ManagerAccount) =>
        gateway.Handle(
            new Request
            {
                AuthoritativeContext = new() { Identity = new() { Character = new() { Sequential = (uint)pilot } } },
                Payload = Any.Pack(message),
                ApplicationInstanceUuid = ByteString.CopyFrom(new byte[16]),
                CorrelationUuid = ByteString.CopyFrom(Guid.NewGuid().ToByteArray()),
            },
            account
        );

    private static CreateRequest Draft(TestClock clock, string method) =>
        new()
        {
            Name = "Earn ISK",
            Description = "Test native contribution settlement.",
            Career = JobCareer.CareerIndustrialist,
            TargetProgress = 5,
            Deadline = Timestamp.FromDateTimeOffset(clock.UtcNow.AddMinutes(20)),
            Configuration = new()
            {
                Version = new() { Major = 1 },
                ContributionMethod = new() { Name = method },
            },
            ParticipationRestrictions = new() { MaxCommittedParticipants = 4 },
            NoAcl = true,
            Reward = new() { PayoutPerUnit = new() { Units = Payout } },
            ExpectedCost = new()
            {
                BaseFee = new() { Units = FreelanceProjectRules.BaseFeePerDay / 100 },
                BroadcastingFee = new(),
                RewardDeposit = new() { Units = 5 * Payout },
                TotalCost = new() { Units = FreelanceProjectRules.BaseFeePerDay / 100 + 5 * Payout },
            },
        };

    private static void Fund(LiveWorld live, int corporation)
    {
        using var action = live.Economy.Begin(TransactionParticipants.None);
        action.Set<SavedCorporation>().Find(corporation)!.BalanceCents = Budget;
        action.Commit();
    }

    private static long CorporateBalance(LiveWorld live, int corporation) =>
        live.Economy.Inspect(action => action.Set<SavedCorporation>().Find(corporation)!.BalanceCents);
}
