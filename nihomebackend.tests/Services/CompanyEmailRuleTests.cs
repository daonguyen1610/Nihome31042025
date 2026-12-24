using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class CompanyEmailRuleTests
{
    [Theory]
    [InlineData("staff@nicon.vn", true)]
    [InlineData("Staff@NICON.VN", true)]
    [InlineData("staff@branch.nicon.vn", false)]
    [InlineData("staff@nicon.vn.evil.com", false)]
    [InlineData("nicon.vn", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Matches_RequiresTheExactDomain(string? email, bool expected)
    {
        Assert.Equal(expected, CompanyEmailRule.Matches(email, "nicon.vn"));
    }
}
