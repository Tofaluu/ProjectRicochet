using SharedLogic;

namespace SharedLogic.Tests;

public class NameFilterTests
{
    [Theory]
    [InlineData("fuck")]
    [InlineData("xXFuuuckXx")]
    [InlineData("F.u.c.k you")]
    [InlineData("fück")]
    [InlineData("5h1t")]
    [InlineData("Big_Shit")]
    [InlineData("BigShit99")]
    [InlineData("s h i t s")]
    public void OffensiveNames_AreRefused(string name) => Assert.False(NameFilter.IsAllowed(name));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Tofalu")]
    [InlineData("Cosmic Alpaca")]
    [InlineData("Matsushita")]
    [InlineData("Scunthorpe Sam")]
    [InlineData("Dickson")]
    [InlineData("Peacock")]
    [InlineData("Slutsky")]
    [InlineData("Cassandra")]
    [InlineData("Niger")]
    [InlineData("Essex Tom 4")]
    [InlineData("José 1990")]
    [InlineData("王小明")]
    [InlineData("\ud83d")]
    public void OrdinaryNames_GetThrough(string? name) => Assert.True(NameFilter.IsAllowed(name!));
}
