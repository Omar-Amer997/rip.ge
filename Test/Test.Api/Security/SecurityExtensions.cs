using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Test.Api.Security.Handlers;
using Test.Api.Security.Models.Configurations;
using Test.Api.Security.Models.Requirements;
using Test.Api.Security.Services;
using Test.Domain.Security.Interfaces;
using Test.Domain.Security.Services;
using Test.Domain.Users.Interfaces;
using Test.Infrastructure;
using Test.Infrastructure.Identity;

namespace Test.Api.Security;

internal static class SecurityExtensions
{
    internal static void AddSecurity(this WebApplicationBuilder builder)
    {
        builder.AddAuthentication();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("ConfirmedEmail", policy => policy.Requirements.Add(new EmailConfirmedRequirement()));
        builder.Services.AddScoped<IAuthorizationHandler, EmailConfirmedHandler>();
        builder.Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 6;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();
        builder.Services.Configure<DataProtectionTokenProviderOptions>(o =>
            o.TokenLifespan = TimeSpan.FromHours(3));
    }
    
    internal static void AddSecurityServices(this IServiceCollection services)
    {
        services.AddScoped<ILoginTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IVerificationTokenSender, VerificationTokenSender>();
        services.AddScoped<SignInManager<ApplicationUser>>();
        services.AddScoped<AuthenticationService>();
        services.AddScoped<EmailVerificationService>();
        services.AddScoped<IUserRepository, UserRepository>();
    }

    internal static void AddSecurityConfigurations(this WebApplicationBuilder builder)
    {
        var jwtSection = builder.Configuration.GetSection("Authentication");
        builder.Services.Configure<JwtConfigurations>(jwtSection);
    }
    
    private static void AddAuthentication(this WebApplicationBuilder builder)
    {
        var jwtConfig = builder.Configuration.GetSection("Authentication").Get<JwtConfigurations>()
                        ?? throw new InvalidOperationException("JwtConfigurations are not set.");

        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtConfig.Issuer,
                    ValidAudience = jwtConfig.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtConfig.SecretKey))
                };
            });
    }
}
