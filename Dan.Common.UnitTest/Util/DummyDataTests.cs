using System.Security.Cryptography;
using System.Text;
using Dan.Common.Enums;
using Dan.Common.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dan.Common.UnitTest.Util;

[TestClass]
public class DummyDataTests
{
    [TestMethod]
    public void GenerateDummyEvidenceValue_SeedsValueWithSha256OfDefinitionAndRequest()
    {
        var definition = GetDefinition("someValue");
        var request = GetRequest();

        // The seed is the first four bytes of the hash of the definition and the request as JSON. The JSON is
        // not written out here, since it changes whenever the models get a new property.
        var json = JsonConvert.SerializeObject(definition) + JsonConvert.SerializeObject(request);
        var expectedSeed = BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(json)), 0);

        var result = DummyData.GenerateDummyEvidenceValue(definition, request);

        Assert.AreEqual(expectedSeed, GetSeed(result));
    }

    [TestMethod]
    public void GenerateDummyEvidenceValue_GivesSameValueForSameDefinitionAndRequest()
    {
        var first = DummyData.GenerateDummyEvidenceValue(GetDefinition("someValue"), GetRequest());
        var second = DummyData.GenerateDummyEvidenceValue(GetDefinition("someValue"), GetRequest());

        Assert.AreEqual(GetSeed(first), GetSeed(second));
    }

    [TestMethod]
    public void GenerateDummyEvidenceValue_GivesOtherValueForOtherDefinition()
    {
        var first = DummyData.GenerateDummyEvidenceValue(GetDefinition("someValue"), GetRequest());
        var second = DummyData.GenerateDummyEvidenceValue(GetDefinition("otherValue"), GetRequest());

        Assert.AreNotEqual(GetSeed(first), GetSeed(second));
    }

    private static EvidenceValue GetDefinition(string name)
    {
        // The dummy value for a JSON schema holds the seed itself, as SomeNumber
        return new EvidenceValue { EvidenceValueName = name, Source = "test", ValueType = EvidenceValueType.JsonSchema };
    }

    private static EvidenceHarvesterRequest GetRequest()
    {
        // GenerateDummyEvidenceValue sets these two to the same values before it calculates the seed
        return new EvidenceHarvesterRequest
        {
            OrganizationNumber = "910402021",
            AccreditationId = Guid.Empty.ToString(),
            JWT = null
        };
    }

    private static int GetSeed(EvidenceValue evidenceValue)
    {
        return JObject.FromObject(evidenceValue.Value!).Value<int>("SomeNumber");
    }
}
