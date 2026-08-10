using System.Net;
using Test.Errors;

namespace Test.Domain.Security.Errors;

public record NotFoundError(string EntityName, string EntityId) : Error(
    DefaultErrorCode,
    DefaultMessage,
    DefaultDetails,
    HttpStatusCode.NotFound)
{
    private const string DefaultErrorCode = "urn:Test:security:not-found-error";
    private const string DefaultMessage = "Entity Not Found";
    private const string DefaultDetails = "The requested entity with the specified ID was not found.";
}
