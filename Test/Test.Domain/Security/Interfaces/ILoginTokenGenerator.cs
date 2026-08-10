using Test.Domain.Users.Models;

namespace Test.Domain.Security.Interfaces;

public interface ILoginTokenGenerator
{
    Task<string> GenerateToken(User user);
}
