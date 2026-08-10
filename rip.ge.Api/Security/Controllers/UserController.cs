using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using rip.ge.Infrastructure.Identity;

namespace rip.ge.Api.Security.Controllers;

// For Testing EmailConfirmedHandler
[ApiController]
[Route("api/[controller]")]
public class UserController(
    UserManager<ApplicationUser> userManager)
    : ControllerBase
{
    [HttpGet("me")]
    [Authorize(Policy = "ConfirmedEmail")]
    public async Task<IActionResult> GetCurrentUser()
    {
        var user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound("User not found");
        }

        return Ok(new
        {
            user.Id,
            user.UserName,
            user.Email,
            user.Name,
            user.EmailConfirmed
        });
    }

    [HttpGet("me-unverified")]
    [Authorize]
    public async Task<IActionResult> GetCurrentUserUnverified()
    {
        var user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound("User not found");
        }

        return Ok(new
        {
            user.Id,
            user.UserName,
            user.Email,
            user.Name,
            user.EmailConfirmed
        });
    }
}
