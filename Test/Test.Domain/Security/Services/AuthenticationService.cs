using Test.Domain.Security.Errors;
using Test.Domain.Security.Interfaces;
using Test.Domain.Security.Models;
using Test.Domain.Users.Interfaces;
using Test.Errors;

namespace Test.Domain.Security.Services;

public class AuthenticationService(
    IUserRepository userRepository,
    ILoginTokenGenerator loginTokenGenerator,
    EmailVerificationService emailVerificationService)
{
    public async Task<Result> SignUp(SignUpRequest request)
    {
        var result = await userRepository.CreateUser(request.UserName, request.Email, request.Name, request.Password);

        if (!result.IsSuccess)
            return result.Error!;

        return await emailVerificationService.SendVerificationEmail(result.Value);
    }

    public async Task<Result<LoginToken>> SignIn(SignInRequest request)
    {
        var user = await userRepository.FindUserByEmail(request.Email);
        if (user is null)
            return new InvalidCredentials();

        var valid = await userRepository.CheckPassword(user, request.Password);
        if (!valid)
            return new InvalidCredentials();

        var token = await loginTokenGenerator.GenerateToken(user);
        return new LoginToken(token);
    }
}
