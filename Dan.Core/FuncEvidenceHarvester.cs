using System.Net;
using Dan.Common.Enums;
using Dan.Common.Models;
using Dan.Core.Exceptions;
using Dan.Core.Extensions;
using Dan.Core.Helpers;
using Dan.Core.Services.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Dan.Core
{
    /// <summary>
    /// The Azure Function being the proxy of calls to the various evidence sources
    /// </summary>
    public class FuncEvidenceHarvester
    {
        private readonly IEvidenceHarvesterService _evidenceHarvesterService;
        private readonly IAccreditationRepository _accreditationRepository;
        private readonly IRequestContextService _requestContextService;
        private readonly IAuthorizationRequestValidatorService _authorizationRequestValidatorService;
        private readonly ILogger<FuncEvidenceHarvester> _logger;

        public FuncEvidenceHarvester(IRequestContextService requestContextService,
                                     IAuthorizationRequestValidatorService authorizationRequestValidatorService,
                                     IEvidenceHarvesterService evidenceHarvesterService,
                                     IAccreditationRepository accreditationRepository,
                                     ILoggerFactory loggerFactory)
        {
            _authorizationRequestValidatorService = authorizationRequestValidatorService;
            _evidenceHarvesterService = evidenceHarvesterService;
            _accreditationRepository = accreditationRepository;
            _requestContextService = requestContextService;
            _logger = loggerFactory.CreateLogger<FuncEvidenceHarvester>();
        }

        /// <summary>
        /// The function entry point
        /// </summary>
        /// <param name="req">
        /// The HTTP request. This is internally available only.
        /// </param>
        /// <param name="accreditationId">
        /// The accreditation id this relates to.
        /// </param>
        /// <param name="evidenceCodeName">
        /// The evidence code requested.
        /// </param>
        /// <returns>
        /// The <see cref="HttpResponseMessage"/>.
        /// </returns>
        [Function("EvidenceHarvester")]
        public async Task<HttpResponseData> RunAsync(
            [HttpTrigger(AuthorizationLevel.Function, "get", Route = "evidence/{accreditationId}/{evidenceCodeName}")]
            HttpRequestData req,
            string accreditationId,
            string evidenceCodeName)
        {
            await _requestContextService.BuildRequestContext(req);

            var accreditation = await _accreditationRepository.GetAccreditationAsync(accreditationId,
                _requestContextService.AuthenticatedOrgNumber);
            if (accreditation == null)
            {
                throw new NonExistentAccreditationException(
                    "The supplied accreditation id was not found or authorization for it failed");
            }

            var authorizationRequest = GetAuthorizationRequest(accreditation);
            await _authorizationRequestValidatorService.Validate(authorizationRequest);
            var evidenceCodeForHarvest = accreditation.GetValidEvidenceCode(evidenceCodeName);

            // The validation only fails when no dataset in the accreditation can be given. A dataset with a requirement
            // that is skipped rather than denied is left out of the validated request, and is not to be given here
            if (_authorizationRequestValidatorService.GetSkippedEvidenceCodes()
                .TryGetValue(evidenceCodeForHarvest.EvidenceCodeName, out var unmetRequirement))
            {
                throw new AuthorizationFailedException(
                    $"{evidenceCodeForHarvest.EvidenceCodeName}: An authorization requirement is no longer met ({unmetRequirement.GetType().Name})");
            }

            var response = req.CreateResponse(HttpStatusCode.OK);
            
            if (evidenceCodeForHarvest.Values.Any(x => x.ValueType == EvidenceValueType.Binary))
            {
                // Binary content, "stream" response to client, This is not actually streaming, as 
                // the HttpResponseData representation does not provide access to the actual HttpRequest. 
                response.Headers.Add("Content-Type", "application/octet-stream");
                var upstreamResponse = await _evidenceHarvesterService.HarvestStream(evidenceCodeName, accreditation,
                    _requestContextService.GetEvidenceHarvesterOptionsFromRequest());

                await upstreamResponse.CopyToAsync(response.Body);
            }
            else
            {
                var evidence = await _evidenceHarvesterService.Harvest(evidenceCodeName, accreditation,
                    _requestContextService.GetEvidenceHarvesterOptionsFromRequest());

                if (req.HasQueryParam("envelope") && !req.GetBoolQueryParam("envelope"))
                {
                    await response.SetUnenvelopedEvidenceValuesAsync(evidence.EvidenceValues,
                        req.GetQueryParam(JmesPathTransfomer.QueryParameter));
                }
                else
                {
                    await response.SetEvidenceAsync(evidence);
                }
            }

            // Save timestamp and evidencecode name for statistics
            accreditation.DataRetrievals.Add(new DataRetrieval()
                { EvidenceCodeName = evidenceCodeName, TimeStamp = DateTime.Now });

            await _accreditationRepository.UpdateAccreditationAsync(accreditation);

            _logger.DanLog(accreditation, LogAction.DatasetRetrieved, evidenceCodeName);

            return response;
        }

        private static AuthorizationRequest GetAuthorizationRequest(Accreditation accreditation)
        {
            var listOfEvidenceRequests = new List<EvidenceRequest>();
            foreach (var ec in accreditation.EvidenceCodes)
            {
                listOfEvidenceRequests.Add(new EvidenceRequest()
                {
                    EvidenceCodeName = ec.EvidenceCodeName,
                    Parameters = ec.Parameters
                });
            }

            return new AuthorizationRequest()
            {
                Requestor = accreditation.Requestor,
                Subject = accreditation.Subject,
                EvidenceRequests = listOfEvidenceRequests,
                FromEvidenceHarvester = true
            };
        }
    }
}
