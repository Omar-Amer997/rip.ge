using System.Net;
using Test.Errors;

namespace Test.Domain.Security.Errors;

public record UserCreationFailed(List<(string code, string description)> Errors) : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.BadRequest)
{
    private const string DefaultErrorCode = "urn:Test:security:user-creation-failed";
    private const string DefaultMessage = "Failed to Create User";
    private const string DefaultDetails = "One or more errors occurred while creating the user.";
}
