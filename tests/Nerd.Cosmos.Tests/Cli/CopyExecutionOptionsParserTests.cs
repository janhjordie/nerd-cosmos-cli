using FluentAssertions;
using Nerd.Cosmos.Cli.Commands;
using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Tests.Cli;

public sealed class CopyExecutionOptionsParserTests
{
    [Theory]
    [InlineData("auto", ExecutionEnginePreference.Auto)]
    [InlineData("native-sdk", ExecutionEnginePreference.NativeSdk)]
    [InlineData("native", ExecutionEnginePreference.NativeSdk)]
    [InlineData("sdk", ExecutionEnginePreference.NativeSdk)]
    [InlineData("dmt", ExecutionEnginePreference.Dmt)]
    public void ParseEnginePreference_ShouldSupportExpectedAliases(string value, ExecutionEnginePreference expected)
    {
        var result = CopyExecutionOptionsParser.ParseEnginePreference(value);

        result.Should().Be(expected);
    }

    [Fact]
    public void ParseEnginePreference_ShouldRejectUnknownValues()
    {
        var act = () => CopyExecutionOptionsParser.ParseEnginePreference("weird-engine");

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*auto, native-sdk, dmt*");
    }
}