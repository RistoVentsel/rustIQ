using RustIQ.Infrastructure.Servers;

namespace RustIQ.Tests.Servers;

public sealed class ServerRankingCandidateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PickOneServerPerAddress_KeepsOneServerPerAddress()
    {
        var first = Guid.NewGuid();
        var duplicate = Guid.NewGuid();
        var other = Guid.NewGuid();

        var ids = ServerRepository.PickOneServerPerAddress(
        [
            Candidate(first, "Play.Example.com", 28015, updatedAtUtc: Now),
            Candidate(duplicate, " play.example.com ", 28015, updatedAtUtc: Now.AddMinutes(-5)),
            Candidate(other, "play.example.com", 28017, updatedAtUtc: Now)
        ]);

        Assert.Equal(2, ids.Length);
        Assert.Contains(first, ids);
        Assert.Contains(other, ids);
    }

    [Fact]
    public void PickOneServerPerAddress_PrefersBattleMetricsLinkThenSourceThenFreshness()
    {
        var fresh = Guid.NewGuid();
        var battleMetricsSource = Guid.NewGuid();
        var linked = Guid.NewGuid();

        var linkedWins = ServerRepository.PickOneServerPerAddress(
        [
            Candidate(fresh, "a.example.com", 28015, updatedAtUtc: Now),
            Candidate(battleMetricsSource, "a.example.com", 28015, fromBattleMetrics: true, updatedAtUtc: Now.AddHours(-1)),
            Candidate(linked, "a.example.com", 28015, linked: true, updatedAtUtc: Now.AddHours(-2))
        ]);
        var sourceWins = ServerRepository.PickOneServerPerAddress(
        [
            Candidate(fresh, "a.example.com", 28015, updatedAtUtc: Now),
            Candidate(battleMetricsSource, "a.example.com", 28015, fromBattleMetrics: true, updatedAtUtc: Now.AddHours(-1))
        ]);
        var freshestWins = ServerRepository.PickOneServerPerAddress(
        [
            Candidate(Guid.NewGuid(), "a.example.com", 28015, updatedAtUtc: Now.AddHours(-1)),
            Candidate(fresh, "a.example.com", 28015, updatedAtUtc: Now)
        ]);

        Assert.Equal([linked], linkedWins);
        Assert.Equal([battleMetricsSource], sourceWins);
        Assert.Equal([fresh], freshestWins);
    }

    private static ServerRepository.RankingCandidate Candidate(
        Guid id,
        string host,
        int queryPort,
        bool linked = false,
        bool fromBattleMetrics = false,
        DateTimeOffset? updatedAtUtc = null)
    {
        return new ServerRepository.RankingCandidate(id, host, queryPort, linked, fromBattleMetrics, updatedAtUtc ?? Now);
    }
}
