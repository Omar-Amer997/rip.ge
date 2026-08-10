using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using rip.ge.Domain.Security.Services;
using rip.ge.Errors;

namespace rip.ge.Api.Security.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmailVerificationController(EmailVerificationService emailVerificationService)
    : ControllerBase
{
    [HttpPost("verify")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail([FromQuery] string userId, [FromQuery] string token)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(token))
            return BadRequest("User ID and token are required.");
        if (!Guid.TryParse(userId, out var parsedUserId))
            return BadRequest("Invalid User ID format.");

        var result = await emailVerificationService.VerifyEmail(parsedUserId, token);
        return result.Match(
            success => Ok("Email verified successfully"),
            error => StatusCode((int)error.StatusCode, error));
    }

    [HttpPost("resend")]
    [Authorize]
    public async Task<IActionResult> ResendVerificationEmail()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
            return Unauthorized("Failed to authorize user, please sign in again.");

        var result = await emailVerificationService.SendVerificationEmail(parsedUserId);
        return result.Match(
            success => Ok("Verification email sent successfully."),
            error => StatusCode((int)error.StatusCode, error));
    }
}
