using Microsoft.AspNetCore.Mvc;
using Test.Api.Security.Mappers;
using Test.Api.Security.Models.Requests;
using Test.Api.Security.Models.Responses;
using Test.Domain.Security.Services;
using Test.Errors;

namespace Test.Api.Security.Controllers;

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
