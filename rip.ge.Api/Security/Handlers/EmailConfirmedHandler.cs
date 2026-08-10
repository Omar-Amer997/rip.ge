using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using rip.ge.Api.Security.Models.Requirements;
using rip.ge.Infrastructure.Identity;

namespace rip.ge.Api.Security.Handlers;

public class EmailConfirmedHandler(UserManager<ApplicationUser> userManager)
    : AuthorizationHandler<EmailConfirmedRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        EmailConfirmedRequirement requirement)
    {
        if (!context.User.Identity?.IsAuthenticated ?? true)
            return;

        var user = await userManager.GetUserAsync(context.User);

        if (user is { EmailConfirmed: true })
            context.Succeed(requirement);
    }
}
