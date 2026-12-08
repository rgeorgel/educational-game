using EduGame.Domain.Sessions;

namespace EduGame.Domain.Tests;

public class DuelRankingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static DuelScore Score(string id, bool finished, int correct, int hints = 0, int timeMs = 30_000, int startedMin = 0) =>
        new(Guid.Parse($"00000000-0000-0000-0000-{id.PadLeft(12, '0')}"), finished, correct, hints, timeMs, T0.AddMinutes(startedMin));

    [Fact]
    public void More_correct_wins_then_fewer_hints_then_less_time()
    {
        var ordered = DuelRanking.Order(
        [
            Score("1", true, 6),
            Score("2", true, 7, hints: 2),
            Score("3", true, 7, hints: 0, timeMs: 90_000),
            Score("4", true, 7, hints: 0, timeMs: 40_000),
        ]);

        Assert.Equal(["4", "3", "2", "1"], ordered.Select(s => s.ProfileId.ToString()[^1..]));
        Assert.Equal([1, 2, 3, 4], DuelRanking.Ranks(ordered));
    }

    [Fact]
    public void Players_still_playing_go_last_without_a_rank()
    {
        var ordered = DuelRanking.Order([Score("1", false, 8, startedMin: 5), Score("2", true, 1), Score("3", false, 0, startedMin: 1)]);

        Assert.Equal(["2", "3", "1"], ordered.Select(s => s.ProfileId.ToString()[^1..]));
        Assert.Equal([1, null, null], DuelRanking.Ranks(ordered));
    }

    [Fact]
    public void A_full_tie_shares_the_position()
    {
        var ordered = DuelRanking.Order([Score("1", true, 5), Score("2", true, 5, startedMin: 1), Score("3", true, 4)]);
        Assert.Equal([1, 1, 3], DuelRanking.Ranks(ordered));
    }
}
