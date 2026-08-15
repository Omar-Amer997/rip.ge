using rip.ge.Domain.Security.Errors;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Security.Models;
using rip.ge.Domain.Users.Interfaces;
using rip.ge.Errors;

namespace rip.ge.Domain.Security.Services;

public class AuthenticationService(
    IUserRepository userRepository,
    ILoginTokenGenerator loginTokenGenerator,
    EmailVerificationService emailVerificationService)
{
    public async Task<Result<Guid>> SignUp(SignUpRequest request)
    {
        var result = await userRepository.CreateUser(request.UserName, request.Email, request.Name, request.Password);

        if (!result.IsSuccess)
            return result.Error!;

        var emailResult = await emailVerificationService.SendVerificationEmail(result.Value);
        if (!emailResult.IsSuccess)
            return emailResult.Error!;

        return result.Value;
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
