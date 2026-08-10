using System.Net;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Errors;

public record InvalidEmailVerificationToken() : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.BadRequest)
{
    private const string DefaultErrorCode = "urn:rip.ge:security:invalid-email-verification-token";
    private const string DefaultMessage = "Invalid Email Verification Token";
    private const string DefaultDetails = "The provided email verification token is invalid or has expired.";
}
