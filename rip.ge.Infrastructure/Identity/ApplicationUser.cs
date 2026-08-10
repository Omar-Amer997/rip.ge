using Microsoft.AspNetCore.Identity;

namespace rip.ge.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string Name { get; set; }
}
