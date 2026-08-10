using Microsoft.AspNetCore.Identity;

namespace Test.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string Name { get; set; }
}
