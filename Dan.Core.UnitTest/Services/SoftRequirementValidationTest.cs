using System.Diagnostics.CodeAnalysis;
using AwesomeAssertions;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Exceptions;
using Dan.Core.Services;
using Dan.Core.Services.Interfaces;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dan.Core.UnitTest.Services;

/// <summary>
/// Runs the authorization request validator with the real requirement validation, on datasets set up as the tax
/// datasets for eBevis: one that is always available, and three that require CPV codes for a risky acquirement and
/// are left out ("skipped") without them.
/// </summary>
[TestClass]
[ExcludeFromCodeCoverage]
public class SoftRequirementValidationTest
{
    private const string Arrears = "RestanserV2";
    private const string AbroadContracts = "OppdragUtenlandskeVirksomheter";
    private const string PayrollTax = "Arbeidsgiveravgift";
    private const string VatReport = "MvaMeldingsOpplysning";

    private const string RiskyCpvCode = "45000000-7";

    private static readonly string[] AllDatasets = [Arrears, AbroadContracts, PayrollTax, VatReport];
    private static readonly string[] DatasetsRequiringCpv = [AbroadContracts, PayrollTax, VatReport];

    private readonly IEntityRegistryService _mockEntityRegistryService = A.Fake<IEntityRegistryService>();
    private readonly IAltinnServiceOwnerApiService _mockAltinnServiceOwnerApiService = A.Fake<IAltinnServiceOwnerApiService>();
    private readonly IRequestContextService _mockRequestContextService = A.Fake<IRequestContextService>();
    private readonly IAvailableEvidenceCodesService _mockAvailableEvidenceCodesService = A.Fake<IAvailableEvidenceCodesService>();

    [TestInitialize]
    public void Initialize()
    {
        A.CallTo(() => _mockEntityRegistryService.Get(A<string>._, A<bool>._, A<bool>._))
            .Returns(Task.FromResult(new SimpleEntityRegistryUnit { IndustrialCodes = ["1234"], OrganizationForm = "STAT" }));
        A.CallTo(() => _mockEntityRegistryService.IsPublicAgency(A<string>._))
            .Returns(Task.FromResult(true));

        // The service reads the datasets from the cache on every call, so every call gets its own objects
        A.CallTo(() => _mockAvailableEvidenceCodesService.GetAvailableEvidenceCodes(A<bool>._))
            .ReturnsLazily(() => Task.FromResult(GetAvailableEvidenceCodes()));

        _mockRequestContextService.AuthenticatedOrgNumber = "991825827";
        _mockRequestContextService.Scopes = [];
        _mockRequestContextService.ServiceContext = new ServiceContext { Id = "ebevis-product", Name = "eBevis", ValidLanguages = ["no"], AuthorizationRequirements = [] };
    }

    [TestMethod]
    [DataRow(RiskyCpvCode)]
    [DataRow("30200000-1, " + RiskyCpvCode)]
    public async Task Authorization_KeepsAllDatasets_WhenACpvCodeIsForARiskyAcquirement(string cpvCodes)
    {
        var validator = CreateValidator();

        await validator.Validate(GetAuthorizationRequest(AllDatasets, cpvCodes));

        validator.GetEvidenceCodes().Select(x => x.EvidenceCodeName).Should().BeEquivalentTo(AllDatasets);
        validator.GetSkippedEvidenceCodes().Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("30200000-1")]
    public async Task Authorization_SkipsTheDatasetsRequiringCpv_WhenNoCpvCodeIsForARiskyAcquirement(string cpvCodes)
    {
        var validator = CreateValidator();

        await validator.Validate(GetAuthorizationRequest(AllDatasets, cpvCodes));

        validator.GetEvidenceCodes().Select(x => x.EvidenceCodeName).Should().BeEquivalentTo([Arrears]);
        validator.GetSkippedEvidenceCodes().Keys.Should().BeEquivalentTo(DatasetsRequiringCpv);
        validator.GetSkippedEvidenceCodes().Values.Should().AllBeOfType<LegalBasisRequirement>();
    }

