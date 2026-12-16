using System.Diagnostics.CodeAnalysis;
using Dan.Common.Models;
using Dan.Core.Extensions;

namespace Dan.Core.UnitTest;

[TestClass]
[ExcludeFromCodeCoverage]
public class AccreditationExtensionsTest
{
    private const string AccreditationId = "3f2b8c1e-5d4a-4e6f-9a7b-1c2d3e4f5a6b";

    // HMAC-SHA256 of AccreditationId as upper case hex, calculated with openssl:
    // printf '%s' "<id>" | openssl dgst -sha256 -hmac "<secret>"
    private const string PrimarySecret = "primary-secret";
    private const string PrimaryHmac = "619DEFCB73A0A92974D583917B94BC2CA35BDE7AA49E3151E0188A794D8F8DC8";
    private const string SecondarySecret = "secondary-secret";
    private const string SecondaryHmac = "FA284E1BE240C72F5AB519F4572B1E8F939B30BD45CD15B7D632F3DF35A1A6DF";
    private const string UnknownSecretHmac = "D7871A0AEFDB2664E22C2215AC5354171069C9589DB13EC3BF62312F205C43E8";

    private static readonly string[] Secrets = { PrimarySecret, SecondarySecret };

    private readonly Accreditation _accreditation = new() { AccreditationId = AccreditationId };

    [TestMethod]
    public void IsValidHmac_AcceptsHmacFromPrimarySecret()
    {
        Assert.IsTrue(_accreditation.IsValidHmac(PrimaryHmac, Secrets));
    }

    [TestMethod]
    public void IsValidHmac_AcceptsHmacFromSecondarySecret()
    {
        Assert.IsTrue(_accreditation.IsValidHmac(SecondaryHmac, Secrets));
    }

    [TestMethod]
    public void IsValidHmac_RejectsHmacFromSecretThatIsNotConfigured()
    {
        Assert.IsFalse(_accreditation.IsValidHmac(UnknownSecretHmac, Secrets));
    }

    [TestMethod]
    public void IsValidHmac_RejectsHmacForAnotherAccreditation()
    {
        var other = new Accreditation { AccreditationId = "00000000-0000-0000-0000-000000000000" };

        Assert.IsFalse(other.IsValidHmac(PrimaryHmac, Secrets));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "null")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("619DEFCB73A0A92974D583917B94BC2CA35BDE7AA49E3151E0188A794D8F8DC9", DisplayName = "last character differs")]
    [DataRow("719DEFCB73A0A92974D583917B94BC2CA35BDE7AA49E3151E0188A794D8F8DC8", DisplayName = "first character differs")]
    [DataRow("619DEFCB73A0A92974D583917B94BC2CA35BDE7AA49E3151E0188A794D8F8D", DisplayName = "too short")]
    [DataRow("619DEFCB73A0A92974D583917B94BC2CA35BDE7AA49E3151E0188A794D8F8DC8C8", DisplayName = "too long")]
    [DataRow("æøå", DisplayName = "non-ASCII")]
    public void IsValidHmac_RejectsHmacThatDoesNotMatch(string? hmac)
    {
        Assert.IsFalse(_accreditation.IsValidHmac(hmac, Secrets));
    }

    [TestMethod]
    public void IsValidHmac_UsesConfiguredSecretsWhenNoneAreGiven()
    {
        // HMAC-SHA256 of AccreditationId with the secret in appsettings.unittest.json
        Assert.IsTrue(_accreditation.IsValidHmac("F44A0C51E23BD73729D3275B011CB40D6ABB815718976063D6D75DD26C113994"));
        Assert.IsFalse(_accreditation.IsValidHmac(PrimaryHmac));
    }
}
