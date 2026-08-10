using System.Net;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Errors;

public record UserCreationFailed(List<(string code, string description)> Errors) : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.BadRequest)
{
    private const string DefaultErrorCode = "urn:rip.ge:security:user-creation-failed";
    private const string DefaultMessage = "Failed to Create User";
    private const string DefaultDetails = "One or more errors occurred while creating the user.";
}
