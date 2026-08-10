using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Test.Api.Security.Models.Requirements;
using Test.Infrastructure.Identity;

namespace Test.Api.Security.Handlers;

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
