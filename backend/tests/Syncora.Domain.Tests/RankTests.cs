using Shouldly;
using Syncora.Domain;

namespace Syncora.Domain.Tests;

public class RankTests
{
    [Fact]
    public void Between_null_null_returns_middle_digit() => Rank.Between(null, null).ShouldBe("V");

    [Theory]
    [InlineData(null, "V")]
    [InlineData("V", null)]
    [InlineData("V", "W")]
    [InlineData("V", "V1")]
    [InlineData("0V", "1")]
    [InlineData("z", null)]
    [InlineData(null, "01")]
    [InlineData("a0V", "a1")]
    public void Between_is_strictly_between(string? a, string? b)
    {
        var r = Rank.Between(a, b);
        Rank.IsValid(r).ShouldBeTrue(r);
        if (a is not null) string.CompareOrdinal(a, r).ShouldBeLessThan(0);
        if (b is not null) string.CompareOrdinal(r, b).ShouldBeLessThan(0);
    }

    [Fact]
    public void Rejects_inverted_or_invalid_bounds()
    {
        Should.Throw<ArgumentException>(() => Rank.Between("W", "V"));
        Should.Throw<ArgumentException>(() => Rank.Between("V", "V"));
        Should.Throw<ArgumentException>(() => Rank.Between("V0", null));
        Should.Throw<ArgumentException>(() => Rank.Between("V-", null));
    }

    [Fact]
    [Trait("AC", "AC-COL-003.1")]
    public void Random_insertions_keep_total_order()
    {
        var rng = new Random(42);
        var list = new List<string>();
        for (var i = 0; i < 2000; i++)
        {
            var pos = rng.Next(list.Count + 1);
            var before = pos > 0 ? list[pos - 1] : null;
            var after = pos < list.Count ? list[pos] : null;
            list.Insert(pos, Rank.Between(before, after));
        }
        list.ShouldBe(list.OrderBy(x => x, StringComparer.Ordinal).ToList());
        list.Distinct().Count().ShouldBe(list.Count);
    }

    [Fact]
    public void Repeated_insertion_at_same_point_grows_and_triggers_rebalance_threshold()
    {
        string? low = "V", high = "W";
        string r = "";
        for (var i = 0; i < 300; i++) { r = Rank.Between(low, high); high = r; }
        r.Length.ShouldBeGreaterThan(Rank.RebalanceThreshold);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(500)]
    [InlineData(5000)]
    public void Spread_produces_sorted_distinct_valid_short_ranks(int n)
    {
        var ranks = Rank.Spread(n);
        ranks.Count.ShouldBe(n);
        ranks.ShouldAllBe(r => Rank.IsValid(r) && r.Length <= 4);
        ranks.ShouldBe(ranks.OrderBy(x => x, StringComparer.Ordinal).ToList());
        ranks.Distinct().Count().ShouldBe(n);
    }
}
