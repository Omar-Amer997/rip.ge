using Microsoft.AspNetCore.Mvc;
using rip.ge.Api.Security.Mappers;
using rip.ge.Api.Security.Models.Requests;
using rip.ge.Api.Security.Models.Responses;
using rip.ge.Domain.Security.Services;
using rip.ge.Errors;
using rip.ge.Messaging;

namespace rip.ge.Api.Security.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthenticationController(
    AuthenticationService authenticationService,
    IMessagePublisher messagePublisher)
    : ControllerBase
{
    [HttpPost("signup")]
    public async Task<IActionResult> SignUp([FromBody] SignUpRequest request)
    {
        var result = await authenticationService.SignUp(request.MapToDomain());
        if (!result.IsSuccess)
            return StatusCode((int)result.Error!.StatusCode, result.Error);

        await messagePublisher.PublishAsync(
            "user.signed-up",
            new UserSignedUpEvent(result.Value, request.Email, request.UserName, request.Name));

        return Created();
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
