using AwesomeAssertions;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Exceptions;
using Dan.Core.Helpers;
using Dan.Core.Services;
using Dan.Core.Services.Interfaces;
using FakeItEasy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using ConsentRequirement = Nadobe.Common.Models.ConsentRequirement;

namespace Dan.Core.UnitTest.Services
{
    [TestClass]
    public class RequirementValidationServiceTest
    {
        private readonly ILoggerFactory _loggerFactory = new NullLoggerFactory();
        private readonly IEntityRegistryService _mockEntityRegistryService = A.Fake<IEntityRegistryService>();
        private readonly IAltinnServiceOwnerApiService _mockAltinnServiceOwnerApiService = A.Fake<IAltinnServiceOwnerApiService>();
        private readonly IRequestContextService _mockRequestContextService = A.Fake<IRequestContextService>();

        [TestInitialize]
        public void TestInitialize()
        {

            A.CallTo(() => _mockEntityRegistryService
                    .Get(A<string>._, A<bool>._, A<bool>._))
                .Returns(Task.FromResult(GetBrEntry()));

            A.CallTo(() => _mockEntityRegistryService
                    .IsPublicAgency(A<string>._))
                .Returns(Task.FromResult(true));

            A.CallTo(() => _mockAltinnServiceOwnerApiService
                    .VerifyAltinnRole(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(true));

            A.CallTo(() => _mockAltinnServiceOwnerApiService
                    .VerifyAltinnRight(A<string>._, A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(true));


            _mockRequestContextService.AuthenticatedOrgNumber = "912345678";
            _mockRequestContextService.Scopes = new List<string> { "a", "b" };
        }

        [TestMethod]
        public async Task EvidenCodesWithoutRequirements()
        {
            string subject = "abc";
            string requestor = "abc";

            var authRequest = GetAuthRequest(subject, requestor);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task MisnamedEvidenceCodeTest()
        {
            string subject = "abc";
            string requestor = "abc";

            var authRequest = GetAuthRequest(subject, requestor);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "notinrequest", new List<Requirement>() { GetAltinnRoleRequirement(AccreditationPartyTypes.Subject, AccreditationPartyTypes.Requestor, "UTINN") } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

            List<string> errorList = new();

            await Assert.ThrowsAsync    <InternalServerErrorException>(async () =>
            {
                errorList = await svc.ValidateRequirements(reqs, authRequest);
            });


            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task AltinnRoleRequirementTest()
        {
            string subject = "abc";
            string requestor = "abc";

            var authRequest = GetAuthRequest(subject, requestor);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() { GetAltinnRoleRequirement(AccreditationPartyTypes.Subject, AccreditationPartyTypes.Requestor, "UTINN") } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task AltinnRightsRequirementTest()
        {
            string subject = "offeredby";
            string requestor = "abc";

            var authRequest = GetAuthRequest(subject, requestor);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() { GetAltinnRightsRequirement(AccreditationPartyTypes.Subject, AccreditationPartyTypes.Requestor, "UTINN") } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task AccreditationPartyRequirementTest_RequestorAndOwnerAreEqual()
        {
            var authRequest = GetAuthRequest("erlend", "912345678");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() { GetAccreditationPartyRequirement(AccreditationPartyRequirementType.RequestorAndOwnerAreEqual) } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task MaskinPortenScopeRequirementTest()
        {
            var authRequest = GetAuthRequest("erlend", "requestor");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() {GetMaskinportenScopeRequirement("a", "b") } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task PublicAgencyRequirementTest()
        {
            var authRequest = GetAuthRequest("erlend", "991825827");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetPartyTypeRequirement(AccreditationPartyTypes.Requestor, PartyTypeConstraint.PublicAgency)
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);

        }

        [TestMethod]
        public async Task BR_OpenDataTest_Negative_MissingRole()
        {
            A.CallTo(() =>
                    _mockAltinnServiceOwnerApiService.VerifyAltinnRole(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(false));

            var authRequest = GetAuthRequest("erlend", "requestor");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        //Require role relationship between requestor (buyer) and owner (authenticated system vendor) that does not exist
                        GetAltinnRoleRequirement(AccreditationPartyTypes.Requestor, AccreditationPartyTypes.Owner,
                            "DAGL")
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task PartyTypeRequirement_SsnSubject()
        {
            //requestor 11 chars ==> ssn and invalid for requestor type
            var authRequest = GetAuthRequest("03065001488", "991825827");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetPartyTypeRequirement(AccreditationPartyTypes.Subject, PartyTypeConstraint.PrivatePerson)
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task PartyTypeRequirement_ForeignSubjectAndRequestor()
        {
            //requestor 11 chars ==> ssn and invalid for requestor type
            var authRequest = GetAuthRequest(null, null);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetPartyTypeRequirement(AccreditationPartyTypes.Subject, PartyTypeConstraint.PrivatePerson),
                        GetPartyTypeRequirement(AccreditationPartyTypes.Requestor, PartyTypeConstraint.PublicAgency)
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 2);
        }

        [TestMethod]
        public async Task PartyTypeRequirement_Negative_WrongTypeRequestor()
        {
            //requestor 11 chars ==> ssn and invalid for requestor type
            var authRequest = GetAuthRequest("erlend", "06117701547");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetPartyTypeRequirements(AccreditationPartyTypes.Requestor,
                            PartyTypeConstraint.PublicAgency,
                            PartyTypeConstraint.PrivateEnterprise)
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task WhiteListRequirementTest_TwoOfEachParty()
        {
            var authRequest = GetAuthRequest("subjecta", "requestorb");
            authRequest.SubjectParty = new Party { NorwegianOrganizationNumber = "subjecta" };
            authRequest.RequestorParty = new Party { NorwegianOrganizationNumber = "requestorb" };
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetWhiteListRequirement(
                            new List<string>() { "ownera", "912345678" },
                            new List<string>() { "subjecta", "subjectb" },
                            new List<string>() { "requestora", "requestorb" })
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task WhiteListRequirementTest_SingleRequestor_Negative()
        {
            var authRequest = GetAuthRequest("subjecta", "requestora");
            authRequest.SubjectParty = new Party { NorwegianOrganizationNumber = "subjecta" };
            authRequest.RequestorParty = new Party { NorwegianOrganizationNumber = "requestora" };
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetWhiteListRequirement(
                            new List<string>() { "ownera", "912345678" },
                            new List<string>() { "subjecta", "subjectb" },
                            new List<string>() { "requestorb" })
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task WhiteListRequirementTest_AllFailed_Negative()
        {
            var authRequest = GetAuthRequest("notvalid", "notvalid");
            authRequest.SubjectParty = new Party { Scheme = "notvalid", Id = "notvalid" };
            authRequest.RequestorParty = new Party { Scheme = "notvalid", Id = "notvalid" };
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetWhiteListRequirement(
                            new List<string>() { "notvalid" },
                            new List<string>() { "subjecta", "subjectb" },
                            new List<string>() { "requestorb" })
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            Assert.IsTrue(errorList.Count == 3);
        }

        // A synthetic test number (the month is 81), not a real national identity number
        private const string PersonNumber = "06815298657";
        private const string MaskedPersonNumber = "068152*****";
        private const string OrganizationNumber = "991825827";

        [TestMethod]
        public async Task PartyTypeRequirement_MasksAnIdentityNumberInTheError()
        {
            var authRequest = GetAuthRequest(subject: PersonNumber, requestor: PersonNumber);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        GetPartyTypeRequirements(AccreditationPartyTypes.Subject, PartyTypeConstraint.PublicAgency, PartyTypeConstraint.PrivateEnterprise),
                        GetPartyTypeRequirements(AccreditationPartyTypes.Requestor, PartyTypeConstraint.PublicAgency, PartyTypeConstraint.PrivateEnterprise)
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            errorList.Should().HaveCount(2).And.OnlyContain(error => error.Contains(MaskedPersonNumber) && !error.Contains(PersonNumber));
        }

        [TestMethod]
        public async Task AccreditationPartyRequirement_MasksAnIdentityNumberInTheError()
        {
            var authRequest = GetAuthRequest(subject: PersonNumber, requestor: OrganizationNumber);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() { GetAccreditationPartyRequirement(AccreditationPartyRequirementType.RequestorAndSubjectAreEqual) } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            var error = errorList.Should().ContainSingle().Subject;
            error.Should().Contain(MaskedPersonNumber).And.Contain(OrganizationNumber).And.NotContain(PersonNumber);
        }

        [TestMethod]
        public async Task AltinnRoleRequirement_MasksAnIdentityNumberInTheError()
        {
            A.CallTo(() => _mockAltinnServiceOwnerApiService.VerifyAltinnRole(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(false));

            var authRequest = GetAuthRequest(subject: PersonNumber, requestor: OrganizationNumber);
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                { "ec1", new List<Requirement>() { GetAltinnRoleRequirement(AccreditationPartyTypes.Subject, AccreditationPartyTypes.Requestor, "UTINN") } }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            var error = errorList.Should().ContainSingle().Subject;
            error.Should().Contain(MaskedPersonNumber).And.Contain(OrganizationNumber).And.NotContain(PersonNumber);
        }

        [TestMethod]
        public async Task SoftRequirementTest()
        {
            A.CallTo(() =>
                    _mockAltinnServiceOwnerApiService.VerifyAltinnRole(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(false));

            var authRequest = GetAuthRequest("erlend", "requestor");
            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new AltinnRoleRequirement()
                        {
                            CoveredBy = AccreditationPartyTypes.Requestor,
                            OfferedBy = AccreditationPartyTypes.Owner,
                            RoleCode = "DAGL",
                            FailureAction = FailureAction.Skip
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
            Assert.IsTrue(svc.GetSkippedEvidenceCodes().Count == 1);
        }

        [TestMethod]
        public async Task LegalBasisTest_Success_Single()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList.Add(
                new LegalBasis()
                {
                    Type = LegalBasisType.Espd,
                    Content = "blabla"
                });

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Espd
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task LegalBasisTest_Success_Multiple_01()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList = new List<LegalBasis>
            {
                new LegalBasis()
                {
                    Type = LegalBasisType.Espd,
                    Content = "blabla"
                }
            };

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Espd | LegalBasisType.Cpv
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task LegalBasisTest_Success_Multiple_02()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList = new List<LegalBasis>
            {
                new LegalBasis()
                {
                    Type = LegalBasisType.Espd,
                    Content = "blabla"
                },
                new LegalBasis()
                {
                    Type = LegalBasisType.Cpv,
                    Content = "90911000-6"
                }
            };

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Cpv
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task LegalBasisTest_Success_Multiple_03()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList = new List<LegalBasis>
            {
                new LegalBasis()
                {
                    Type = LegalBasisType.Espd,
                    Content = "blabla"
                },
                new LegalBasis()
                {
                    Type = LegalBasisType.Cpv,
                    Content = "blabla"
                }
            };

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Espd | LegalBasisType.Cpv
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task LegalBasisTest_Failed_CPV()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList = new List<LegalBasis>
            {
                new LegalBasis()
                {
                    Type = LegalBasisType.Espd,
                    Content = "blabla"
                },
                new LegalBasis()
                {
                    Type = LegalBasisType.Cpv,
                    Content = "not-a-risky-code"
                }
            };

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Cpv
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        [DataRow(FailureAction.Deny)]
        [DataRow(FailureAction.Skip)]
        public async Task LegalBasisTest_IsNotCheckedAtHarvest(FailureAction failureAction)
        {
            // The harvest request is built from the accreditation, which does not hold the legal basis
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.LegalBasisList = null;
            authRequest.FromEvidenceHarvester = true;

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new LegalBasisRequirement()
                        {
                            ValidLegalBasisTypes = LegalBasisType.Cpv,
                            FailureAction = failureAction
                        }
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);

            errorList.Should().BeEmpty();
            svc.GetSkippedEvidenceCodes().Should().BeEmpty();
        }

        [TestMethod]
        public async Task ConsentTest_Success()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.EvidenceRequests.First().RequestConsent = true;
            authRequest.ConsentReference = "foo";

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task ConsentTest_Failed_MissingRequestConsent()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.ConsentReference = "foo";

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task ConsentTest_Failed_MissingConsentReference()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");
            authRequest.EvidenceRequests.First().RequestConsent = true;

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task ConsentTest_Failed_MissingConsentMessageAndRequestConsent()
        {
            var authRequest = GetAuthRequest("bjorn", "requestor");

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 2);
        }

        [TestMethod]
        public async Task ConsentTest_Failed_NotNorwegianSubject()
        {
            var authRequest = GetAuthRequest(null, "requestor");
            authRequest.EvidenceRequests.First().RequestConsent = true;
            authRequest.ConsentReference = "foo";
            authRequest.SubjectParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task ConsentTest_Failed_NotNorwegianRequestor()
        {
            var authRequest = GetAuthRequest("bjorn", null);
            authRequest.EvidenceRequests.First().RequestConsent = true;
            authRequest.ConsentReference = "foo";
            authRequest.RequestorParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var reqs = new Dictionary<string, List<Requirement>>()
            {
                {
                    "ec1", new List<Requirement>
                    {
                        new ConsentRequirement()
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
        }

        [TestMethod]
        public async Task ReferenceTest_Success()
        {
            var authRequest = GetAuthRequest("bjorn", null);
            authRequest.EvidenceRequests.First().RequestConsent = true;
            authRequest.ConsentReference = "2018-123456";
            authRequest.RequestorParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var reqs = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] = new List<Requirement>
                {
                    new ReferenceRequirement
                    {
                        ReferenceType = ReferenceType.ConsentReference,
                        AcceptedFormat = @"^[0-9]{4}-[0-9]{1,8}$"
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 0);
        }

        [TestMethod]
        public async Task ReferenceTest_Failed_InvalidFormat()
        {
            var authRequest = GetAuthRequest("bjorn", null);
            authRequest.ExternalReference = "my-own-reference-001";
            authRequest.RequestorParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var reqs = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] = new List<Requirement>
                {
                    new ReferenceRequirement
                    {
                        ReferenceType = ReferenceType.ExternalReference,
                        AcceptedFormat = @"external-reference"
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
            Assert.IsTrue(errorList[0].Contains("The provided external reference is invalid; does not match the regular expression 'external-reference'"));
        }

        [TestMethod]
        public async Task ReferenceTest_Failed_InvalidRegex()
        {
            var authRequest = GetAuthRequest("bjorn", null);
            authRequest.ExternalReference = "my-own-reference-001";
            authRequest.RequestorParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var reqs = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] = new List<Requirement>
                {
                    new ReferenceRequirement
                    {
                        ReferenceType = ReferenceType.ExternalReference,
                        AcceptedFormat = @"["
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

            var errorList = await svc.ValidateRequirements(reqs, authRequest);
            Assert.IsTrue(errorList.Count == 1);
            Assert.IsTrue(errorList[0].Contains("The accepted format is invalid; '[' is not a valid regular expression."));
        }

        [TestMethod]
        public async Task ReferenceTest_Failed_ConsentReferenceIsNull()
        {
            var authRequest = GetAuthRequest("bjorn", null);
            authRequest.EvidenceRequests.First().RequestConsent = true;
            authRequest.ConsentReference = null;
            authRequest.RequestorParty =
                PartyParser.GetPartyFromIdentifier("iso6523-actorid-upis::9999:blabla-123", out _);

            var req = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] = new List<Requirement>
                {
                    new ReferenceRequirement
                    {
                        ReferenceType = ReferenceType.ConsentReference,
                        AcceptedFormat = @"^[0-9]{4}-[0-9]{1,8}$"
                    }
                }
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);

            var errorList = await svc.ValidateRequirements(req, authRequest);
            Assert.IsTrue(errorList.Count == 1);
            Assert.IsTrue(errorList[0].Contains("The request requires a valid consent reference but none is provided"));
        }
        
        [TestMethod]
        [DataRow("12345678", null)] // Custom subject
        [DataRow("03065001488", PartyParser.NorwegianIcd)] // Already found subject in pre step
        [DataRow("03065001488", PartyParser.SchemeIso6523ActorIdUpis)] // Already found subject in pre step
        [DataRow("03065001488", PartyParser.SchemeNorwegianSsn)] // Already found subject in pre step
        public async Task CustomSubjectTest_Success(string subject, string scheme)
        {
            // Arrange
            var authRequest = GetAuthRequest(subject, "requestor");
            authRequest.SubjectParty = new Party
            {
                Id = "12345678",
                Scheme = scheme
            };

            var req = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] =
                [
                    new CustomSubjectRequirement()
                    {
                        SubjectRegex = @"^\d{1,8}$"
                    }
                ]
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            
            // Act
            var errorList = await svc.ValidateRequirements(req, authRequest);

            // Assert
            errorList.Should().BeEmpty();
        }
        
        [TestMethod]
        public async Task CustomSubjectTest_MismatchFormat_ShouldThrow()
        {
            // Arrange
            var authRequest = GetAuthRequest("123456789", "requestor");
            authRequest.SubjectParty = new Party
            {
                Id = "12345678",
                Scheme = null
            };

            var req = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] =
                [
                    new CustomSubjectRequirement()
                    {
                        SubjectRegex = @"^\d{1,8}$",
                        SubjectRegexDescription = "Description"
                    }
                ]
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            
            // Act
            var errorList = await svc.ValidateRequirements(req, authRequest);

            // Assert
            errorList.Should().HaveCount(1);
            errorList.Should().Contain("ec1: Subject does not match custom subject format: Description");
        }
        
        [TestMethod]
        public async Task CustomSubjectTest_MissingSubject_ShouldThrow()
        {
            // Arrange
            var authRequest = GetAuthRequest("", "requestor");
            authRequest.SubjectParty = new Party
            {
                Id = "",
                Scheme = null
            };

            var req = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] =
                [
                    new CustomSubjectRequirement()
                    {
                        SubjectRegex = @"^\d{1,8}$",
                        SubjectRegexDescription = "Description"
                    }
                ]
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            
            // Act
            var errorList = await svc.ValidateRequirements(req, authRequest);

            // Assert
            errorList.Should().HaveCount(1);
            errorList.Should().Contain("ec1: Subject is missing");
        }
        
        [TestMethod]
        public async Task CustomSubjectTest_MissingRegex_ShouldThrow()
        {
            // Arrange
            var authRequest = GetAuthRequest("12345", "requestor");
            authRequest.SubjectParty = new Party
            {
                Id = "12345",
                Scheme = null
            };

            var req = new Dictionary<string, List<Requirement>>
            {
                ["ec1"] =
                [
                    new CustomSubjectRequirement()
                    {
                        SubjectRegex = "",
                        SubjectRegexDescription = "Description"
                    }
                ]
            };

            var svc = new RequirementValidationService(_mockAltinnServiceOwnerApiService, _mockEntityRegistryService, _mockRequestContextService);
            
            // Act
            var errorList = await svc.ValidateRequirements(req, authRequest);

            // Assert
            errorList.Should().HaveCount(1);
            errorList.Should().Contain("ec1: Missing custom subject format regex");
        }

        private Requirement GetWhiteListRequirement(List<string> owners, List<string> subjects, List<string> requestors)
        {
            var result = new WhiteListRequirement();
            result.AllowedParties = new List<KeyValuePair<AccreditationPartyTypes, string>>();

            foreach (var a in owners)
            {
                result.AllowedParties.Add(new KeyValuePair<AccreditationPartyTypes, string>(AccreditationPartyTypes.Owner, a));
            }

            foreach (var a in subjects)
            {
                result.AllowedParties.Add(new KeyValuePair<AccreditationPartyTypes, string>(AccreditationPartyTypes.Subject, a));
            }

            foreach (var a in requestors)
            {
                result.AllowedParties.Add(new KeyValuePair<AccreditationPartyTypes, string>(AccreditationPartyTypes.Requestor, a));
            }


            return result;
        }

        private Requirement GetWhiteListFromConfigRequirement(string ownerKey, string subjectKey, string requestorKey)
        {
            var result = new WhiteListFromConfigRequirement()
            {
                SubjectConfigKey = subjectKey,
                OwnerConfigKey = ownerKey,
                RequestorConfigKey = requestorKey
            };


            return result;
        }

        private Requirement GetAltinnRoleRequirement(AccreditationPartyTypes offeredby, AccreditationPartyTypes coveredby, string roleCode)
        {

            return new AltinnRoleRequirement()
            {
                CoveredBy = coveredby,
                OfferedBy = offeredby,
                RoleCode = roleCode
            };
        }

        private Requirement GetPartyTypeRequirements(AccreditationPartyTypes reqType, PartyTypeConstraint partyType, PartyTypeConstraint partyType2)
        {
            return new Common.Models.PartyTypeRequirement()
            {
                AllowedPartyTypes = new AllowedPartyTypesList()
                    {
                        new KeyValuePair<AccreditationPartyTypes, PartyTypeConstraint>(reqType, partyType),
                        new KeyValuePair<AccreditationPartyTypes, PartyTypeConstraint>(reqType, partyType2)
                    }
            };
        }

        private Requirement GetPartyTypeRequirement(AccreditationPartyTypes reqType, PartyTypeConstraint partyType)
        {
            return new Common.Models.PartyTypeRequirement()
            {
                AllowedPartyTypes = new AllowedPartyTypesList()
                    {
                        new KeyValuePair<AccreditationPartyTypes, PartyTypeConstraint>(reqType, partyType)
                    }
            };
        }


        private Requirement GetAltinnRightsRequirement(AccreditationPartyTypes offeredby, AccreditationPartyTypes coveredby, string roleCode)
        {
            return new AltinnRightsRequirement()
            {
                RightsActions = new List<AltinnAction>() { AltinnAction.Read },
                CoveredBy = coveredby,
                OfferedBy = offeredby,
                ServiceCode = "1000",
                ServiceEdition = "2000"
            };
        }

        private Requirement GetMaskinportenScopeRequirement(string scope, string scope2)
        {
            return new MaskinportenScopeRequirement()
            {
                RequiredScopes = new List<string>()
                    {
                        scope, scope2
                    }
            };
        }

        private Requirement GetAccreditationPartyRequirement(AccreditationPartyRequirementType type1)
        {
            return new AccreditationPartyRequirement()
            {
                PartyRequirements = new List<AccreditationPartyRequirementType>()
                     { type1}
            };
        }

        private AuthorizationRequest GetAuthRequest(string subject, string requestor)
        {
            return new AuthorizationRequest()
            {
                ConsentReference = string.Empty,
                ExternalReference = string.Empty,
                Requestor = requestor,
                Subject = subject,
                ValidTo = DateTime.Now.AddDays(90),
                EvidenceRequests = new List<EvidenceRequest>()
                {
                    new EvidenceRequest()
                    {
                        EvidenceCodeName = "ec1"
                    }
                },
                LegalBasisList = new List<LegalBasis>()
            };
        }

        private SimpleEntityRegistryUnit GetBrEntry()
        {
            return new SimpleEntityRegistryUnit()
            {
                IndustrialCodes = new List<string> { "1234" },
                OrganizationForm = "STAT"
            };
        }
    }
}