    [TestMethod]
    [DataRow(AbroadContracts, PayrollTax, VatReport)]
    [DataRow(PayrollTax)]
    public async Task Authorization_KeepsDatasetsRequiringCpv_WhenRequestedWithoutTheOthers(params string[] datasets)
    {
        var validator = CreateValidator();

        await validator.Validate(GetAuthorizationRequest(datasets, RiskyCpvCode));

        validator.GetEvidenceCodes().Select(x => x.EvidenceCodeName).Should().BeEquivalentTo(datasets);
        validator.GetSkippedEvidenceCodes().Should().BeEmpty();
    }

    [TestMethod]
    public async Task Authorization_IsDenied_WhenEveryDatasetIsSkipped()
    {
        var validator = CreateValidator();

        var act = () => validator.Validate(GetAuthorizationRequest(DatasetsRequiringCpv, cpvCodes: null));

        await act.Should().ThrowAsync<AuthorizationFailedException>();
    }

    [TestMethod]
    [DataRow(Arrears, AbroadContracts, PayrollTax, VatReport)]
    [DataRow(AbroadContracts, PayrollTax, VatReport)]
    [DataRow(PayrollTax)]
    public async Task Harvest_SkipsNoDataset_WhenTheAccreditationWasGivenWithCpvCodes(params string[] datasetsInAccreditation)
    {
        var validator = CreateValidator();

        await validator.Validate(GetHarvestRequest(datasetsInAccreditation));

        validator.GetEvidenceCodes().Select(x => x.EvidenceCodeName).Should().BeEquivalentTo(datasetsInAccreditation);
        validator.GetSkippedEvidenceCodes().Should().BeEmpty();
    }

    private AuthorizationRequestValidatorService CreateValidator()
    {
        var requirementValidationService = new RequirementValidationService(
            _mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

        return new AuthorizationRequestValidatorService(
            new NullLoggerFactory(),
            _mockEntityRegistryService,
            _mockAvailableEvidenceCodesService,
            requirementValidationService,
            _mockRequestContextService);
    }

    private static AuthorizationRequest GetAuthorizationRequest(string[] datasets, string cpvCodes)
    {
        const string legalBasisId = "cpv";

        return new AuthorizationRequest
        {
            Requestor = "991825827",
            Subject = "991825827",
            ConsentReference = "2026-1234",
            EvidenceRequests = datasets.Select(dataset => new EvidenceRequest
            {
                EvidenceCodeName = dataset,
                RequestConsent = true,
                LegalBasisId = cpvCodes == null ? null : legalBasisId
            }).ToList(),
            LegalBasisList = cpvCodes == null
                ? null
                : [new LegalBasis { Id = legalBasisId, Type = LegalBasisType.Cpv, Content = cpvCodes }]
        };
    }

    /// <summary>
    /// The request the harvest endpoint builds from an accreditation, which does not hold the legal basis
    /// </summary>
    private static AuthorizationRequest GetHarvestRequest(string[] datasetsInAccreditation)
    {
        return new AuthorizationRequest
        {
            Requestor = "991825827",
            Subject = "991825827",
            EvidenceRequests = datasetsInAccreditation.Select(dataset => new EvidenceRequest { EvidenceCodeName = dataset }).ToList(),
            FromEvidenceHarvester = true
        };
    }

    private static List<EvidenceCode> GetAvailableEvidenceCodes()
    {
        return AllDatasets.Select(dataset =>
        {
            var requirements = new List<Requirement>
            {
                new ConsentRequirement { AltinnResource = "resource-" + dataset.ToLowerInvariant(), RequiresSrr = true },
                new PartyTypeRequirement
                {
                    AppliesToServiceContext = ["eBevis"],
                    AllowedPartyTypes =
                    [
                        new KeyValuePair<AccreditationPartyTypes, PartyTypeConstraint>(AccreditationPartyTypes.Requestor, PartyTypeConstraint.PublicAgency)
                    ]
                }
            };

            if (DatasetsRequiringCpv.Contains(dataset))
            {
                // RequiredOnEvidenceHarvester is left at its default, true, as in the plugin
                requirements.Add(new LegalBasisRequirement
                {
                    AppliesToServiceContext = ["eBevis"],
                    ValidLegalBasisTypes = LegalBasisType.Cpv,
                    FailureAction = FailureAction.Skip
                });
            }

            return new EvidenceCode
            {
                EvidenceCodeName = dataset,
                MaxValidDays = 90,
                BelongsToServiceContexts = ["eBevis"],
                AuthorizationRequirements = requirements
            };
        }).ToList();
    }
}
