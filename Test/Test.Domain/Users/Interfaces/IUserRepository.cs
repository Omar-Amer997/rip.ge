using Test.Domain.Users.Models;
using Test.Errors;

namespace Test.Domain.Users.Interfaces;

public interface IUserRepository
{
    Task<Result<Guid>> CreateUser(string username, string email, string name, string password);
    Task<User?> FindUserByEmail(string email);
    Task<User?> FindUserById(Guid id);
    Task<bool> CheckPassword(User user, string password);
    Task<string> GenerateEmailVerificationToken(User user);
    Task<Result> ConfirmEmail(User user, string token);
}
