using rip.ge.Api.Tests.Stubs;
using rip.ge.Domain.Messaging.Interfaces;
using rip.ge.Domain.Security.Errors;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Security.Models;
using rip.ge.Domain.Security.Services;
using rip.ge.Domain.Users.Interfaces;
using rip.ge.Domain.Users.Models;
using rip.ge.Errors;

namespace rip.ge.Api.Tests.Messaging;

public sealed class AuthenticationServicePublishesUserRegisteredTests
{
    [Fact]
    public async Task SignUp_PublishesUserRegisteredMessage_WhenSuccessful()
    {
        var userId = Guid.NewGuid();
        var repository = new UserRepositoryStub(userId);
        var publisher = new UserRegisteredMessagePublisherStub();

        var service = new AuthenticationService(
            repository,
            new LoginTokenGeneratorStub(),
            new EmailVerificationService(repository, new VerificationTokenSenderStub()),
            publisher);

        var request = new SignUpRequest(
            Email: "user@rip.ge",
            UserName: "testuser",
            Password: "Password123!",
            Name: "Test User");

        var result = await service.SignUp(request);

        Assert.True(result.IsSuccess);

        var published = Assert.Single(publisher.Published);
        Assert.Equal(userId, published.UserId);
        Assert.Equal(request.Email, published.Email);
        Assert.Equal(request.UserName, published.UserName);
        Assert.Equal(request.Name, published.Name);
        Assert.NotEqual(Guid.Empty, published.MessageId);
        Assert.True(published.OccurredAtUtc <= DateTime.UtcNow);
    }

    [Fact]
    public async Task SignUp_DoesNotPublish_WhenUserCreationFails()
    {
        var repository = new UserRepositoryStub(userId: null);
        var publisher = new UserRegisteredMessagePublisherStub();

        var service = new AuthenticationService(
            repository,
            new LoginTokenGeneratorStub(),
            new EmailVerificationService(repository, new VerificationTokenSenderStub()),
            publisher);

        var request = new SignUpRequest(
            Email: "user@rip.ge",
            UserName: "testuser",
            Password: "Password123!",
            Name: "Test User");

        var result = await service.SignUp(request);

        Assert.False(result.IsSuccess);
        Assert.Empty(publisher.Published);
    }

    private sealed class UserRepositoryStub(Guid? userId) : IUserRepository
    {
        public Task<Result<Guid>> CreateUser(string username, string email, string name, string password)
            => Task.FromResult(userId.HasValue
                ? new Result<Guid>(userId.Value, null)
                : new Result<Guid>(default, new UserCreationFailed([])));

        public Task<User?> FindUserByEmail(string email)
            => Task.FromResult<User?>(CreateUserRecord(userId ?? Guid.NewGuid(), email));

        public Task<User?> FindUserById(Guid id)
            => Task.FromResult<User?>(CreateUserRecord(id, "user@rip.ge"));

        public Task<bool> CheckPassword(User user, string password)
            => Task.FromResult(true);

        public Task<string> GenerateEmailVerificationToken(User user)
            => Task.FromResult("verification-token");

        public Task<Result> ConfirmEmail(User user, string token)
            => Task.FromResult(Result.Success);

        private static User CreateUserRecord(Guid id, string email)
            => new(id, email, "testuser", "Test User", EmailConfirmed: false, [Role.User]);
    }

    private sealed class LoginTokenGeneratorStub : ILoginTokenGenerator
    {
        public Task<string> GenerateToken(User user) => Task.FromResult("token");
    }
}
