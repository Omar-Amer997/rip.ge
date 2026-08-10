using Test.Domain.Users.Models;

namespace Test.Domain.Security.Interfaces;

public interface IVerificationTokenSender
{
    Task SendToken(User user, string token);
}
