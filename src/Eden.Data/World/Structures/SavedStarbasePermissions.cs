using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

public sealed class SavedStarbasePermissions
{
    public long TowerId { get; set; }
    public StarbaseAccessLevel Anchor { get; set; }
    public StarbaseAccessLevel Unanchor { get; set; }
    public StarbaseAccessLevel Online { get; set; }
    public StarbaseAccessLevel Offline { get; set; }
    public StarbaseAccessLevel ReadOrDeposit { get; set; }
    public StarbaseAccessLevel Withdraw { get; set; }

    public StarbasePermissions Snapshot() => new(Anchor, Unanchor, Online, Offline, ReadOrDeposit, Withdraw);

    public void Apply(StarbasePermissions permissions) =>
        (Anchor, Unanchor, Online, Offline, ReadOrDeposit, Withdraw) = (
            permissions.Anchor,
            permissions.Unanchor,
            permissions.Online,
            permissions.Offline,
            permissions.ReadOrDeposit,
            permissions.Withdraw
        );
}
