using rip.ge.Domain.Users.Models;

namespace rip.ge.Domain.Security.Interfaces;

public interface ILoginTokenGenerator
{
    Task<string> GenerateToken(User user);
}
