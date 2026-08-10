namespace rip.ge.Domain.Security.Models;

public record SignUpRequest(
    string Email,
    string UserName,
    string Password,
    string Name
);
