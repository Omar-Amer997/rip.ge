using System.Net;
using Test.Errors;

namespace Test.Domain.Security.Errors;

public record EmailAlreadyVerifiedError() : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.Conflict)
{
    private const string DefaultErrorCode = "urn:Test:security:email-already-verified";
    private const string DefaultMessage = "Email Already Verified";
    private const string DefaultDetails = "The email address has already been verified.";
}
