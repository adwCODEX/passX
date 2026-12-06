using System.Buffers.Binary;
using System.Text;
using passX.Core.Integration;
using passX.Core.Passwords;
using passX.Core.Vault;
using Xunit;

namespace passX.Tests.Integration;

public sealed class VaultBridgeTests : IDisposable
{
    private static readonly KdfParameters FastTestKdf = new(MemorySizeKiB: 1024, Iterations: 1, DegreeOfParallelism: 1);
    private readonly string _tempDir;

    public VaultBridgeTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "passX-bridge-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class OneByteChunkStream : Stream
    {
        private readonly byte[] _data;
        private int _pos;

        public OneByteChunkStream(byte[] data) => _data = data;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _data.Length || count <= 0) return 0;
            buffer[offset] = _data[_pos++];
            return 1;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_pos >= _data.Length || buffer.Length <= 0) return ValueTask.FromResult(0);
            buffer.Span[0] = _data[_pos++];
            return ValueTask.FromResult(1);
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Framing_RoundTripsPayload_EvenAcrossOneByteReads()
    {
        byte[] payload = Encoding.UTF8.GetBytes("""{"action":"status"}""");
        using var ms = new MemoryStream();
        await NativeMessagingFraming.WriteFrameAsync(ms, payload);

        using var chunked = new OneByteChunkStream(ms.ToArray());
        byte[]? readBack = await NativeMessagingFraming.ReadFrameAsync(chunked);

        Assert.Equal(payload, readBack);
        Assert.Null(await NativeMessagingFraming.ReadFrameAsync(chunked));
    }

    [Fact]
    public async Task Framing_OversizedHeader_ThrowsInvalidDataException()
    {
        byte[] badHeader = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(badHeader, NativeMessagingFraming.MaxFrameBytes + 1);
        using var ms = new MemoryStream(badHeader);

        await Assert.ThrowsAsync<InvalidDataException>(() => NativeMessagingFraming.ReadFrameAsync(ms));
    }

    [Fact]
    public async Task BridgeHandler_WhenVaultLocked_RejectsSensitiveActions()
    {
        var handler = new VaultBridgeHandler(() => null);

        BridgeResponse status = await handler.HandleAsync(new BridgeRequest { Action = "status" });
        Assert.True(status.Ok);
        Assert.False(status.VaultUnlocked);

        BridgeResponse suggest = await handler.HandleAsync(new BridgeRequest { Action = "suggest" });
        Assert.False(suggest.Ok);
        Assert.Equal("vault_locked", suggest.ErrorCode);

        BridgeResponse save = await handler.HandleAsync(new BridgeRequest { Action = "save", Password = "secret" });
        Assert.False(save.Ok);
        Assert.Equal("vault_locked", save.ErrorCode);
    }

    [Fact]
    public async Task BridgeHandler_Suggest_UsesCapturedRulesAndManualFallback()
    {
        string path = Path.Combine(_tempDir, "bridge.passx");
        using VaultSession session = await VaultService.CreateAsync(path, "master", FastTestKdf);
        var handler = new VaultBridgeHandler(() => session);

        BridgeResponse autoRes = await handler.HandleAsync(new BridgeRequest
        {
            Action = "suggest",
            Signals = new CapturedPasswordSignals
            {
                PasswordRulesAttribute = "minlength: 12; maxlength: 18; required: upper, lower, digit;"
            }
        });

        Assert.True(autoRes.Ok);
        Assert.Equal(RuleConfidence.AutoDetected, autoRes.Confidence);
        Assert.Single(autoRes.Suggestions!);

        BridgeResponse manualRes = await handler.HandleAsync(new BridgeRequest
        {
            Action = "suggest",
            ManualPolicy = new PasswordPolicy { MinLength = 20, MaxLength = 20 }
        });

        Assert.True(manualRes.Ok);
        Assert.Equal(RuleConfidence.ManualRequired, manualRes.Confidence);
        Assert.All(manualRes.Suggestions!, s => Assert.Equal(20, s.Password.Length));
    }

    [Fact]
    public async Task BridgeHandler_SaveAndLookup_RespectsExactAndSubdomainHostBoundaries()
    {
        string path = Path.Combine(_tempDir, "lookup.passx");
        using VaultSession session = await VaultService.CreateAsync(path, "master", FastTestKdf);
        var handler = new VaultBridgeHandler(() => session);

        BridgeResponse saveRes = await handler.HandleAsync(new BridgeRequest
        {
            Action = "save",
            Title = "GitHub",
            Url = "https://github.com/signup",
            Username = "alice",
            Password = "gh-password-123!"
        });
        Assert.True(saveRes.Ok);

        BridgeResponse exactLookup = await handler.HandleAsync(new BridgeRequest
        {
            Action = "lookup",
            Origin = "https://github.com"
        });
        Assert.Single(exactLookup.Matches!);

        BridgeResponse subdomainLookup = await handler.HandleAsync(new BridgeRequest
        {
            Action = "lookup",
            Origin = "https://gist.github.com"
        });
        Assert.Single(subdomainLookup.Matches!);

        BridgeResponse lookalikeLookup = await handler.HandleAsync(new BridgeRequest
        {
            Action = "lookup",
            Origin = "https://evilgithub.com"
        });
        Assert.Empty(lookalikeLookup.Matches!);

        BridgeResponse suffixAttackLookup = await handler.HandleAsync(new BridgeRequest
        {
            Action = "lookup",
            Origin = "https://github.com.attacker.test"
        });
        Assert.Empty(suffixAttackLookup.Matches!);
    }

    [Fact]
    public async Task NamedPipeAndRawJson_RoundTripsStatusAndSuggestFromExtensionPayload()
    {
        string path = Path.Combine(_tempDir, "pipe.passx");
        using VaultSession session = await VaultService.CreateAsync(path, "master", FastTestKdf);
        var handler = new VaultBridgeHandler(() => session);

        string pipeName = "passX-test-pipe-" + Guid.NewGuid().ToString("N");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        using var server = new System.IO.Pipes.NamedPipeServerStream(
            pipeName,
            System.IO.Pipes.PipeDirection.InOut,
            1,
            System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);

        Task serverTask = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync(cts.Token);
            for (int i = 0; i < 2; i++)
            {
                byte[]? req = await NativeMessagingFraming.ReadFrameAsync(server, cts.Token);
                Assert.NotNull(req);
                byte[] resp = await handler.HandleRawJsonAsync(req!, cts.Token);
                await NativeMessagingFraming.WriteFrameAsync(server, resp, cts.Token);
            }
        }, cts.Token);

        using var client = new System.IO.Pipes.NamedPipeClientStream(
            ".",
            pipeName,
            System.IO.Pipes.PipeDirection.InOut,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);

        await client.ConnectAsync(cts.Token);

        await NativeMessagingFraming.WriteFrameAsync(client, Encoding.UTF8.GetBytes("""{"action":"status"}"""), cts.Token);
        byte[]? statusResp = await NativeMessagingFraming.ReadFrameAsync(client, cts.Token);
        Assert.Contains("\"vaultUnlocked\":true", Encoding.UTF8.GetString(statusResp!));

        const string suggestJson = """
        {
          "action": "suggest",
          "origin": "https://example.com",
          "signals": {
            "htmlMinLength": 10,
            "htmlMaxLength": null,
            "htmlPattern": null,
            "passwordRulesAttribute": null,
            "helperText": "At least 10 characters and 1 uppercase letter",
            "sourceHint": "example.com"
          }
        }
        """;
        await NativeMessagingFraming.WriteFrameAsync(client, Encoding.UTF8.GetBytes(suggestJson), cts.Token);
        byte[]? suggestResp = await NativeMessagingFraming.ReadFrameAsync(client, cts.Token);
        string suggestText = Encoding.UTF8.GetString(suggestResp!);
        Assert.Contains("\"ok\":true", suggestText);
        Assert.Contains("\"suggestions\":[", suggestText);

        await serverTask;
    }
}
