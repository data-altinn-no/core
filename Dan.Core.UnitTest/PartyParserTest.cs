using System.Diagnostics.CodeAnalysis;
using AwesomeAssertions;
using Dan.Core.Helpers;

namespace Dan.Core.UnitTest;

[TestClass]
[ExcludeFromCodeCoverage]
public class PartyParserTest
{
    // A synthetic test number (the month is 81), not a real national identity number
    private const string PersonNumber = "06815298657";

    [TestMethod]
    public void GetPartyFromIdentifier_ReturnsAPerson_ForAnIdentityNumber()
    {
        var party = PartyParser.GetPartyFromIdentifier(PersonNumber, out var error);

        error.Should().BeNull();
        party!.NorwegianSocialSecurityNumber.Should().Be(PersonNumber);
    }

    [TestMethod]
    public void GetPartyFromIdentifier_MasksElevenDigitsInTheError_WhenTheControlDigitsAreWrong()
    {
        // A mistyped identity number still holds the date of birth and most of the personal number
        const string mistyped = "06815298650";

        var party = PartyParser.GetPartyFromIdentifier(mistyped, out var error);

        party.Should().BeNull();
        error.Should().Contain("068152*****").And.NotContain(mistyped);
    }

    [TestMethod]
    // The identifier is cut after 20 characters, here in the middle of the number
    [DataRow("xxxxxxxxxxxx06815298650", "(xxxxxxxxxxxx068152**(...))")]
    // Twelve digits are not masked as an identity number, but the cut leaves eleven of them
    [DataRow("xxxxxxxxx068152986501", "(xxxxxxxxx068152*****(...))")]
    public void GetPartyFromIdentifier_ShowsNoMoreThanSixDigitsOfAnIdentityNumber_WhenTheIdentifierIsCut(string identifier, string expected)
    {
        var party = PartyParser.GetPartyFromIdentifier(identifier, out var error);

        party.Should().BeNull();
        error.Should().Contain(expected);
    }

    [TestMethod]
    [DataRow("99182582")]
    [DataRow("not-a-number")]
    public void GetPartyFromIdentifier_KeepsOtherIdentifiersInTheError(string identifier)
    {
        var party = PartyParser.GetPartyFromIdentifier(identifier, out var error);

        party.Should().BeNull();
        error.Should().Contain($"({identifier})");
    }
}
