namespace rip.ge.MessageWorker.Data.Entities;

public class RegisteredUser
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; set; }
}
