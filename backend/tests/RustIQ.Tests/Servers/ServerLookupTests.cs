using RustIQ.Application.Servers;
using RustIQ.Domain.Servers;
using RustIQ.Tests.TestDoubles;

namespace RustIQ.Tests.Servers;

public sealed class ServerLookupTests
{
    [Fact]
    public void TryParse_ReadsIdsAndAddresses()
    {
        Assert.True(ServerLookupRequest.TryParse(" 123, 456,123 ", "1.2.3.4:28015, Rust.Example.com:28017", out var request, out _));

        Assert.Equal([123L, 456L], request.BattleMetricsIds);
        Assert.Equal(
            [new ServerGameAddress("1.2.3.4", 28015), new ServerGameAddress("rust.example.com", 28017)],
            request.Addresses);
    }

    [Fact]
    public void TryParse_KeepsIpv6HostsWithoutBrackets()
    {
        Assert.True(ServerLookupRequest.TryParse(null, "[2001:db8::1]:28015", out var request, out _));

        var address = Assert.Single(request.Addresses);
        Assert.Equal("2001:db8::1", address.Host);
        Assert.Equal("[2001:db8::1]:28015", address.Key);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("abc", null)]
    [InlineData("-5", null)]
    [InlineData("0", null)]
    [InlineData(null, "1.2.3.4")]
    [InlineData(null, "1.2.3.4:0")]
    [InlineData(null, "1.2.3.4:70000")]
    [InlineData(null, "2001:db8::1:28015")]
    [InlineData(null, "<script>:28015")]
    public void TryParse_RefusesMalformedValues(string? battleMetricsIds, string? addresses)
    {
        Assert.False(ServerLookupRequest.TryParse(battleMetricsIds, addresses, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void TryParse_RefusesMoreThanTheMaximum()
    {
        var ids = string.Join(',', Enumerable.Range(1, ServerLookupRequest.MaxItems));

        Assert.False(ServerLookupRequest.TryParse(ids, "1.2.3.4:28015", out _, out _));
        Assert.True(ServerLookupRequest.TryParse(ids, null, out _, out _));
    }

    [Fact]
    public async Task LookupAsync_MatchesByBattleMetricsIdAndByGameAddress()
    {
        var repository = new InMemoryServerRepository();
        var byId = CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28016, battleMetricsId: 123);
        var byAddress = CreateServer("10.0.0.2", gamePort: 28015, queryPort: 28016, battleMetricsId: null);
        var otherPortOnSameHost = CreateServer("10.0.0.2", gamePort: 28025, queryPort: 28026, battleMetricsId: null);
        repository.Servers.AddRange([byId, byAddress, otherPortOnSameHost]);
        var service = new ServerReadService(repository);

        var result = await LookupAsync(service, "123,999", "10.0.0.2:28015,10.0.0.3:28015");

        Assert.Equal(byId.Id, Assert.Single(result.ByBattleMetricsId, pair => pair.Key == "123").Value.Id);
        Assert.Equal(byAddress.Id, Assert.Single(result.ByAddress, pair => pair.Key == "10.0.0.2:28015").Value.Id);

        // Values with no match are left out rather than answered with null.
        Assert.DoesNotContain("999", result.ByBattleMetricsId.Keys);
        Assert.DoesNotContain("10.0.0.3:28015", result.ByAddress.Keys);
    }

    [Fact]
    public async Task LookupAsync_DoesNotMatchTheQueryPort()
    {
        var repository = new InMemoryServerRepository();
        repository.Servers.Add(CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28016, battleMetricsId: null));
        var service = new ServerReadService(repository);

        var result = await LookupAsync(service, null, "10.0.0.1:28016");

        Assert.Empty(result.ByAddress);
    }

    [Fact]
    public async Task LookupAsync_LeavesOutServersRustIqHasNeverReached()
    {
        var repository = new InMemoryServerRepository();
        var unknown = CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28016, battleMetricsId: 123);
        unknown.Status = ServerStatus.Unknown;
        repository.Servers.Add(unknown);
        var service = new ServerReadService(repository);

        var result = await LookupAsync(service, "123", "10.0.0.1:28015");

        Assert.Empty(result.ByBattleMetricsId);
        Assert.Empty(result.ByAddress);
    }

    [Fact]
    public async Task LookupAsync_PrefersTheRowWithABattleMetricsIdWhenAnAddressHasDuplicates()
    {
        var repository = new InMemoryServerRepository();
        var withoutId = CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28016, battleMetricsId: null);
        var withId = CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28017, battleMetricsId: 123);
        repository.Servers.AddRange([withoutId, withId]);
        var service = new ServerReadService(repository);

        var result = await LookupAsync(service, null, "10.0.0.1:28015");

        Assert.Equal(withId.Id, Assert.Single(result.ByAddress).Value.Id);
    }

    [Fact]
    public async Task LookupAsync_ReturnsTheNextWipeLikeTheServerList()
    {
        var repository = new InMemoryServerRepository();
        var server = CreateServer("10.0.0.1", gamePort: 28015, queryPort: 28016, battleMetricsId: 123);
        server.NextWipeAtUtc = DateTimeOffset.UtcNow.AddHours(3);
        repository.Servers.Add(server);
        var service = new ServerReadService(repository);

        var result = await LookupAsync(service, "123", null);

        Assert.Equal(server.NextWipeAtUtc, Assert.Single(result.ByBattleMetricsId).Value.NextWipeAtUtc);
    }

    private static Task<ServerLookupDto> LookupAsync(ServerReadService service, string? ids, string? addresses)
    {
        Assert.True(ServerLookupRequest.TryParse(ids, addresses, out var request, out var error), error);
        return service.LookupAsync(request, CancellationToken.None);
    }

    private static Server CreateServer(string host, int gamePort, int queryPort, long? battleMetricsId)
    {
        return new Server
        {
            Id = Guid.NewGuid(),
            BattleMetricsServerId = battleMetricsId,
            Host = host,
            GamePort = gamePort,
            QueryPort = queryPort,
            Name = $"{host}:{gamePort}",
            Players = 10,
            MaxPlayers = 100,
            Status = ServerStatus.Online,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
    }
}
