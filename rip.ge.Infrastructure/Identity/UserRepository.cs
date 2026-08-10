using Microsoft.AspNetCore.Identity;
using rip.ge.Domain.Security.Errors;
using rip.ge.Domain.Users.Interfaces;
using rip.ge.Domain.Users.Models;
using rip.ge.Errors;

namespace rip.ge.Infrastructure.Identity;

public class UserRepository(UserManager<ApplicationUser> userManager) : IUserRepository
{
    public async Task<Result<Guid>> CreateUser(string username, string email, string name, string password)
    {
        var user = new ApplicationUser
        {
            UserName = username,
            Email = email,
            Name = name
        };
        
        var identityResult = await userManager.CreateAsync(user, password); 
        
        if (identityResult.Succeeded)
            return user.Id;

        return new UserCreationFailed(identityResult.Errors.Select(x => (x.Code, x.Description)).ToList());
    }
    public async Task<User?> FindUserByEmail(string email)
    {
        var user = await userManager.FindByEmailAsync(email);
        
        if (user is null)
            return null;
        
        var userRoles = await userManager.GetRolesAsync(user);
        return new User(user.Id, user.Email!, user.UserName!, user.Name, user.EmailConfirmed, userRoles.Select(r =>
        {
            Enum.TryParse(r, out Role o);
            return o;
        }).ToList());
    }
    
    public async Task<User?> FindUserById(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        
        if (user is null)
            return null;
        
        var userRoles = await userManager.GetRolesAsync(user);
        return new User(user.Id, user.Email!, user.UserName!, user.Name, user.EmailConfirmed, userRoles.Select(r =>
        {
            Enum.TryParse(r, out Role o);
            return o;
        }).ToList());
    }
    
    public async Task<bool> CheckPassword(User user, string password)
    {
        var applicationUser = await userManager.FindByIdAsync(user.Id.ToString());
        return await userManager.CheckPasswordAsync(applicationUser!, password);
    }

    public async Task<string> GenerateEmailVerificationToken(User user)
    {
        var applicationUser = userManager.Users.FirstOrDefault(u => u.Id == user.Id);
        return await userManager.GenerateEmailConfirmationTokenAsync(applicationUser!);
    }

    public async Task<Result> ConfirmEmail(User user, string token)
    {
        var applicationUser = userManager.Users.FirstOrDefault(u => u.Id == user.Id);
        var identityResult = await userManager.ConfirmEmailAsync(applicationUser!, token);
        
        if (identityResult.Succeeded)
            return Result.Success;

        return new InvalidEmailVerificationToken();
    }
}
