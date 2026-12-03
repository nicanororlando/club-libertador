using ClubLibertador.Api.Common;

namespace ClubLibertador.UnitTests.Common;

public sealed class SearchKeyTests
{
    [Theory]
    [InlineData("José Núñez", "jose nunez")]
    [InlineData("  ÁLVARO  ", "alvaro")]
    [InlineData("María.Pérez@Example.COM", "maria.perez@example.com")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_LowercasesAndRemovesAccents(string? value, string expected) =>
        Assert.Equal(expected, SearchKey.Normalize(value));
}
