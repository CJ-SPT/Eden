namespace Eden.Infrastructure.Operations;

public interface IGroupedLogins
{
    string Challenge(long accountId, long sessionId);
    bool Check(long accountId, long sessionId, string challenge);
    bool Admit(long accountId, long sessionId);
}
