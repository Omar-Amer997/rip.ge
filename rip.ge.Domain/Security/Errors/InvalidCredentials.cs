using System.Net;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Errors;

public record InvalidCredentials() : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.Unauthorized)
{
    private const string DefaultErrorCode = "urn:rip.ge:security:invalid-credentials";
    private const string DefaultMessage = "Invalid Credentials";
    private const string DefaultDetails = "Username or password are incorrect.";
}
