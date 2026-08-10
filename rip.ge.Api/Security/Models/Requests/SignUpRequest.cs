namespace rip.ge.Api.Security.Models.Requests;

public record SignUpRequest(
    string Email,
    string UserName,
    string Password,
    string Name
);
