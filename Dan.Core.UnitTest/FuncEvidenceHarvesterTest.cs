using System.Diagnostics.CodeAnalysis;
using System.Net;
using AwesomeAssertions;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Exceptions;
using Dan.Core.Services.Interfaces;
using Dan.Core.UnitTest.Helpers;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dan.Core.UnitTest;

[TestClass]
[ExcludeFromCodeCoverage]
public class FuncEvidenceHarvesterTest
{
    private const string AccreditationId = "aid-1";
    private const string Owner = "991825827";
    private const string DatasetX = "DatasetX";
    private const string DatasetY = "DatasetY";

    private readonly IRequestContextService _mockRequestContextService = A.Fake<IRequestContextService>();
    private readonly IAuthorizationRequestValidatorService _mockAuthorizationRequestValidatorService = A.Fake<IAuthorizationRequestValidatorService>();
    private readonly IEvidenceHarvesterService _mockEvidenceHarvesterService = A.Fake<IEvidenceHarvesterService>();
    private readonly IAccreditationRepository _mockAccreditationRepository = A.Fake<IAccreditationRepository>();

    [TestInitialize]
    public void Initialize()
    {
        _mockRequestContextService.AuthenticatedOrgNumber = Owner;

        A.CallTo(() => _mockAccreditationRepository.GetAccreditationAsync(AccreditationId, Owner))
            .Returns(Task.FromResult(GetAccreditation()));

        A.CallTo(() => _mockEvidenceHarvesterService.Harvest(A<string>._, A<Accreditation>._, A<EvidenceHarvesterOptions>._))
            .Returns(Task.FromResult(new Evidence { EvidenceValues = [] }));
    }

    [TestMethod]
    [DataRow(DatasetX)]
    [DataRow("datasetx")]
    public async Task RunAsync_RefusesADataset_WhenARequirementForItIsSkippedAtHarvest(string requestedName)
    {
        // The validator does not throw as long as another dataset in the accreditation passes
        SetSkippedAtHarvest(DatasetX);
        var func = CreateFunction();

        var act = () => func.RunAsync(CreateRequest(requestedName), AccreditationId, requestedName);

        (await act.Should().ThrowAsync<AuthorizationFailedException>())
            .Which.Message.Should().Contain(DatasetX).And.Contain(nameof(MaskinportenScopeRequirement));
        A.CallTo(_mockEvidenceHarvesterService).MustNotHaveHappened();
        A.CallTo(() => _mockAccreditationRepository.UpdateAccreditationAsync(A<Accreditation>._)).MustNotHaveHappened();
    }

    [TestMethod]
    public async Task RunAsync_HarvestsADataset_WhenOnlyAnotherDatasetIsSkippedAtHarvest()
    {
        SetSkippedAtHarvest(DatasetY);
        var func = CreateFunction();

        var response = await func.RunAsync(CreateRequest(DatasetX), AccreditationId, DatasetX);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        A.CallTo(() => _mockEvidenceHarvesterService.Harvest(DatasetX, A<Accreditation>._, A<EvidenceHarvesterOptions>._))
            .MustHaveHappenedOnceExactly();
        A.CallTo(() => _mockAccreditationRepository.UpdateAccreditationAsync(
                A<Accreditation>.That.Matches(a => a.DataRetrievals.Single().EvidenceCodeName == DatasetX)))
            .MustHaveHappenedOnceExactly();
    }

    private FuncEvidenceHarvester CreateFunction()
    {
        return new FuncEvidenceHarvester(
            _mockRequestContextService,
            _mockAuthorizationRequestValidatorService,
            _mockEvidenceHarvesterService,
            _mockAccreditationRepository,
            new NullLoggerFactory());
    }

    private void SetSkippedAtHarvest(string evidenceCodeName)
    {
        A.CallTo(() => _mockAuthorizationRequestValidatorService.GetSkippedEvidenceCodes())
            .Returns(new Dictionary<string, Requirement>
            {
                { evidenceCodeName, new MaskinportenScopeRequirement { FailureAction = FailureAction.Skip } }
            });
    }

    // Without the envelope the response is not signed, which would need a certificate
    private static Microsoft.Azure.Functions.Worker.Http.HttpRequestData CreateRequest(string evidenceCodeName)
    {
        return TestHelpers.CreateHttpRequestData($"https://localhost/api/evidence/{AccreditationId}/{evidenceCodeName}?envelope=false");
    }

    private static Accreditation GetAccreditation()
    {
        return new Accreditation
        {
            AccreditationId = AccreditationId,
            Owner = Owner,
            Requestor = Owner,
            Subject = "974760673",
            EvidenceCodes =
            [
                new EvidenceCode { EvidenceCodeName = DatasetX, Values = [] },
                new EvidenceCode { EvidenceCodeName = DatasetY, Values = [] }
            ]
        };
    }
}
