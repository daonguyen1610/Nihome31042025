using System.Text;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class TotpTests
{
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Code_MatchesLastSixDigitsOfRfc6238Sha1Vectors(long seconds, string expected)
    {
        var step = Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(seconds));
        Assert.Equal(expected, Totp.Code(Key, step));
    }

    [Fact]
    public void Match_AcceptsOnlyAdjacentStepsNewerThanLastUse()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);
        foreach (var candidate in new[] { step - 1, step, step + 1 })
            Assert.Equal(candidate, Totp.Match(Key, Totp.Code(Key, candidate), now, step - 2));

        Assert.Null(Totp.Match(Key, Totp.Code(Key, step - 2), now, null));
        Assert.Null(Totp.Match(Key, Totp.Code(Key, step + 2), now, null));
        Assert.Null(Totp.Match(Key, Totp.Code(Key, step - 1), now, step));
        Assert.Null(Totp.Match(Key, Totp.Code(Key, step), now, step));
        Assert.Equal(step + 1, Totp.Match(Key, Totp.Code(Key, step + 1), now, step));
    }

    [Fact]
    public void Base32_UsesRfc4648AlphabetWithoutPadding() =>
        Assert.Equal("MZXW6YTBOI", Totp.Base32(Encoding.ASCII.GetBytes("foobar")));
}
