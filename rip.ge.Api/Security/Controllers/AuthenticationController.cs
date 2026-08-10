using Microsoft.AspNetCore.Mvc;
using rip.ge.Api.Security.Mappers;
using rip.ge.Api.Security.Models.Requests;
using rip.ge.Api.Security.Models.Responses;
using rip.ge.Domain.Security.Services;
using rip.ge.Errors;

namespace rip.ge.Api.Security.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthenticationController(AuthenticationService authenticationService)
    : ControllerBase
{
    [HttpPost("signup")]
    public async Task<IActionResult> SignUp([FromBody] SignUpRequest request)
    {
        var result = await authenticationService.SignUp(request.MapToDomain());
        return result.Match(
            success => Created(),
            error => StatusCode((int)error.StatusCode, error));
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
