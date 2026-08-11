using rip.ge.Domain.Messaging.Interfaces;
using rip.ge.Domain.Security.Errors;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Security.Models;
using rip.ge.Domain.Users.Interfaces;
using rip.ge.Errors;
using rip.ge.Messaging.Contracts.Messages;

namespace rip.ge.Domain.Security.Services;

public class AuthenticationService(
    IUserRepository userRepository,
    ILoginTokenGenerator loginTokenGenerator,
    EmailVerificationService emailVerificationService,
    IUserRegisteredMessagePublisher userRegisteredMessagePublisher)
{
    public async Task<Result> SignUp(SignUpRequest request)
    {
        var result = await userRepository.CreateUser(request.UserName, request.Email, request.Name, request.Password);

        if (!result.IsSuccess)
            return result.Error!;

        var verificationResult = await emailVerificationService.SendVerificationEmail(result.Value);

        if (!verificationResult.IsSuccess)
            return verificationResult;

        // Publish is best-effort: failures are logged and swallowed by the
        // implementation so a broker outage never changes the signup result.
        await userRegisteredMessagePublisher.PublishAsync(new UserRegisteredMessage(
            MessageId: Guid.NewGuid(),
            UserId: result.Value,
            Email: request.Email,
            UserName: request.UserName,
            Name: request.Name,
            OccurredAtUtc: DateTime.UtcNow));

        return Result.Success;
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
