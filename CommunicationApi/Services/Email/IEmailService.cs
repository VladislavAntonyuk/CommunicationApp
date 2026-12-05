namespace CommunicationApi.Services.Email;

public interface IEmailService
{
    Task Send(string recipient, string subject, string text);
}
