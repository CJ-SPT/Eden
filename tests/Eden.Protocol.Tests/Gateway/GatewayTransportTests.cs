using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Eden.Protocol.Gateway;
using Eden.Protocol.Tests.Alliances;
using Eden.Server.Authentication;
using Eden.Server.Gateway;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Gateway;

public sealed class GatewayTransportTests
{
    [Fact]
    public void AuthoritativeContextMatchesPinnedClientFieldNumbers()
    {
        var context = new AuthoritativeContext
        {
            Tenant = "eden-local",
            AuthenticatedUser = new() { Sequential = 1000001 },
            Identity = new() { Character = new() { Sequential = 90000003 } },
        };

        Assert.Equal("1A0A6564656E2D6C6F63616C2A0408C1843D52070A05088395F52A", Convert.ToHexString(context.ToByteArray()));
    }

    [Theory]
    [InlineData("Requests/Send")]
    [InlineData("Notices/Consume")]
    [InlineData("Events/Publish")]
    public async Task ShutdownCompletesWithAnOpenClientStream(string method)
    {
        using TestWorld world = new();
        await using var app = LocalGateway.Create(world.Services.GetRequiredService<GatewayRequests>(), new() { GatewayPort = 0 });
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
        await app.StartAsync(timeout.Token);
        using OpenStreamContent body = new();
        using HttpClient client = new(new SocketsHttpHandler { UseProxy = false });
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(new Uri(Assert.Single(app.Urls)), "/eve_public.gateway." + method))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = body,
        };
        request.Content.Headers.ContentType = new("application/grpc");
        request.Headers.TE.ParseAdd("trailers");
        Task? stopping = null;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            stopping = app.StopAsync(timeout.Token);
            // The client deliberately keeps uploading. Shutdown must not wait for the host's 30-second deadline.
            await stopping.WaitAsync(TimeSpan.FromSeconds(5), timeout.Token);
        }
        finally
        {
            await timeout.CancelAsync();
            body.Complete();
            client.Dispose();
            await (stopping ?? app.StopAsync(timeout.Token)).ConfigureAwait(
                ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext
            );
        }
    }

    private sealed class OpenStreamContent : HttpContent
    {
        private readonly TaskCompletionSource _complete = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal void Complete() => _complete.TrySetResult();

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            // Flush an uncompressed, empty protobuf message, then keep the duplex request open.
            await stream.WriteAsync(new byte[5]);
            await stream.FlushAsync();
            await _complete.Task;
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task RelayedCleartextHttp2HeadersReachTheTlsGateway()
    {
        using TestWorld world = new();
        using var key = RSA.Create(2048);
        CertificateRequest certificateRequest = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        string certificatePath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(certificatePath, certificate.Export(X509ContentType.Pfx));
            await using var app = LocalGateway.Create(
                world.Services.GetRequiredService<GatewayRequests>(),
                new() { CertificatePath = certificatePath, GatewayPort = 0 }
            );
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
            await app.StartAsync(timeout.Token);
            using SocketsHttpHandler relay = new()
            {
                UseProxy = false,
                ConnectCallback = async (context, cancellation) =>
                {
                    Socket socket = new(SocketType.Stream, ProtocolType.Tcp);
                    SslStream? tls = null;
                    try
                    {
                        await socket.ConnectAsync(context.DnsEndPoint, cancellation);
                        tls = new(new NetworkStream(socket, ownsSocket: true));
                        await tls.AuthenticateAsClientAsync(
                            new SslClientAuthenticationOptions
                            {
                                TargetHost = "localhost",
                                ApplicationProtocols = [SslApplicationProtocol.Http2],
                                RemoteCertificateValidationCallback = (_, presented, _, _) =>
                                    presented?.GetCertHashString() == certificate.Thumbprint,
                            },
                            cancellation
                        );
                        return tls;
                    }
                    catch
                    {
                        if (tls is null)
                        {
                            socket.Dispose();
                        }
                        else
                        {
                            await tls.DisposeAsync();
                        }
                        throw;
                    }
                },
            };
            using HttpClient client = new(relay);
            var endpoint = new UriBuilder(Assert.Single(app.Urls)) { Scheme = "http", Path = "/eve_public.gateway.Requests/Send" };
            const string activityApi = "type.googleapis.com/eve_public.sovereignty.mercenaryden.activity.api.";
            Request message = new()
            {
                CorrelationUuid = ByteString.CopyFrom(Guid.NewGuid().ToByteArray()),
                Payload = new Any { TypeUrl = activityApi + "GetAllRequest" },
            };
            byte[] frame = new byte[5 + message.CalculateSize()];
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), frame.Length - 5);
            message.ToByteArray().CopyTo(frame, 5);
            using HttpRequestMessage request = new(HttpMethod.Post, endpoint.Uri)
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Content = new ByteArrayContent(frame),
            };
            request.Content.Headers.ContentType = new("application/grpc");
            request.Headers.TE.ParseAdd("trailers");
            using var httpReply = await client.SendAsync(request, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, httpReply.StatusCode);
            byte[] responseFrame = await httpReply.Content.ReadAsByteArrayAsync(timeout.Token);
            Assert.Equal(0, responseFrame[0]);
            Assert.Equal(responseFrame.Length - 5, BinaryPrimitives.ReadInt32BigEndian(responseFrame.AsSpan(1)));
            var response = Response.Parser.ParseFrom(responseFrame.AsSpan(5));
            Assert.Equal(200u, response.StatusCode);
            Assert.Equal(message.CorrelationUuid, response.CorrelationUuid);
            Assert.Equal(activityApi + "GetAllResponse", response.Payload.TypeUrl);
            Assert.Empty(response.Payload.Value);
        }
        finally
        {
            File.Delete(certificatePath);
        }
    }

    [Fact]
    public async Task LocalDevelopmentGatewayUsesBearerAccountForGoalAccess()
    {
        using TestWorld world = new(liveWorld: true);
        _ = AllianceCreationTests.Corporation(world);
        var identity = world.Services.GetRequiredService<DevelopmentIdentity>();
        const string ticket = "gateway-transport-session-ticket";
        const string token =
            "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9."
            + "eyJ0aWVyIjoiZGV2IiwicmVnaW9uIjoibG9jYWwiLCJzdWIiOiJVU0VSOkVWRToxMDAwMDAxIiwidGVuYW50IjoiZWRlbi1sb2NhbCJ9."
            + "7bRG_AH2XxjUQ9ZAH-J6hRx-kTvFZsQivwyN-f0ujms";
        using var gatewayAccess = identity.OpenGatewayAccess(ticket, 1000001);
        await using var app = LocalGateway.Create(
            world.Services.GetRequiredService<GatewayRequests>(),
            new() { GatewayPort = 0 },
            identity
        );
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
        await app.StartAsync(timeout.Token);

        Request CreateRequest(long userId, bool includeActivePilot = true, string name = "Transport goal") =>
            new()
            {
                AuthoritativeContext = new()
                {
                    Tenant = "eden-local",
                    AuthenticatedUser = new() { Sequential = userId },
                    Identity = includeActivePilot
                        ? new() { Character = new() { Sequential = checked((uint)AllianceCreationTests.Ceo) } }
                        : null,
                },
                Payload = Any.Pack(
                    new Eden.Protocol.Gateway.Goals.CreateRequest
                    {
                        Name = name,
                        Description = "Created through the authenticated gateway stream.",
                        DesiredProgress = 100,
                        ContributionConfiguration = ByteString.CopyFrom(0x0a, 0x01, 0x01),
                        NoExpiry = true,
                        Unlimited = true,
                        ContributionUnlimited = true,
                        Default = true,
                        Career = 2,
                    }
                ),
            };

        byte[] Frame(Request message)
        {
            byte[] payload = message.ToByteArray();
            byte[] frame = new byte[5 + payload.Length];
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), payload.Length);
            payload.CopyTo(frame, 5);
            return frame;
        }

        Request[] requests =
        [
            CreateRequest(1000001),
            CreateRequest(1000002, name: "Bearer account is authoritative"),
            CreateRequest(1000001, includeActivePilot: false),
        ];
        byte[] body = requests.SelectMany(Frame).ToArray();
        using HttpClient client = new(new SocketsHttpHandler { UseProxy = false });
        using HttpRequestMessage httpRequest = new(
            HttpMethod.Post,
            new Uri(new Uri(Assert.Single(app.Urls)), "/eve_public.gateway.Requests/Send")
        )
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(body),
        };
        httpRequest.Content.Headers.ContentType = new("application/grpc");
        httpRequest.Headers.TE.ParseAdd("trailers");
        httpRequest.Headers.TryAddWithoutValidation("Authorization", token);

        using var httpResponse = await client.SendAsync(httpRequest, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
        byte[] responseBody = await httpResponse.Content.ReadAsByteArrayAsync(timeout.Token);
        List<Response> responses = [];
        for (int offset = 0; offset < responseBody.Length; )
        {
            Assert.Equal(0, responseBody[offset]);
            int length = BinaryPrimitives.ReadInt32BigEndian(responseBody.AsSpan(offset + 1, 4));
            responses.Add(Response.Parser.ParseFrom(responseBody.AsSpan(offset + 5, length)));
            offset += 5 + length;
        }

        Assert.Collection(
            responses,
            response => Assert.Equal(200u, response.StatusCode),
            response => Assert.Equal(200u, response.StatusCode),
            response =>
            {
                Assert.Equal(401u, response.StatusCode);
                Assert.Equal("The request is missing its active character identity.", response.StatusMessage);
            }
        );

        using HttpRequestMessage localRequest = new(
            HttpMethod.Post,
            new Uri(new Uri(Assert.Single(app.Urls)), "/eve_public.gateway.Requests/Send")
        )
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(Frame(CreateRequest(1000001, name: "Loopback session goal"))),
        };
        localRequest.Content.Headers.ContentType = new("application/grpc");
        localRequest.Headers.TE.ParseAdd("trailers");
        localRequest.Headers.TryAddWithoutValidation("Authorization", token);
        using var localResponse = await client.SendAsync(localRequest, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, localResponse.StatusCode);
        byte[] localBody = await localResponse.Content.ReadAsByteArrayAsync(timeout.Token);
        Assert.Equal(0, localBody[0]);
        int localLength = BinaryPrimitives.ReadInt32BigEndian(localBody.AsSpan(1, 4));
        Response localResult = Response.Parser.ParseFrom(localBody.AsSpan(5, localLength));
        Assert.Equal(200u, localResult.StatusCode);

        using HttpRequestMessage uncredentialedRequest = new(
            HttpMethod.Post,
            new Uri(new Uri(Assert.Single(app.Urls)), "/eve_public.gateway.Requests/Send")
        )
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(Frame(CreateRequest(1000001, name: "Context without credential"))),
        };
        uncredentialedRequest.Content.Headers.ContentType = new("application/grpc");
        uncredentialedRequest.Headers.TE.ParseAdd("trailers");
        using var uncredentialedResponse = await client.SendAsync(uncredentialedRequest, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, uncredentialedResponse.StatusCode);
        byte[] uncredentialedBody = await uncredentialedResponse.Content.ReadAsByteArrayAsync(timeout.Token);
        int uncredentialedLength = BinaryPrimitives.ReadInt32BigEndian(uncredentialedBody.AsSpan(1, 4));
        Response uncredentialedResult = Response.Parser.ParseFrom(uncredentialedBody.AsSpan(5, uncredentialedLength));
        Assert.Equal(401u, uncredentialedResult.StatusCode);
        Assert.Equal("The gateway request did not include authorization metadata.", uncredentialedResult.StatusMessage);

        using OpenStreamContent noticeBody = new();
        using HttpRequestMessage noticeRequest = new(
            HttpMethod.Post,
            new Uri(new Uri(Assert.Single(app.Urls)), "/eve_public.gateway.Notices/Consume")
        )
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = noticeBody,
        };
        noticeRequest.Content.Headers.ContentType = new("application/grpc");
        noticeRequest.Headers.TE.ParseAdd("trailers");
        noticeRequest.Headers.TryAddWithoutValidation("Authorization", token);
        try
        {
            using var noticeResponse = await client.SendAsync(noticeRequest, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, noticeResponse.StatusCode);
            await using Stream noticeStream = await noticeResponse.Content.ReadAsStreamAsync(timeout.Token);
            byte[] noticeHeader = new byte[5];
            await noticeStream.ReadExactlyAsync(noticeHeader, timeout.Token);
            Assert.Equal(0, noticeHeader[0]);
            int noticeLength = BinaryPrimitives.ReadInt32BigEndian(noticeHeader.AsSpan(1));
            byte[] noticeBytes = new byte[noticeLength];
            await noticeStream.ReadExactlyAsync(noticeBytes, timeout.Token);
            Notice notice = Notice.Parser.ParseFrom(noticeBytes);
            Assert.Equal(AllianceCreationTests.Ceo, notice.TargetGroup.Character);
            var createdNotice = notice.Payload.Unpack<Eden.Protocol.Gateway.Goals.CreatedNotice>();
            Assert.Equal("Transport goal", createdNotice.Goal.UserInputName);
        }
        finally
        {
            noticeBody.Complete();
        }
    }
}
