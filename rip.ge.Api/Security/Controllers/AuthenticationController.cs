using Microsoft.AspNetCore.Mvc;
using rip.ge.Api.Security.Mappers;
using rip.ge.Api.Security.Models.Requests;
using rip.ge.Api.Security.Models.Responses;
using rip.ge.Domain.Security.Services;
using rip.ge.Errors;
using rip.ge.Messaging;
using rip.ge.Messaging.Contracts;
using rip.ge.Messaging.Publishing;

namespace rip.ge.Api.Security.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthenticationController(
    AuthenticationService authenticationService,
    IMessageBusPublisher messageBusPublisher,
    ILogger<AuthenticationController> logger)
    : ControllerBase
{
    [HttpPost("signup")]
    public async Task<IActionResult> SignUp([FromBody] SignUpRequest request)
    {
        var result = await authenticationService.SignUp(request.MapToDomain());
        if (result.IsSuccess)
            await PublishUserRegisteredAsync(request, result.Value);
        return result.Match(
            success => Created(),
            error => StatusCode((int)error.StatusCode, error));
    }

    private async Task PublishUserRegisteredAsync(SignUpRequest request, Guid userId)
    {
        try
        {
            await messageBusPublisher.PublishAsync(
                new UserRegistered(userId, request.UserName, request.Email, request.Name, DateTimeOffset.UtcNow));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to publish {MessageType} for user {UserId}", MessageTypes.UserRegistered, userId);
        }
    }

    [HttpPost("signin")]
    public async Task<ActionResult<SignInResponse>> SignIn([FromBody] SignInRequest request)
    {
        var result = await authenticationService.SignIn(request.MapToDomain());
        return result.Match(
            value => Ok(value.MapToApi()),
            error => StatusCode((int)error.StatusCode, error));
    }
}
