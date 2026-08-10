using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using rip.ge.Api.Security.Models.Configurations;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Users.Models;

namespace rip.ge.Api.Security.Services;

public class JwtTokenGenerator: ILoginTokenGenerator
{
    private readonly JwtConfigurations _configurations;
    
    public JwtTokenGenerator(IOptions<JwtConfigurations> configurations)
    {
        ArgumentNullException.ThrowIfNull(configurations);
        _configurations = configurations.Value ?? throw new ArgumentNullException(nameof(_configurations));
    }
    
    public Task<string> GenerateToken(User user)
    {
        var securityKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_configurations.SecretKey));

        var signingCredentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
        var claimsForToken = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email!),
            new(JwtRegisteredClaimNames.UniqueName, user.Username!),
            new(JwtRegisteredClaimNames.Name, user.Name),
            new(JwtRegisteredClaimNames.EmailVerified, user.EmailConfirmed.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString())
        };
        claimsForToken.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role.ToString())));

        var jwt = new JwtSecurityToken(
            _configurations.Issuer,
            _configurations.Audience,
            claimsForToken,
            DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(_configurations.TokenExpirationMinutes),
            signingCredentials
        );
        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.WriteToken(jwt);

        return Task.FromResult(token);
    }
}
