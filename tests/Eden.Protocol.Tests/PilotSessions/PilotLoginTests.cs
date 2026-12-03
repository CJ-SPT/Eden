using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Eden.Gameplay.Configuration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class PilotLoginTests
{
    private sealed class FixtureIdentity(RSA key) : ILoginIdentity
    {
        public RSA Key => key;

        public ValueTask<long?> ValidateTicketAsync(string ticket, CancellationToken cancellationToken) =>
            ValueTask.FromResult<long?>(ticket == "fixture" ? 1000001 : null);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 2.5)]
    public async Task RequiresBothLocalTicketAndChallengeProof(bool validTicket, decimal trainingSpeed)
    {
        // Cold seed preparation is unrelated to the five-second wire exchange.
        using TestWorld world = new();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        using RSA key = RSA.Create(2048);
        using Aes aes = Aes.Create();
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        using TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using TcpClient server = await listener.AcceptTcpClientAsync(timeout.Token);
        NetworkStream wire = client.GetStream();
        List<string> messages = [];
        using var scope = world.Services.CreateScope();
        PilotLogin login = new(
            new FixtureIdentity(key),
            scope.ServiceProvider.GetRequiredService<IPilotSession>(),
            tuning: new FixtureTrainingTuning(trainingSpeed)
        );
        byte[] request = BlueMarshal.Encode(new object?[] { null, "VK", Array.Empty<byte>() });
        Task exchange = login.RunAsync(server.GetStream(), request, messages.Add, timeout.Token);
        Dictionary<string, object?> keys = new()
        {
            ["crypting_sessionkey"] = key.Encrypt(aes.Key, RSAEncryptionPadding.Pkcs1),
            ["crypting_sessioniv"] = key.Encrypt(aes.IV, RSAEncryptionPadding.Pkcs1),
        };
        await PacketStream.WriteAsync(wire, BlueMarshal.Encode(new object?[] { "test", keys }), timeout.Token);
        Assert.Equal("OK CC", BlueMarshal.Text(BlueMarshal.Decode(await PacketStream.ReadAsync(wire, timeout.Token))));
        EncryptedPackets encrypted = new(wire, aes, timeout.Token);

        byte[] challenge = RandomNumberGenerator.GetBytes(64);
        var credentials = new Dictionary<string, object?> { ["user_sso_token"] = validTicket ? "fixture" : "invalid" };
        await SendEncrypted(new object?[] { challenge, credentials });
        if (validTicket)
        {
            Assert.Equal(2L, await encrypted.ReadAsync());
            object?[] reply = BlueRead.Tuple(await encrypted.ReadAsync(), 4);
            var settings = BlueRead.Fields(BlueRead.Fields(reply[3])["config_vals"]);
            Assert.Equal(1L, settings["hide_player_bounties"]);
            object?[] signed = BlueRead.Tuple(reply[1], 2);
            Assert.Equal(LoginClient.For(new(), trainingSpeed), BlueRead.Bytes(signed[0]));
            byte[] digest = SHA256.HashData(BlueMarshal.Encode(new object?[] { signed[0] }));
            Assert.True(key.VerifyData(digest, BlueRead.Bytes(signed[1]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            await SendEncrypted(new object?[] { new byte[32], "", null });
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => exchange);
        Assert.DoesNotContain(messages, line => line.StartsWith("Authenticated", StringComparison.Ordinal));

        async Task SendEncrypted(object? value)
        {
            await PacketStream.WriteAsync(wire, aes.EncryptCbc(BlueMarshal.Encode(value), aes.IV), timeout.Token);
        }
    }

    [Theory]
    [InlineData("FR", "FR", null, "FR")]
    [InlineData(null, "EN", "DE", "DE")]
    [InlineData("unsupported", "EN", null, "EN")]
    public async Task NegotiatedLanguageAppearsInEncryptedHandshakeAndInitialAccountNotification(
        string? loginLanguage,
        string handshakeLanguage,
        string? sessionLanguage,
        string initialLanguage
    )
    {
        using TestWorld world = new();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        using RSA key = RSA.Create(2048);
        using Aes aes = Aes.Create();
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        using TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using TcpClient server = await listener.AcceptTcpClientAsync(timeout.Token);
        using NetworkStream wire = client.GetStream();
        using var scope = world.Services.CreateScope();
        PilotLogin login = new(new FixtureIdentity(key), scope.ServiceProvider.GetRequiredService<IPilotSession>());
        byte[] request = BlueMarshal.Encode(new object?[] { null, "VK", Array.Empty<byte>() });
        Task exchange = login.RunAsync(server.GetStream(), request, _ => { }, timeout.Token);
        Dictionary<string, object?> keys = new()
        {
            ["crypting_sessionkey"] = key.Encrypt(aes.Key, RSAEncryptionPadding.Pkcs1),
            ["crypting_sessioniv"] = key.Encrypt(aes.IV, RSAEncryptionPadding.Pkcs1),
        };
        await PacketStream.WriteAsync(wire, BlueMarshal.Encode(new object?[] { "test", keys }), timeout.Token);
        Assert.Equal("OK CC", BlueMarshal.Text(BlueMarshal.Decode(await PacketStream.ReadAsync(wire, timeout.Token))));

        EncryptedPackets encrypted = new(wire, aes, timeout.Token);
        Dictionary<string, object?> credentials = new() { ["user_sso_token"] = "fixture" };
        if (loginLanguage is not null)
        {
            credentials["user_languageid"] = loginLanguage;
        }
        await encrypted.WriteAsync(new object?[] { RandomNumberGenerator.GetBytes(64), credentials });
        Assert.Equal(2L, await encrypted.ReadAsync());
        var challenge = BlueRead.Tuple(await encrypted.ReadAsync(), 4);
        byte[] proof = PilotLoginWire.HashArgument(BlueRead.Bytes(challenge[0]));
        await encrypted.WriteAsync(new object?[] { proof, "", null });

        var handshake = BlueRead.Fields(await encrypted.ReadAsync());
        Assert.Equal(handshakeLanguage, BlueRead.Text(BlueRead.Fields(handshake["session_init"])["languageID"]));
        if (sessionLanguage is not null)
        {
            await encrypted.WriteAsync(PilotServicesTests.Request("authentication", "SetLanguageID", [sessionLanguage]));
            var changed = Assert.IsType<BlueInstance>(await encrypted.ReadAsync());
            Assert.Equal(PilotSessionWire.PacketNamespace + "CallRsp", changed.Name);
            var reply = BlueRead.Tuple(BlueRead.Tuple(changed.State, 14)[4], 1);
            Assert.Null(BlueMarshal.Decode(BlueRead.Bytes(reply[0])));
        }

        await encrypted.WriteAsync(PilotServicesTests.Request("machoNet", "GetServiceInfo", []));
        var serviceInfo = Assert.IsType<BlueInstance>(await encrypted.ReadAsync());
        Assert.Equal(PilotSessionWire.PacketNamespace + "CallRsp", serviceInfo.Name);
        var initial = Assert.IsType<BlueInstance>(await encrypted.ReadAsync());
        Assert.Equal(PilotSessionWire.PacketNamespace + "SessionInitialStateNotification", initial.Name);
        var account = BlueRead.Tuple(BlueRead.Tuple(initial.State, 14)[4], 3);
        Assert.Equal(handshake["clientID"], account[0]);
        Assert.Equal(initialLanguage, BlueRead.Text(BlueRead.Fields(account[2])["languageID"]));
        client.Client.Shutdown(SocketShutdown.Send);
        await Assert.ThrowsAsync<EndOfStreamException>(() => exchange);
    }

    private sealed record FixtureTrainingTuning(decimal Speed) : IWorldTuning
    {
        public WorldSettings Settings { get; } = new() { Progression = new(TrainingSpeedMultiplier: Speed) };
    }
}
