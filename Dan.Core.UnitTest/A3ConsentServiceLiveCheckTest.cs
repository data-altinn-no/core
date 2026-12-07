using System.Diagnostics.CodeAnalysis;
using System.Text;
using Altinn.Dd.Correspondence.Services;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Exceptions;
using Dan.Core.Services;
using Dan.Core.Services.Interfaces;
using Dan.Core.UnitTest.Helpers;
using FakeItEasy;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Dan.Core.UnitTest
{
    /// <summary>
    /// Covers Altinn3ConsentService.Check with onlyLocalCheck: false (the live check against Maskinporten).
    /// The token requester fake returns the same shape the real token endpoint does: a JSON envelope with the
    /// consent JWT in "access_token", not a bare JWT.
    /// </summary>
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class A3ConsentServiceLiveCheckTest
    {
        private const string FarFutureExp = "9999999999";
        private const string PastExp = "1000000000";

        private readonly ITokenRequesterService _tokenRequester = A.Fake<ITokenRequesterService>();
        private readonly IRequestContextService _requestContext = A.Fake<IRequestContextService>();

        [TestInitialize]
        public void Initialize()
        {
            A.CallTo(() => _requestContext.ServiceContext).Returns(new ServiceContext
            {
                Id = "ebevis-product",
                Name = "eBevis",
                AuthorizationRequirements = new List<Requirement>()
            });
        }

        // ---- Short-circuits: a live check must not call Maskinporten when the local state already decides ----

        [TestMethod]
        public async Task Live_ReturnsDenied_WithoutCallingMaskinporten_WhenLocallyDenied()
        {
            GivenTokenResponse(Envelope(Jwt(ExpPayload(FarFutureExp))));
            var accreditation = GetAccreditation(Altinn3ConsentService.ConsentDenied);

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Denied, result);
            TokenCall().MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Live_ReturnsExpired_WithoutCallingMaskinporten_WhenAccreditationValidToHasPassed()
        {
            GivenTokenResponse(Envelope(Jwt(ExpPayload(FarFutureExp))));
            var accreditation = GetAccreditation("ok");
            accreditation.ValidTo = DateTime.Now.AddMinutes(-1);

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Expired, result);
            TokenCall().MustNotHaveHappened();
        }

        // ---- A consent token is handed out ----

        [TestMethod]
        public async Task Live_ReturnsGranted_WhenLocallyGranted_AndMaskinportenReturnsValidToken()
        {
            GivenTokenResponse(Envelope(Jwt(ExpPayload(FarFutureExp))));
            var accreditation = GetAccreditation("ok");

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Granted, result);
            A.CallTo(() => _tokenRequester.GetMaskinportenConsentToken("test-consent-id-123", "910402021", A<EvidenceCode>._))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Live_ReturnsGranted_WhenLocalStatusIsNull_AndMaskinportenReturnsValidToken()
        {
            // Recovery path: consent given in Altinn, but the receipt callback never reached us.
            GivenTokenResponse(Envelope(Jwt(ExpPayload(FarFutureExp))));
            var accreditation = GetAccreditation(null);

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Granted, result);
        }

        [TestMethod]
        public async Task Live_ReturnsGranted_WhenExpClaimIsNumeric()
        {
            // Real tokens carry exp as a JSON number, not a string.
            GivenTokenResponse(Envelope(Jwt("{\"exp\":" + FarFutureExp + ",\"iss\":\"https://test.maskinporten.no/\"}")));
            var accreditation = GetAccreditation("ok");

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Granted, result);
        }

        [TestMethod]
        public async Task Live_ReturnsGranted_WhenTokenHasNestedClaims()
        {
            // Consent tokens carry structured claims (authorization_details, consumer).
            var payload = "{\"exp\":" + FarFutureExp + ",\"consumer\":{\"authority\":\"iso6523-actorid-upis\",\"ID\":\"0192:958935420\"}," +
                          "\"authorization_details\":[{\"type\":\"urn:altinn:consent\",\"id\":\"test-consent-id-123\"}]}";
            GivenTokenResponse(Envelope(Jwt(payload)));
            var accreditation = GetAccreditation("ok");

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Granted, result);
        }

        [TestMethod]
        public async Task Live_ReturnsExpired_WhenTokenExpIsInThePast()
        {
            GivenTokenResponse(Envelope(Jwt(ExpPayload(PastExp))));
            var accreditation = GetAccreditation("ok");

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Expired, result);
        }

        // ---- Maskinporten refuses to hand out a token ----

        [TestMethod]
        public async Task Live_ReturnsPending_WhenLocalStatusIsNull_AndMaskinportenRejects()
        {
            GivenTokenRequestThrows(new ServiceNotAvailableException("Failed getting consent token from Maskinporten"));
            var accreditation = GetAccreditation(null);

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Pending, result);
        }

        [TestMethod]
        public async Task Live_ReturnsPending_WhenLocalStatusIsNull_AndMaskinportenIsUnreachable()
        {
            GivenTokenRequestThrows(new HttpRequestException("connection refused"));
            var accreditation = GetAccreditation(null);

            var result = await CreateService().Check(accreditation, onlyLocalCheck: false);

            Assert.AreEqual(ConsentStatus.Pending, result);
        }

        private Altinn3ConsentService CreateService()
        {
            return new Altinn3ConsentService(
                TestHelpers.GetHttpClientMock("{}"),
                TestHelpers.GetHttpClientMock("[{}]"),
                A.Fake<ILogger<Altinn3ConsentService>>(),
                A.Fake<IDdCorrespondenceService>(),
                A.Fake<IEntityRegistryService>(),
                A.Fake<IAltinnServiceOwnerApiService>(),
                _requestContext,
                _tokenRequester);
        }

        private FakeItEasy.Configuration.IReturnValueArgumentValidationConfiguration<Task<string>> TokenCall()
        {
            return A.CallTo(() => _tokenRequester.GetMaskinportenConsentToken(A<string>._, A<string>._, A<EvidenceCode>._));
        }

        private void GivenTokenResponse(string response)
        {
            TokenCall().Returns(Task.FromResult(response));
        }

        private void GivenTokenRequestThrows(Exception exception)
        {
            TokenCall().Throws(exception);
        }

        /// <summary>The body the Maskinporten token endpoint returns, which TokenRequesterService passes on unchanged.</summary>
        private static string Envelope(string jwt)
        {
            return "{\"access_token\":\"" + jwt + "\",\"token_type\":\"Bearer\",\"expires_in\":119,\"scope\":\"altinn:consentrequests.read\"}";
        }

        private static string Jwt(string payloadJson)
        {
            return B64Url("{\"alg\":\"RS256\",\"kid\":\"test\"}") + "." + B64Url(payloadJson) + "." + B64Url("signature");
        }

        private static string ExpPayload(string exp)
        {
            return "{\"exp\":\"" + exp + "\"}";
        }

        private static string B64Url(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static Accreditation GetAccreditation(string altinn3ConsentStatus)
        {
            return new Accreditation
            {
                AccreditationId = Guid.NewGuid().ToString(),
                Subject = "910402021",
                Requestor = "958935420",
                SubjectParty = new Party { NorwegianOrganizationNumber = "910402021" },
                RequestorParty = new Party { NorwegianOrganizationNumber = "958935420" },
                ValidTo = DateTime.Now.AddDays(1),
                Altinn3ConsentId = "test-consent-id-123",
                Altinn3ConsentStatus = altinn3ConsentStatus,
                EvidenceCodes = new List<EvidenceCode>
                {
                    new EvidenceCode
                    {
                        EvidenceCodeName = "test",
                        ServiceContext = "eBevis",
                        AuthorizationRequirements = new List<Requirement>
                        {
                            new ConsentRequirement { AltinnResource = "test-resource" }
                        }
                    }
                }
            };
        }
    }
}
