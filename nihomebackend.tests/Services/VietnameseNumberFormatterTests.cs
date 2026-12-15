using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>
/// The same cases run in nihomeweb/tests/vietnameseWords.test.mjs: the quote page reads the live
/// preview total with a client copy of this formatter, so both must give the same words.
/// </summary>
public class VietnameseNumberFormatterTests
{
    [Theory]
    [InlineData(0, "Không đồng")]
    [InlineData(10, "Mười đồng")]
    [InlineData(15, "Mười lăm đồng")]
    [InlineData(21, "Hai mươi mốt đồng")]
    [InlineData(24, "Hai mươi bốn đồng")]
    [InlineData(105, "Một trăm lẻ năm đồng")]
    [InlineData(110, "Một trăm mười đồng")]
    [InlineData(1005, "Một nghìn không trăm lẻ năm đồng")]
    [InlineData(1000050, "Một triệu không trăm năm mươi đồng")]
    [InlineData(1100000000, "Một tỷ một trăm triệu đồng")]
    [InlineData(-5, "Âm năm đồng")]
    public void ToWords_ReadsWholeAmounts(long amount, string expected) =>
        Assert.Equal(expected, VietnameseNumberFormatter.ToWords(amount));

    [Fact]
    public void ToWords_DropsDecimalsAndNamesTheCurrency() =>
        Assert.Equal("Một nghìn năm trăm đô la Mỹ", VietnameseNumberFormatter.ToWords(1500.75m, "đô la Mỹ"));
}
