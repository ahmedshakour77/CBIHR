using API.HR.Node.Services.Security;
using FluentAssertions;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>P0-Final (FC-03): response-level masking of Restricted-class personal data.</summary>
public sealed class SensitiveDataMaskingTests
{
    [Theory]
    [InlineData("123456789012", "********9012")]
    [InlineData("ABCD1234", "****1234")]
    [InlineData("1234", "****")]
    [InlineData("12", "**")]
    public void MaskNationalId_reveals_only_last_four(string input, string expected) =>
        SensitiveDataMasking.MaskNationalId(input).Should().Be(expected);

    [Fact]
    public void MaskNationalId_keeps_null_and_empty() =>
        SensitiveDataMasking.MaskNationalId(null).Should().BeNull();

    [Theory]
    [InlineData("07701234567", "********567")]
    [InlineData("123", "***")]
    public void MaskPhone_reveals_only_last_three(string input, string expected) =>
        SensitiveDataMasking.MaskPhone(input).Should().Be(expected);

    [Theory]
    [InlineData("IQ98NOFI123456789012345", "*******************2345")]
    public void MaskIban_reveals_only_last_four(string input, string expected) =>
        SensitiveDataMasking.MaskIban(input).Should().Be(expected);

    [Fact]
    public void MaskMrz_redacts_fully()
    {
        SensitiveDataMasking.MaskMrz("P<IRQSAMPLE<<MOHAMED<<<<<<<<<<<<<<<<<<<<<<<<")
            .Should().Be("[REDACTED]");
        SensitiveDataMasking.MaskMrz(null).Should().BeNull();
        SensitiveDataMasking.MaskMrz("  ").Should().Be("  ");
    }
}
