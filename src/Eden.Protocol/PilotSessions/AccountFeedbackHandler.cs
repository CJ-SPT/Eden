using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class AccountFeedbackHandler(IAccountFeedback feedback) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        try
        {
            return (service, method) switch
            {
                ("userSvc", "CastUpvote") when arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 } => Record(
                    context,
                    new(true)
                ),
                ("userSvc", "CastDownvote") when arguments is object?[] args && keywords is not { Count: > 0 } => args switch
                {
                    [] => Record(context, new(false)),
                    [var text] => Record(context, new(false, BlueRead.Text(text))),
                    _ => new PilotCallResult.Failure("Send at most one feedback comment."),
                },
                ("userSvc", "CastUpvote" or "CastDownvote") => new PilotCallResult.Failure("Invalid account feedback request."),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Record(PilotCallContext context, AccountFeedbackVote vote)
    {
        feedback.Record(context.AccountId, vote);
        return true;
    }
}
