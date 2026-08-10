using System.Net;
using Test.Errors;

namespace Test.Domain.Security.Errors;

public record InvalidCredentials() : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.Unauthorized)
{
    private const string DefaultErrorCode = "urn:Test:security:invalid-credentials";
    private const string DefaultMessage = "Invalid Credentials";
    private const string DefaultDetails = "Username or password are incorrect.";
}
