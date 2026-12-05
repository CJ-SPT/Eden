using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Bookmarks;
using Eden.Gameplay.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class BookmarkServiceTests
{
    [Fact]
    public void NativeRenameOfDeletedSubfolderReturnsFalseWithoutChangingOtherFolders()
    {
        using Fixture f = new(liveWorld: true);
        f.Select();
        long folder = f.Folder("Editing");
        long other = f.Folder("Other");
        var subfolder = f.Store.AddSubfolder(90000001, folder, "Deleted");
        var unrelated = f.Store.AddSubfolder(90000001, other, "Keep");
        f.Store.DeleteSubfolder(90000001, folder, subfolder.Id);

        Assert.Equal(false, Reply(f.Call("UpdateSubfolder", [folder, subfolder.Id, "Stale rename"])));
        Assert.Equal(false, Reply(f.Call("UpdateSubfolder", [folder, unrelated.Id, "Wrong parent"])));
        Assert.Equal(unrelated, Assert.Single(f.Store.Read(90000001).Subfolders));
    }

    [Fact]
    public void NativeSharedFolderAdminSearchIncludesUnconnectedSharedFoldersAndOmitsPersonalFolders()
    {
        using Fixture f = new(liveWorld: true);
        f.Select();
        _ = f.Folder("Personal");
        var groups = f.Db.Services.GetRequiredService<IPilotAccessGroups>();
        var admin = groups.Create(90000001, "Admins", "");
        var shared = f.Store.AddSharedFolder(90000001, "Shared", "", new(admin.Id, null, null, null));
        f.Store.SetFolderState(90000001, shared.Id, false, false);

        var rows = Assert.IsType<List<object?>>(Reply(f.Call("SearchFoldersWithAdminAccess", [])));
        Assert.Equal(shared.Id, Fields(Assert.Single(rows))["folderID"]);
    }

    [Fact]
    public void NativeFolderLinkConnectsAnInactiveFolderWhenItsActiveSlotsAreFull()
    {
        using Fixture f = new(liveWorld: true);
        f.Select();
        var groups = f.Db.Services.GetRequiredService<IPilotAccessGroups>();
        var admin = groups.Create(90000002, "Admins", "");
        var view = groups.Create(90000002, "Viewers", "");
        groups.ChangeMembers(90000002, view.Id, [new(90000001, AccessGroupRole.Member)]);
        long[] folders = new long[BookmarkRules.MaximumActiveSharedFolders + 1];
        for (int i = 0; i < folders.Length; i++)
        {
            var folder = f.Store.AddSharedFolder(90000002, $"Shared {i}", "", new(admin.Id, null, null, view.Id));
            folders[i] = folder.Id;
            f.Store.SetFolderState(90000002, folder.Id, false);
            if (i < BookmarkRules.MaximumActiveSharedFolders)
            {
                f.Store.SetFolderState(90000001, folder.Id, true);
            }
        }

        long extra = folders[^1];
        var connected = BlueRead.Tuple(Reply(f.Call("AddToKnownFolders", [extra, true])), 3);
        Assert.Equal(false, Fields(connected[0])["isActive"]);
        Assert.Empty(Assert.IsType<List<object?>>(connected[1]));
        var saved = f.Store.Folder(90000001, extra);
        Assert.True(saved.IsKnown);
        Assert.False(saved.IsActive);
        Assert.IsType<PilotCallResult.Failure>(f.Call("UpdateKnownFolderState", [extra, true]));
        f.Store.SetFolderState(90000001, folders[0], false);
        var activated = BlueRead.Tuple(Reply(f.Call("UpdateKnownFolderState", [extra, true])), 3);
        Assert.Equal(true, Fields(activated[0])["isActive"]);
    }

    [Fact]
    public void SharedBookmarkNavigationEnforcesTheExactDelayAndCurrentAccessAfterGrantRevocation()
    {
        using Fixture f = new();
        f.Select(true);
        var groups = f.Db.Services.GetRequiredService<IPilotAccessGroups>();
        var admin = groups.Create(90000002, "Admins", "");
        var view = groups.Create(90000002, "Viewers", "");
        groups.ChangeMembers(90000002, view.Id, [new(90000001, AccessGroupRole.Member)]);
        var folder = f.Store.AddSharedFolder(90000002, "Shared", "", new(admin.Id, null, null, view.Id));
        f.Store.SetFolderState(90000001, folder.Id, true);
        var target = f.Store.Create(
            90000002,
            new(null, BookmarkRules.SolarSystemTypeId, f.Context.Pilot.SystemId, Fixture.Start + new SpacePosition(1_000_000_000, 0, 0)),
            folder.Id,
            null,
            new("Shared point", ""),
            BookmarkExpiry.Never
        );
        f.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Failure>(Warp());
        Assert.False(f.Context.Flight.Moving);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Null(Reply(Warp()));
        Assert.True(f.Context.Flight.PreparingWarp);
        Assert.Null(Reply(f.Call("CmdStop", [], "beyonce")));
        groups.ChangeMembers(90000002, view.Id, [new(90000001, AccessGroupRole.Excluded)]);
        Assert.IsType<PilotCallResult.Failure>(Warp());
        Assert.IsType<PilotCallResult.Failure>(f.Call("CmdAlignTo", [], "beyonce", new() { ["dstID"] = null, ["bookmarkID"] = target.Id }));
        Assert.False(f.Context.Flight.Moving);

        PilotCallResult Warp() => f.Call("CmdWarpToStuff", ["bookmark", target.Id], "beyonce");
    }
}
