namespace rip.ge.Domain.Users.Models;

public record User(
    Guid Id,
    string Email,
    string Username,
    string Name,
    bool EmailConfirmed,
    List<Role> Roles);
