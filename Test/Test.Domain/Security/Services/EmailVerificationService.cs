using Test.Domain.Security.Errors;
using Test.Domain.Security.Interfaces;
using Test.Domain.Users.Interfaces;
using Test.Domain.Users.Models;
using Test.Errors;

namespace Test.Domain.Security.Services;

public class EmailVerificationService(
    IUserRepository userRepository,
    IVerificationTokenSender verificationTokenSender)
{
    public async Task<Result> VerifyEmail(Guid userId, string token)
    {
        var user = await userRepository.FindUserById(userId);
        if (user is null)
            return new NotFoundError(nameof(User), userId.ToString());

        var result = await userRepository.ConfirmEmail(user, token);
        return !result.IsSuccess ? new InvalidEmailVerificationToken() : Result.Success;
    }
    
    public async Task<Result> SendVerificationEmail(Guid userId)
    {
        var user = await userRepository.FindUserById(userId);
        if (user is null)
            return new NotFoundError(nameof(User), userId.ToString());
        
        if (user.EmailConfirmed)
            return new EmailAlreadyVerifiedError();

        var token = await userRepository.GenerateEmailVerificationToken(user);
        await verificationTokenSender.SendToken(user, token);
        
        return Result.Success;
    }
}
