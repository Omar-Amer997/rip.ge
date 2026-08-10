using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Users.Models;

namespace rip.ge.Api.Tests.Stubs;

public class VerificationTokenSenderStub : IVerificationTokenSender
{
    private readonly Dictionary<string, (string userId, string token)> _verificationTokens = new();
    private readonly Dictionary<string, int> _verificationTokenCounts = new();
    public Task SendToken(User user, string token)
    {
        _verificationTokens.Remove(user.Email);
        _verificationTokens.Add(user.Email, (user.Id.ToString(), token));
        
        if (_verificationTokenCounts.TryGetValue(user.Email, out var value))
            _verificationTokenCounts[user.Email] = value + 1;
        else
            _verificationTokenCounts[user.Email] = 1;
        return Task.CompletedTask;
    }

    public (string userId, string token)? GetRecord(string email)
    {
        return _verificationTokens.TryGetValue(email, out var record) ? record : null;
    }

    public int GetCount(string email)
    {
        return _verificationTokenCounts.TryGetValue(email, out var value) ? value : 0;
    }

    public void Clear()
    {
        _verificationTokens.Clear();
        _verificationTokenCounts.Clear();
    }
}
