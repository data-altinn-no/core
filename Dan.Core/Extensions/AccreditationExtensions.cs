using Dan.Common.Models;
using Dan.Core.Config;
using Dan.Core.Exceptions;
using Dan.Core.Helpers;

namespace Dan.Core.Extensions;

/// <summary>
/// Accreditation extensions
/// </summary>
public static class AccreditationExtensions
{
    /// <summary>
    /// Get an EvidenceCode from an Accreditation
    /// </summary>
    /// <param name="accreditation">The Accreditation</param>
    /// <param name="evidenceCodeName">The name of the evidence code</param>
    /// <returns>An EvidenceCode</returns>
    public static EvidenceCode GetValidEvidenceCode(this Accreditation accreditation, string evidenceCodeName)
    {
        var evidenceCode = accreditation.EvidenceCodes.FirstOrDefault(x => string.Equals(x.EvidenceCodeName, evidenceCodeName, StringComparison.InvariantCultureIgnoreCase));

        if (evidenceCode == null)
        {
            throw new InvalidEvidenceRequestException();
        }

        return evidenceCode;
    }

    /// <summary>
    /// Get the HMAC for an accreditation
    /// </summary>
    /// <param name="accreditation">The accreditation</param>
    /// <param name="secret">Optional secret to override settings</param>
    /// <returns>The HMAC as a Base64 encoded string</returns>
    public static string GetHmac(this Accreditation accreditation, string? secret = null)
    {
        secret ??= Settings.ConsentValidationSecrets.First();

        var encoding = new System.Text.ASCIIEncoding();
        var hmac = new System.Security.Cryptography.HMACSHA256(encoding.GetBytes(secret));

        return BitConverter.ToString(hmac.ComputeHash(encoding.GetBytes(accreditation.AccreditationId))).Replace("-", String.Empty);
    }

    /// <summary>
    /// Checks a HMAC received from a caller against the HMAC of the accreditation for each of the secrets.
    /// The comparison takes the same time no matter how many characters are correct, and all secrets are
    /// checked even if the first one matches, so the response time does not reveal how close a guess was.
    /// </summary>
    /// <param name="accreditation">The accreditation</param>
    /// <param name="hmac">The HMAC to check, as returned by <see cref="GetHmac"/></param>
    /// <param name="secrets">Optional secrets to override settings</param>
    /// <returns>True if the HMAC matches for one of the secrets</returns>
    public static bool IsValidHmac(this Accreditation accreditation, string? hmac, IEnumerable<string>? secrets = null)
    {
        if (string.IsNullOrEmpty(hmac))
        {
            return false;
        }

        secrets ??= Settings.ConsentValidationSecrets;

        var received = System.Text.Encoding.UTF8.GetBytes(hmac);
        var isValid = false;
        foreach (var secret in secrets)
        {
            var expected = System.Text.Encoding.UTF8.GetBytes(accreditation.GetHmac(secret));

            // FixedTimeEquals returns at once when the lengths differ. That only reveals the length of a
            // SHA-256 hash, which is not secret.
            isValid |= System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, received);
        }

        return isValid;
    }

    /// <summary>
    /// Get an url for an accreditation
    /// </summary>
    /// <param name="accreditation">The accreditation</param>
    /// <returns>The url</returns>
    public static string GetUrl(this Accreditation accreditation)
    {
        return string.Format(Settings.AccreditationCreatedLocationPattern, accreditation.AccreditationId);
    }

    /// <summary>
    /// Populates the SubjectParty and RequestorParty properties if not set (true for legacy accreditations)
    /// </summary>
    /// <param name="accreditation"></param>
    public static void PopulateParties(this Accreditation accreditation)
    {
        if (accreditation.SubjectParty.Id != null && accreditation.RequestorParty.Id != null)
        {
            return;
        }

        var subjectParty = PartyParser.GetPartyFromIdentifier(accreditation.Subject, out var error);
        if (subjectParty == null)
        {
            throw new InvalidSubjectException($"Invalid subject supplied: {error}");
        }

        var requestorParty = PartyParser.GetPartyFromIdentifier(accreditation.Requestor, out error);
        if (requestorParty == null)
        {
            throw new InvalidRequestorException($"Invalid requestor supplied: {error}");
        }


        accreditation.SubjectParty = subjectParty;
        accreditation.RequestorParty = requestorParty;
    }
}
