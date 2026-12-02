using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureAccessProfileTests
{
    [Fact]
    public async Task NativeProfileEditsAndAssignmentDriveAccessAndFeesAcrossCheckpoint()
    {
        const long visitor = 90000002;
        using Fixture fixture = new(liveWorld: true);
        PlayerCorporationTests.Prepare(fixture.Db, visitor);
        var services = fixture.Db.Services;
        var structure = fixture.Online();
        using CorporationTestClient owner = new(fixture.Db, 1000001);
        var guests = services.GetRequiredService<IPilotAccessGroups>().Create(fixture.PilotId, "Eden guests", "");
        var accessGroups = services.GetRequiredService<IPilotAccessGroups>();
        accessGroups.ChangeMembers(fixture.PilotId, guests.Id, [new(visitor, AccessGroupRole.Member)]);
        Assert.Same(
            PilotCallResult.None,
            Call(
                "SaveProfileSettings",
                (long)fixture.CorporationId,
                new List<object?> { new object?[] { (long)StructureSetting.CanDock, 0d, guests.Id } }
            )
        );
        Assert.True(fixture.Structures.HasService(visitor, structure.Id, StructureService.Docking));
        Assert.Same(
            PilotCallResult.None,
            Call(
                "SaveProfileSettings",
                (long)fixture.CorporationId,
                new List<object?> { new object?[] { (long)StructureSetting.RentOffice, 1_250L, 0L } }
            )
        );
        Assert.False(fixture.Structures.HasService(visitor, structure.Id, StructureService.Docking));

        long profile = Assert.IsType<long>(Reply(Call("CreateProfile", "Visitors", "Guest docking and offices")));
        Assert.Equal(
            PilotCallResult.None,
            Call(
                "SaveProfileSettings",
                profile,
                new List<object?>
                {
                    new object?[] { (long)StructureSetting.CanDock, 0d, guests.Id },
                    new object?[] { (long)StructureSetting.RentOffice, 1_250L, guests.Id },
                    new object?[] { (long)StructureSetting.CanControl, 0d, guests.Id },
                }
            )
        );
        long copy = Assert.IsType<long>(Reply(Call("DuplicateProfile", profile)));
        Assert.Same(PilotCallResult.None, Call("UpdateProfile", copy, "Renamed", "Updated description"));
        Assert.Same(PilotCallResult.None, Call("SetDefaultProfile", copy));
        var profiles = Assert.IsType<List<object?>>(Reply(Call("GetProfiles")));
        var names = profiles
            .Select(row => BlueRead.Fields(Assert.IsType<BlueInstance>(row).State))
            .ToDictionary(fields => (long)fields["profileID"]!);
        Assert.Equal("Renamed", BlueMarshal.Text(names[copy]["name"]));
        Assert.Equal(true, names[copy]["isDefault"]);
        Assert.Equal(false, names[profile]["isDefault"]);

        Assert.IsType<PilotCallResult.Failure>(Call("ChangeProfiles", new List<object?> { structure.Id, long.MaxValue }, copy));
        Assert.Equal(fixture.CorporationId, fixture.Structures.Read(fixture.PilotId, structure.Id)!.AccessProfileId);
        Assert.Same(PilotCallResult.None, Call("ChangeProfiles", new List<object?> { structure.Id }, copy));
        Assert.Contains(owner.Context.Notifications, notification => notification is StructureCorporationDirectoryChanged);
        var directory = Assert.IsType<Dictionary<long, object?>>(
            Reply(owner.CallService("structureDirectory", "GetMyCorporationStructures", []))
        );
        Assert.Equal(copy, BlueRead.Fields(directory[structure.Id])["profileID"]);
        using CorporationTestClient outsider = new(fixture.Db, 1000002);
        Assert.Empty(
            Assert.IsType<Dictionary<string, object?>>(Reply(outsider.CallService("structureDirectory", "GetMyCorporationStructures", [])))
        );
        Assert.True(fixture.Structures.HasService(fixture.PilotId, structure.Id, StructureService.Docking));
        Assert.True(fixture.Structures.HasService(visitor, structure.Id, StructureService.Docking));
        Assert.True(fixture.Structures.CanControl(visitor, structure.Id));
        Assert.Equal(125_000, services.GetRequiredService<IUpwellOfficeFees>().Quote(visitor, structure.Id));

        string snapshot = Path.Combine(Path.GetDirectoryName(fixture.Db.Path)!, "profiles-checkpoint.sqlite");
        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        File.Copy(fixture.Db.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), fixture.Clock, population: new TestNpcPopulationSeeder(), liveWorld: true);
        var structures = reopened.GetRequiredService<IPilotStructures>();
        Assert.Equal(copy, structures.Read(fixture.PilotId, structure.Id)!.AccessProfileId);
        Assert.True(structures.HasService(visitor, structure.Id, StructureService.Docking));
        Assert.Equal(125_000, reopened.GetRequiredService<IUpwellOfficeFees>().Quote(visitor, structure.Id));
        reopened.GetRequiredService<IStructureAccessProfiles>().Delete(fixture.PilotId, copy);
        Assert.Equal(fixture.CorporationId, structures.Read(fixture.PilotId, structure.Id)!.AccessProfileId);
        Assert.False(structures.HasService(visitor, structure.Id, StructureService.Docking));

        PilotCallResult Call(string method, params object?[] args) => owner.CallService("structureProfiles", method, args);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
