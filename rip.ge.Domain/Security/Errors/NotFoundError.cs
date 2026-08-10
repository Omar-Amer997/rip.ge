using System.Net;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Errors;

public record NotFoundError(string EntityName, string EntityId) : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.NotFound)
{
    private const string DefaultErrorCode = "urn:rip.ge:security:not-found-error";
    private const string DefaultMessage = "Entity Not Found";
    private const string DefaultDetails = "The requested entity with the specified ID was not found.";
}
