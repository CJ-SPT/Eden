using System.Security.Cryptography;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Scoped)]
public sealed class PilotLogin(
    ILoginIdentity identity,
    IPilotSession session,
    SessionDiagnostics? diagnostics = null,
    IWorldTuning? tuning = null,
    PlayerBountyOptions? bounties = null,
    EncounterSurveillanceOptions? ess = null,
    ChatWordPolicy? wordPolicy = null,
    TournamentHostOptions? tournament = null,
    MissionDialogStyleSession? missionDialogStyle = null,
    ClientHudDiagnosticsOptions? hudDiagnostics = null,
    ClientInformationDiagnosticsOptions? informationDiagnostics = null,
    IGroupedLogins? groupedLogins = null
)
{
    private static long s_nextClientId = DateTime.UtcNow.Ticks;
    internal const long PlayerRole = 1L << 61;
    internal const int NodeId = 10001;

    public async Task RunAsync(
        Stream stream,
        byte[] firstCommand,
        Action<string> report,
        CancellationToken cancellationToken,
        Action<long>? authenticated = null
    )
    {
        PilotLoginWire.ValidateCommand(firstCommand);

        var exchange = LoginKeyExchange.Read(BlueMarshal.Decode(await PacketStream.ReadAsync(stream, cancellationToken)));
        RSA key = identity.Key;
        using Aes aes = Aes.Create();
        aes.Key = key.Decrypt(exchange.SessionKey, RSAEncryptionPadding.Pkcs1);
        aes.IV = key.Decrypt(exchange.SessionIv, RSAEncryptionPadding.Pkcs1);
        await PacketStream.WriteAsync(stream, BlueMarshal.Encode("OK CC"), cancellationToken);
        report("Negotiated encrypted login transport.");

        EncryptedPackets packets = new(stream, aes, cancellationToken);
        var credentials = LoginCredentials.Read(await packets.ReadAsync());
        if (await identity.ValidateTicketAsync(credentials.Ticket, cancellationToken) is not long accountId)
        {
            throw new InvalidDataException("Invalid or expired local login ticket.");
        }

        await packets.WriteAsync(2);
        byte[] challenge = RandomNumberGenerator.GetBytes(64);
        // Install native UI compatibility adapters before the roster opens.
        // The signed expression returns no settings or other client data.
        var settings = tuning?.Settings ?? new();
        byte[] expression = LoginClient.For(
            settings.PlanetaryIndustry,
            settings.Progression.TrainingSpeedMultiplier,
            informationDiagnostics?.Accounts.Contains(accountId) == true
        );
        byte[] signature = key.SignData(PilotLoginWire.HashArgument(expression), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        await packets.WriteAsync(
            new LoginChallenge(
                challenge,
                new SignedSettings(expression, signature),
                PilotLoginWire.HashArgument(credentials.Challenge),
                bounties?.Enabled == true,
                ess?.Enabled == true,
                wordPolicy,
                ess?.ReserveEnabled == true,
                missionDialogStyle?.InitialStyle
            )
        );
        var proof = LoginProof.Read(await packets.ReadAsync());
        if (!CryptographicOperations.FixedTimeEquals(proof.ResponseHash, PilotLoginWire.HashArgument(challenge)))
        {
            throw new InvalidDataException("Client challenge response mismatch.");
        }

        authenticated?.Invoke(accountId);
        using var gatewayAccess = identity.OpenGatewayAccess(credentials.Ticket, accountId);
        long clientId = Interlocked.Increment(ref s_nextClientId);
        await packets.WriteAsync(
            new LoginSession(
                accountId,
                clientId,
                PilotRoleWire.Advertise(identity.ReadRoles(accountId), tournament?.IsReferee(accountId) == true),
                credentials.LanguageId,
                groupedLogins?.Challenge(accountId, clientId) ?? ""
            )
        );
        (diagnostics?.Information ?? report)($"Authenticated account {accountId}; session {clientId} established.");

        var signedSettings = ClientHudSettingsCode.Sign(key, hudDiagnostics?.Accounts.Contains(accountId) == true);
        await session.RunAsync(
            packets.ReadAsync,
            packets.WriteAsync,
            report,
            accountId,
            clientId,
            signedSettings,
            cancellationToken,
            credentials.LanguageId
        );
    }
}
