using System.Net;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Errors;

public record EmailAlreadyVerifiedError() : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.Conflict)
{
    private const string DefaultErrorCode = "urn:rip.ge:security:email-already-verified";
    private const string DefaultMessage = "Email Already Verified";
    private const string DefaultDetails = "The email address has already been verified.";
}
