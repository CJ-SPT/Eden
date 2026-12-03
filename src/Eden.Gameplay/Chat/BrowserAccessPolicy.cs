namespace Eden.Gameplay.Chat;

public sealed record BrowserAccessPolicy
{
    public const string BlankPage = "about:blank";

    public bool LockedDown { get; }
    public string HomePage { get; }

    private BrowserAccessPolicy(bool lockedDown, string homePage)
    {
        LockedDown = lockedDown;
        HomePage = homePage;
    }

    public static BrowserAccessPolicy Read(bool lockedDown, string? homePage)
    {
        if (lockedDown || string.IsNullOrWhiteSpace(homePage) || homePage == BlankPage)
        {
            return new(lockedDown, BlankPage);
        }
        if (
            !Uri.TryCreate(homePage, UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https")
            || address.Host.Length == 0
            || address.UserInfo.Length > 0
            || homePage.Any(char.IsControl)
        )
        {
            throw new InvalidDataException("The browser home page must be an HTTP or HTTPS address without credentials.");
        }
        return new(false, address.AbsoluteUri);
    }
}
