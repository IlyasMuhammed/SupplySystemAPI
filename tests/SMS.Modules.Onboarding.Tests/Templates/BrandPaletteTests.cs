using FluentAssertions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Templates;

/// <summary>REV50-15: a colour is exactly #RRGGBB; <c>$</c> in the old pattern also matched before a trailing newline.</summary>
public class BrandPaletteTests
{
    [Theory]
    [InlineData("#AABBCC")]
    [InlineData("#aabbcc")]
    [InlineData("#012345")]
    public void Accepts_exact_hex_colours(string colour) => BrandPalette.IsValid(colour).Should().BeTrue();

    [Theory]
    [InlineData("#AABBCC\n")]
    [InlineData("#AABBCC\r\n")]
    [InlineData("\n#AABBCC")]
    [InlineData("#AABBC")]
    [InlineData("#AABBCCD")]
    [InlineData("AABBCC")]
    [InlineData("#GGGGGG")]
    [InlineData("")]
    [InlineData(null)]
    public void Refuses_anything_else(string? colour) => BrandPalette.IsValid(colour).Should().BeFalse();
}
