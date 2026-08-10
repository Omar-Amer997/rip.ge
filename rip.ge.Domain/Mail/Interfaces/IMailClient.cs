namespace rip.ge.Domain.Mail.Interfaces;

public interface IMailClient
{
    Task Send(Models.Mail mail);
}
