using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using AwesomeAssertions;
using Azure.Core.Serialization;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Helpers;
using Dan.Core.Services.Interfaces;
using Dan.Core.UnitTest.Helpers;
using FakeItEasy;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;

namespace Dan.Core.UnitTest;

[TestClass]
[ExcludeFromCodeCoverage]
public class FuncAuthorizationTest
{
    private const string Owner = "991825827";
    private const string KeptDataset = "RestanserV2";
    private const string SkippedDataset = "Arbeidsgiveravgift";

    private readonly IAuthorizationRequestValidatorService _mockAuthorizationRequestValidatorService = A.Fake<IAuthorizationRequestValidatorService>();
    private readonly IRequestContextService _mockRequestContextService = A.Fake<IRequestContextService>();
    private readonly IAccreditationRepository _mockAccreditationRepository = A.Fake<IAccreditationRepository>();

    [TestInitialize]
    public void Initialize()
    {
        // Not part of appsettings.unittest.json; only needed for the Location header
        ConfigurationHelper.ConfigurationRoot["AccreditationCreatedLocationPattern"] = "https://localhost/api/accreditations/{0}";

        _mockRequestContextService.AuthenticatedOrgNumber = Owner;
        _mockRequestContextService.ServiceContext = new ServiceContext { Id = "ebevis-product", Name = "eBevis" };

        // What the validator holds after a request for both datasets, where a soft requirement failed for one of them
        A.CallTo(() => _mockAuthorizationRequestValidatorService.GetAuthorizationRequest())
            .Returns(new AuthorizationRequest
            {
                Requestor = Owner,
                Subject = "974760673",
                EvidenceRequests = [new EvidenceRequest { EvidenceCodeName = KeptDataset }]
            });
        A.CallTo(() => _mockAuthorizationRequestValidatorService.GetEvidenceCodes())
            .Returns([new EvidenceCode { EvidenceCodeName = KeptDataset }]);
        A.CallTo(() => _mockAuthorizationRequestValidatorService.GetValidTo())
            .Returns(DateTime.Now.AddDays(90));
        A.CallTo(() => _mockAuthorizationRequestValidatorService.GetSkippedEvidenceCodes())
            .Returns(new Dictionary<string, Requirement>
            {
                {
                    SkippedDataset,
                    new LegalBasisRequirement
                    {
                        RequirementType = nameof(LegalBasisRequirement),
                        ValidLegalBasisTypes = LegalBasisType.Cpv,
                        FailureAction = FailureAction.Skip
                    }
                }
            });
    }

    [TestMethod]
    public async Task RunAsync_ReturnsTheSkippedEvidenceCodes_WithTheRequirementThatWasNotMet()
    {
        var response = await CreateFunction().RunAsync(CreateRequest());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var accreditation = JObject.Parse(TestHelpers.ReadBody(response));
        accreditation["evidenceCodes"]!.Select(x => x["evidenceCodeName"]!.Value<string>()).Should().BeEquivalentTo([KeptDataset]);
        var skipped = accreditation["skippedEvidenceCodes"]!.Should().BeOfType<JObject>().Subject;
        skipped.Properties().Select(x => x.Name).Should().BeEquivalentTo([SkippedDataset]);
        skipped[SkippedDataset]!["type"]!.Value<string>().Should().Be(nameof(LegalBasisRequirement));
    }

    [TestMethod]
    public async Task RunAsync_StoresTheSkippedEvidenceCodesOnTheAccreditation()
    {
        await CreateFunction().RunAsync(CreateRequest());

        A.CallTo(() => _mockAccreditationRepository.CreateAccreditationAsync(
                A<Accreditation>.That.Matches(a =>
                    a.SkippedEvidenceCodes.Count == 1 && a.SkippedEvidenceCodes[SkippedDataset] is LegalBasisRequirement)))
            .MustHaveHappenedOnceExactly();
    }

    [TestMethod]
    public async Task RunAsync_DoesNotLetTheClientSetFromEvidenceHarvester()
    {
        // The flag turns off the consent and legal basis checks, and is only to be set by the harvest function
        var body = $$"""{"requestor":"{{Owner}}","subject":"974760673","fromEvidenceHarvester":true,"evidenceRequests":[{"evidenceCodeName":"{{KeptDataset}}"}]}""";

        await CreateFunction().RunAsync(CreateRequest(body));

        A.CallTo(() => _mockAuthorizationRequestValidatorService.Validate(
                A<AuthorizationRequest>.That.Matches(r => r.Requestor == Owner && !r.FromEvidenceHarvester)))
            .MustHaveHappenedOnceExactly();
    }

    private FuncAuthorization CreateFunction()
    {
        return new FuncAuthorization(
            new NullLoggerFactory(),
            A.Fake<IHttpClientFactory>(),
            _mockAuthorizationRequestValidatorService,
            _mockRequestContextService,
            _mockAccreditationRepository,
            A.Fake<IAvailableEvidenceCodesService>(),
            A.Fake<IAltinn3ConsentService>());
    }

    /// <summary>
    /// A POST request with a body the function can read, which needs the serializer of the worker
    /// </summary>
    private static HttpRequestData CreateRequest(string? body = null)
    {
        body ??= $$"""{"requestor":"{{Owner}}","subject":"974760673","evidenceRequests":[{"evidenceCodeName":"{{KeptDataset}}"},{"evidenceCodeName":"{{SkippedDataset}}"}]}""";

        var services = new ServiceCollection();
        services.Configure<WorkerOptions>(options => options.Serializer = new NewtonsoftJsonObjectSerializer());

        var functionContext = A.Fake<FunctionContext>();
        A.CallTo(() => functionContext.InstanceServices).Returns(services.BuildServiceProvider());

        var request = A.Fake<HttpRequestData>(options => options.WithArgumentsForConstructor([functionContext]));
        A.CallTo(() => request.Url).Returns(new Uri("https://localhost/api/authorization"));
        A.CallTo(() => request.Body).Returns(new MemoryStream(Encoding.UTF8.GetBytes(body)));

        var response = A.Fake<HttpResponseData>(options => options.WithArgumentsForConstructor([functionContext]));
        response.Headers = new HttpHeadersCollection();
        response.Body = new MemoryStream();
        A.CallTo(() => request.CreateResponse()).Returns(response);

        return request;
    }
}
