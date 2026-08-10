using rip.ge.Domain.Users.Models;

namespace rip.ge.Domain.Security.Interfaces;

public interface IVerificationTokenSender
{
    Task SendToken(User user, string token);
}
