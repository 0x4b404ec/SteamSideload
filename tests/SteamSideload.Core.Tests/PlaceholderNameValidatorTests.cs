using SteamSideload.Core.Validation;
using Xunit;

namespace SteamSideload.Core.Tests;

public class PlaceholderNameValidatorTests
{
    [Theory]
    [InlineData("launcher.exe", "launcher.exe")]
    [InlineData("Sub/Launcher.exe", @"Sub\Launcher.exe")]
    [InlineData("Sub\\Launcher", @"Sub\Launcher.exe")]
    [InlineData("Wuthering Waves.exe", "Wuthering Waves.exe")]
    public void TryNormalize_AcceptsValidNames(string input, string expected)
    {
        Assert.True(PlaceholderNameValidator.TryNormalize(input, out var rel, out _));
        Assert.Equal(expected, rel);
    }

    [Theory]
    [InlineData(@"C:\evil.exe")]
    [InlineData(@"..\evil.exe")]
    [InlineData(@"Sub\..\evil.exe")]
    [InlineData(@"a/b/")]
    [InlineData("bad|name.exe")]
    [InlineData("CON.exe")]
    [InlineData("nul.txt")]
    [InlineData("COM1.exe")]
    [InlineData(" ")]
    public void TryNormalize_RejectsInvalidNames(string input)
    {
        Assert.False(PlaceholderNameValidator.TryNormalize(input, out var rel, out var error));
        Assert.Equal(string.Empty, rel);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
