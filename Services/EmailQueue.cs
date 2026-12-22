using System.Threading.Channels;

namespace KerzelPay.Services
{
    /// <summary>
    /// Sends emails in the background, one after the other. A page that waits for a slow mail server looks stuck
    /// after the money has already moved, and the customer presses the button again.
    /// </summary>
    public class EmailQueue : BackgroundService, IEmailService
    {
        private readonly Channel<(string To, string Subject, string Html)> _emails =
            Channel.CreateUnbounded<(string, string, string)>();
        private readonly SmtpEmailService _smtp;

        public EmailQueue(SmtpEmailService smtp)
        {
            _smtp = smtp;
        }

        public Task SendAsync(string toEmail, string subject, string htmlBody)
        {
            _emails.Writer.TryWrite((toEmail, subject, htmlBody));
            return Task.CompletedTask;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var email in _emails.Reader.ReadAllAsync(stoppingToken))
            {
                await _smtp.SendAsync(email.To, email.Subject, email.Html); // logs a failure, never throws
            }
        }
    }
}
