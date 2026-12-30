using System.Text.RegularExpressions;
using MediRoute.Services;

namespace MediRoute.Tests;

/// <summary>Input rules shared by the web forms and the services (see Rules.cs).</summary>
public class RulesTests
{
    [Theory]
    [InlineData("03001234567", true)]
    [InlineData("03451234567", true)]
    [InlineData("0300123456", false)]      // 10 digits
    [InlineData("030012345678", false)]    // 12 digits
    [InlineData("13001234567", false)]     // must start with 03
    [InlineData("0300-1234567", false)]    // digits only
    [InlineData("03001234abc", false)]
    [InlineData("+923001234567", false)]
    [InlineData("", false)]
    public void Phone(string value, bool valid) => Assert.Equal(valid, Regex.IsMatch(value, Rules.PhonePattern));

    [Theory]
    [InlineData("Taha Hammad", true)]
    [InlineData("O'Brien-Smith Jr.", true)]
    [InlineData("123", false)]
    [InlineData("<script>", false)]
    [InlineData(" Taha", false)]           // must start with a letter
    [InlineData("Taha_1", false)]
    public void Name(string value, bool valid) => Assert.Equal(valid, Regex.IsMatch(value, Rules.NamePattern));

    [Theory]
    [InlineData("Passw0rd", true)]
    [InlineData("Admin@123", true)]
    [InlineData("password", false)]        // no digit
    [InlineData("12345678", false)]        // no letter
    public void Password(string value, bool valid) => Assert.Equal(valid, Regex.IsMatch(value, Rules.PasswordPattern));

    [Theory]
    [InlineData("admin", true)]
    [InlineData("rider1", true)]
    [InlineData("03001234567", true)]
    [InlineData("ad min", false)]
    [InlineData("x;drop table", false)]
    public void LoginId(string value, bool valid) => Assert.Equal(valid, Regex.IsMatch(value, Rules.LoginIdPattern));

    [Theory]
    [InlineData("B12-A", true)]
    [InlineData("PCM/001", true)]
    [InlineData("-abc", false)]
    [InlineData("ab c", false)]
    [InlineData("a<b>", false)]
    public void BatchNumber(string value, bool valid) => Assert.Equal(valid, Regex.IsMatch(value, Rules.BatchPattern));

    [Fact]
    public void Cut_NeverExceedsTheLimit()
    {
        Assert.Equal("abc", Rules.Cut("abcdef", 3));
        Assert.Equal("ab", Rules.Cut("ab", 3));
        Assert.Equal("", Rules.Cut(null, 3));
    }

    [Fact]
    public void EmergencyTypes_AreTheThreePresets()
    {
        Assert.Equal(3, Rules.EmergencyTypes.Length);
        Assert.True(Rules.EmergencyTypes.Contains("Cardiac"));
    }
}
