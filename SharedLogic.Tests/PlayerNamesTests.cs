using SharedLogic;

namespace SharedLogic.Tests;

public class PlayerNamesTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("  Sam   the  Fox ", "Sam the Fox")]
    [InlineData("J.R._O'Brien-2", "J.R._O'Brien-2")]
    [InlineData("O\u2019Brien", "O'Brien")]
    [InlineData("José", "José")]
    [InlineData("王小明", "王小明")]
    [InlineData("<b>big</b>", "bbig b")]
    [InlineData("a\u202Eb", "ab")] // would write the rest backwards
    [InlineData("\u3164\u3164", "")] // letters nobody can see
    [InlineData("Sam\u200b\n", "Sam")]
    [InlineData("\ud83e\udd16 Sam!", "Sam")]
    [InlineData("a\u0335\u0321\u0322\u0335\u0321b", "a\u0335\u0321b")]
    [InlineData("\u0301Sam", "Sam")]
    [InlineData("123456789 123456789 123", "123456789 123456789")]
    public void Clean_KeepsWhatCanBeRead(string? name, string clean)
    {
        Assert.Equal(clean, PlayerNames.Clean(name!));
        Assert.Equal(clean, PlayerNames.Clean(clean));
    }

    [Theory]
    [InlineData("TOFALU")]
    [InlineData("T0falu")]
    [InlineData("Tofa1u")]
    [InlineData("TofaIu")]
    [InlineData("Tof\u0430lu")] // a Cyrillic a
    [InlineData("T\u03bffalu")] // a Greek o
    [InlineData("To.fa_lu -")]
    [InlineData("Tófàlu")]
    [InlineData("Ｔｏｆａｌｕ")]
    public void Lookalikes_ShareAKey(string name) => Assert.Equal(PlayerNames.Key("Tofalu"), PlayerNames.Key(name));

    [Theory]
    [InlineData("Tofalo")]
    [InlineData("Tofalu2")]
    [InlineData("Tofal")]
    public void OtherNames_HaveTheirOwn(string name) => Assert.NotEqual(PlayerNames.Key("Tofalu"), PlayerNames.Key(name));
}
