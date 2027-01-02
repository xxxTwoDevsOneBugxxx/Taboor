using System.Globalization;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Services;

/// <summary>
/// Service implementation for sending emails using SMTP
/// </summary>
public class EmailSender : IEmailSender
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _username;
    private readonly string _password;
    private readonly bool _useSsl;
    private readonly IPlatformSettingsService? _platformSettingsService;

    public EmailSender(
      IConfiguration config,
      IPlatformSettingsService? platformSettingsService = null)
    {
        _host = config["GoogleSMTP:Host"] ?? "smtp.gmail.com";
        _port = config.GetValue<int>("GoogleSMTP:Port", 587);
        _username = config["GoogleSMTP:Username"] ?? string.Empty;
        _password = config["GoogleSMTP:Password"] ?? string.Empty;
        _useSsl = config.GetValue<bool>("GoogleSMTP:UseSsl", true);
        _platformSettingsService = platformSettingsService;
    }

    /// <summary>
    /// Sends an email to the specified recipient
    /// </summary>
    /// <param name="email">Recipient email address</param>
    /// <param name="subject">Email subject</param>
    /// <param name="htmlMessage">HTML content of the email</param>
    /// <param name="plainTextMessage">Optional plain-text alternative for OTP parsers and screen readers</param>
    public async Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
    {
        var emailMessage = new MimeMessage();

        var senderName = "Taboor";
        var senderEmail = EmailSettingsDefaults.FallbackSenderEmail;
        string? replyToEmail = null;

        if (_platformSettingsService is not null)
        {
            var emailSettings = await _platformSettingsService.GetEmailSettingsAsync();
            var generalSettings = await _platformSettingsService.GetGeneralSettingsAsync();
            senderName = emailSettings.ResolveSenderName(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, generalSettings);
            senderEmail = emailSettings.ResolveSenderEmail(_username);
            replyToEmail = emailSettings.ReplyToEmail;
        }
        else if (!string.IsNullOrWhiteSpace(_username) && _username.Contains('@', StringComparison.Ordinal))
        {
            senderEmail = _username.Trim();
        }

        // Set From and optional Reply-To
        emailMessage.From.Add(new MailboxAddress(senderName, senderEmail));
        if (!string.IsNullOrWhiteSpace(replyToEmail))
        {
            emailMessage.ReplyTo.Add(MailboxAddress.Parse(replyToEmail));
        }

        // Set To address
        emailMessage.To.Add(MailboxAddress.Parse(email));

        // Set subject and body (sanitize CRLF)
        emailMessage.Subject = (subject ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = htmlMessage
        };
        if (!string.IsNullOrWhiteSpace(plainTextMessage))
        {
            bodyBuilder.TextBody = plainTextMessage;
        }
        emailMessage.Body = bodyBuilder.ToMessageBody();

        using var client = new SmtpClient { Timeout = 15_000 };

        // Connect to SMTP server
        var socketOptions = _useSsl
          ? MailKit.Security.SecureSocketOptions.StartTls
          : MailKit.Security.SecureSocketOptions.None;
        await client.ConnectAsync(_host, _port, socketOptions);

        // Authenticate when credentials are provided
        if (!string.IsNullOrWhiteSpace(_username) && !string.IsNullOrWhiteSpace(_password))
        {
            await client.AuthenticateAsync(_username, _password);
        }

        // Send email
        await client.SendAsync(emailMessage);

        // Disconnect
        await client.DisconnectAsync(true);
    }
}
