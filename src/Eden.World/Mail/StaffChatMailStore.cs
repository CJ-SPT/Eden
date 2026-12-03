using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Mail;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Mail;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Mail;

[Injectable]
internal sealed class StaffChatMailStore(WorldDatabase database, TimeProvider clock) : IStaffChatMail
{
    private const string Subject = "Staff chat reminder";

    public long? SendReminder(long moderatorId, long recipientId, ChatRoom room)
    {
        if (room is not { Kind: ChatRoomKind.Private, Id: > 0 } || LiveWorld.Find(database.Path) is null)
        {
            return null;
        }
        using var transaction = new WorldActionScope(database, TransactionParticipants.None);
        var world = transaction.World;
        if (!world.PilotExists(recipientId) || world.Set<SavedCharacterDeletion>().Find(recipientId)?.DeletedAt is not null)
        {
            return null;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        long cutoff = now - TimeSpan.TicksPerMinute;
        string channelName = "private_" + room.Id.ToString(CultureInfo.InvariantCulture);
        string body = $"An Eden moderator would like to speak with you.<br>Requested channel: {channelName}";
        string recipients = JsonSerializer.Serialize(new[] { recipientId });
        var prior = world.Filter<SavedMail>(mail => mail.SenderId == moderatorId && mail.SentAt > cutoff);
        var duplicate = prior
            .Where(mail => mail.Subject == Subject && mail.Body == body && mail.RecipientsJson == recipients)
            .AsEnumerable()
            .FirstOrDefault(mail => world.Set<SavedMailEntry>().Find(recipientId, mail.Id)?.Status.HasFlag(MailStatus.Automated) == true);
        if (duplicate is not null)
        {
            return duplicate.Id;
        }
        if (prior.Count() >= MailRules.MaximumPerMinute)
        {
            throw new InvalidDataException("You may send at most five messages per minute.");
        }
        MailDraft draft = new([recipientId], Subject, body, null, null);
        long messageId = PilotMailStore.Deliver(world, new(moderatorId, null, draft, [recipientId], now, Automated: true), Guid.Empty);
        transaction.Commit();
        return messageId;
    }
}
