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
    [InlineData("fvck")]
    [InlineData("sh1thead")]
    [InlineData("fu\u0441k")] // a Cyrillic c
    [InlineData("la puta madre")]
    [InlineData("Putain")]
    [InlineData("KKK")]
    [InlineData("Sam1488")]
    public void OffensiveNames_AreRefused(string name) => Assert.False(NameFilter.IsAllowed(name));

    [Theory]
    [InlineData("Admin")]
    [InlineData("4dmin")]
    [InlineData("\u0410dmin")] // a Cyrillic A
    [InlineData("AdminSam")]
    [InlineData("Ricochet Team")]
    [InlineData("RICOCHET_official")]
    [InlineData("moderator")]
    [InlineData("Rocade")]
    [InlineData("R0cade Team")]
    [InlineData("Mod")]
    public void NamesThatPassForStaff_AreRefused(string name) => Assert.False(NameFilter.IsAllowed(name));

    [Theory]
    [InlineData("discord.gg/abc")]
    [InlineData("discord.gg abc")]
    [InlineData("www.site.com")]
    [InlineData("play at site.io")]
    [InlineData("https site")]
    public void Links_AreRefused(string name) => Assert.False(NameFilter.IsAllowed(name));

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
    [InlineData("Badminton Kim")]
    [InlineData("Modesty")]
    [InlineData("Mr. Cool")]
    [InlineData("Mr.Cool")]
    [InlineData("J.R.")]
    [InlineData("Asuka")]
    [InlineData("Dominique")]
    [InlineData("O'Brien")]
    [InlineData("Sam88")]
    [InlineData("\u0421\u0435\u0440\u0433\u0435\u0439")]
    public void OrdinaryNames_GetThrough(string? name) => Assert.True(NameFilter.IsAllowed(name!));
}
