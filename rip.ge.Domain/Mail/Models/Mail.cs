namespace rip.ge.Domain.Mail.Models;

public record Mail(string Subject, string Body, List<Recipient> Recipients);

public record Recipient(string Name, string Email);
