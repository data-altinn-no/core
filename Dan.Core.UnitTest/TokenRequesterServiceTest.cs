using System.Diagnostics.CodeAnalysis;
using System.Net;
using Dan.Core.Helpers;
using Dan.Core.Services;
using Dan.Core.UnitTest.Helpers;
using FakeItEasy;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.Caching;
using Polly.Caching.Memory;
using Polly.Registry;

namespace Dan.Core.UnitTest;

[TestClass]
[ExcludeFromCodeCoverage]
public class TokenRequesterServiceTest
{
    private const string ClientId = "test-client-id";
    private const string Scopes = "altinn:consentrequests.read altinn:consentrequests.write";

    // SHA-256 of Scopes as lower case hex, calculated with openssl:
    // printf '%s' "<scopes>" | openssl dgst -sha256
    private const string ScopesSha256 = "ca85d8410dbd0e086dbe864ec4c11e869f096cf9204fd30bc63b5b326a0511c5";

    private readonly MemoryCache _memoryCache = new(new MemoryCacheOptions());
    private int _tokenRequests;

    [TestInitialize]
    public void Initialize()
    {
        // Not part of appsettings.unittest.json
        ConfigurationHelper.ConfigurationRoot["MaskinportenUrl"] = "https://maskinporten.example/";
        ConfigurationHelper.ConfigurationRoot["MaskinportenClientId"] = ClientId;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _memoryCache.Dispose();
    }

    [TestMethod]
    public async Task GetMaskinportenToken_CachesTokenUnderSha256DigestOfScopes()
    {
        var service = CreateService();

        await service.GetMaskinportenToken(Scopes);

        Assert.AreEqual($"mpt_{ClientId}___{ScopesSha256}", _memoryCache.Keys.Single());
    }

    [TestMethod]
    public async Task GetMaskinportenToken_ReusesCachedTokenForSameScopes()
    {
        var service = CreateService();

        var first = await service.GetMaskinportenToken(Scopes);
        var second = await service.GetMaskinportenToken(Scopes);

        Assert.AreEqual(Envelope("token-1"), first);
        Assert.AreEqual(first, second);
        Assert.AreEqual(1, _tokenRequests);
    }

    [TestMethod]
    public async Task GetMaskinportenToken_RequestsSeparateTokenForOtherScopes()
    {
        var service = CreateService();

        var first = await service.GetMaskinportenToken(Scopes);
        var second = await service.GetMaskinportenToken("altinn:consentrequests.read");

        Assert.AreEqual(Envelope("token-1"), first);
        Assert.AreEqual(Envelope("token-2"), second);
    }

    [TestMethod]
    public async Task GetMaskinportenToken_RequestsSeparateTokenForOtherConsumer()
    {
        var service = CreateService();

        var first = await service.GetMaskinportenToken(Scopes, "910402021");
        var second = await service.GetMaskinportenToken(Scopes, "958935420");

        Assert.AreEqual(Envelope("token-1"), first);
        Assert.AreEqual(Envelope("token-2"), second);
    }

    /// <summary>
    /// A service with the same kind of cache policy as in Program.cs, on a memory cache, and a token
    /// endpoint that returns a new token for each request
    /// </summary>
    private TokenRequesterService CreateService()
    {
        var httpClientFactory = A.Fake<IHttpClientFactory>();
        A.CallTo(() => httpClientFactory.CreateClient("SafeHttpClient"))
            .ReturnsLazily(() => TestHelpers.GetHttpClientMock(_ =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(Envelope($"token-{++_tokenRequests}"))
                }));

        var policyRegistry = new PolicyRegistry
        {
            {
                "MaskinportenTokenPolicy",
                Policy.CacheAsync(
                    new MemoryCacheProvider(_memoryCache).AsyncFor<string>(),
                    new Oauth2AccessTokenCachingStrategy())
            }
        };

        return new TokenRequesterService(httpClientFactory, policyRegistry, NullLogger<TokenRequesterService>.Instance);
    }

    /// <summary>The body the Maskinporten token endpoint returns</summary>
    private static string Envelope(string token)
    {
        return "{\"access_token\":\"" + token + "\",\"token_type\":\"Bearer\",\"expires_in\":119}";
    }
}
