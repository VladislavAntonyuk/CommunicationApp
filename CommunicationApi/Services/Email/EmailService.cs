using Mailjet.Client;
using Mailjet.Client.Exceptions;
using Mailjet.Client.TransactionalEmails;
using Microsoft.Extensions.Options;

namespace CommunicationApi.Services.Email;

internal class EmailService(IMailjetClient client, IOptions<EmailSettings> options) : IEmailService
{
    public async Task Send(string recipient, string subject, string text)
    {
        var email = new TransactionalEmailBuilder()
            .WithFrom(new SendContact(options.Value.FromEmail))
            .WithSubject(subject)
            .WithTextPart(text)
            .WithTo(new SendContact(recipient))
            .Build();

        var response = await client.SendTransactionalEmailAsync(email);

        var error = response.Messages?.FirstOrDefault()?.Errors?.FirstOrDefault();
        if (error != null)
            throw new MailjetServerException(error.ErrorMessage) { HttpCode = error.StatusCode };
    }
}
