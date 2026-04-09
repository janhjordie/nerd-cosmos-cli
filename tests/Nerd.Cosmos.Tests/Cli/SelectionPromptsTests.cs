using FluentAssertions;
using Nerd.Cosmos.Cli.Presentation;

namespace Nerd.Cosmos.Tests.Cli;

public sealed class SelectionPromptsTests
{
    [Fact]
    public void EscapeChoiceLabel_ShouldEscapeMarkupSensitiveCharacters()
    {
        var escaped = SelectionPrompts.EscapeChoiceLabel("Billetsalg Aps [1234-5678]");

        escaped.Should().Be("Billetsalg Aps [[1234-5678]");
    }
}