using Burroughs.Battle;
using Xunit;

namespace Burroughs.Tests;

public class LowHpTests
{
    [Theory]
    [InlineData(100, 20, true)]
    [InlineData(100, 21, false)]
    [InlineData(103, 20, true)]
    [InlineData(105, 20, true)]
    [InlineData(105, 21, false)] // exactly one fifth, but the game truncates before multiplying
    [InlineData(3, 1, true)]
    [InlineData(3, 2, false)]
    public void A_fifth_cut_short_twice(int most, int now, bool low) => Assert.Equal(low, new Fighter { MaxHp = most, Hp = now }.Low(now));
}
