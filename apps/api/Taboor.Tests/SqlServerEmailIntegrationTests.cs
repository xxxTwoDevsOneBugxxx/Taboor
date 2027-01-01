using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Xunit;

namespace Taboor.Tests;

[Collection("SqlServerShard4")]
[Trait("RequiresSqlServer", "true")]
public class SqlServerEmailIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Minimal real RFC 5321 local TCP SMTP sink to verify actual MailKit SmtpClient submissions
    /// without external network calls.
    /// </summary>
    private sealed class LocalSmtpSink : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private Task? _acceptLoop;

        public int Port { get; }
        public ConcurrentBag<string> ReceivedPayloads { get; } = [];

        public LocalSmtpSink()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _acceptLoop = Task.Run(AcceptAsync);
        }

        private async Task AcceptAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    _ = Task.Run(() => HandleClientAsync(client, _cts.Token));
                }
                catch
                {
                    break;
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
        {
            using var _ = client;
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" };

            await writer.WriteLineAsync("220 localhost ESMTP LocalSmtpSink");

            var inData = false;
            var dataBuilder = new StringBuilder();

            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line is null) break;

                if (inData)
                {
                    if (line == ".")
                    {
                        inData = false;
                        ReceivedPayloads.Add(dataBuilder.ToString());
                        dataBuilder.Clear();
                        await writer.WriteLineAsync("250 2.0.0 Ok: queued");
                    }
                    else
                    {
                        dataBuilder.AppendLine(line);
                    }
                    continue;
                }

                var upper = line.ToUpperInvariant();
                if (upper.StartsWith("EHLO") || upper.StartsWith("HELO"))
                {
                    await writer.WriteLineAsync("250-localhost");
                    await writer.WriteLineAsync("250 SIZE 10485760");
                }
                else if (upper.StartsWith("MAIL FROM:") || upper.StartsWith("RCPT TO:") || upper.StartsWith("NOOP"))
                {
                    await writer.WriteLineAsync("250 2.1.0 Ok");
                }
                else if (upper == "DATA")
                {
                    inData = true;
                    await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                }
                else if (upper == "QUIT")
                {
                    await writer.WriteLineAsync("221 2.0.0 Bye");
                    break;
                }
                else
                {
                    await writer.WriteLineAsync("250 Ok");
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            _listener.Stop();
            if (_acceptLoop is not null)
            {
                try { await _acceptLoop; } catch { /* ignore */ }
            }
            _cts.Dispose();
        }
    }

    private readonly SqlServerLocalDbFactory _baseFactory = new(4);
    private LocalSmtpSink _smtpSink = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _baseFactory.InitializeAsync();
        _smtpSink = new LocalSmtpSink();
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["GoogleSMTP:Host"] = "127.0.0.1",
                    ["GoogleSMTP:Port"] = _smtpSink.Port.ToString(),
                    ["GoogleSMTP:Username"] = "",
                    ["GoogleSMTP:Password"] = "",
                    ["GoogleSMTP:UseSsl"] = "false",
                    ["GoogleSMTP:SenderEmail"] = "noreply@taboor.local",
                    ["GoogleSMTP:SenderName"] = "Taboor Local"
                });
            });
        });
    }

    public async Task DisposeAsync()
    {
        _factory.Dispose();
        await _smtpSink.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = await userManager.FindByEmailAsync("admin@taboor.com")
            ?? throw new InvalidOperationException("Seeded admin@taboor.com not found.");
        var jwt = await tokenService.GenerateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Real_MailKit_Smtp_Submission_Uses_Configured_Sender_Identity_And_Logs_Without_Secrets()
    {
        var adminClient = await CreateAdminClientAsync();

        // Configure bilingual sender identity
        var secRes = await adminClient.GetAsync("/api/platform/settings/sections/email");
        var sec = (await secRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        var putRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/email", new
        {
            expectedConcurrencyStamp = sec.ConcurrencyStamp,
            values = new Dictionary<string, string?>
            {
                [EmailSettingKeys.SenderNameEn] = "Taboor Live SMTP",
                [EmailSettingKeys.SenderNameAr] = "طابور المباشر",
                [EmailSettingKeys.SenderEmail] = "mailer@taboor.local",
                [EmailSettingKeys.ReplyToEmail] = "reply@taboor.local"
            }
        });
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        // Send templated email over real MailKit TCP connection to LocalSmtpSink
        using (var scope = _factory.Services.CreateScope())
        {
            var emailMgmt = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await emailMgmt.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                "sqlserver.verify@example.com",
                "en",
                new Dictionary<string, string?>
                {
                    ["UserName"] = "SQL Tester",
                    ["OtpCode"] = "987654",
                    ["ExpiryMinutes"] = "10"
                },
                deliveryPurpose: "Verification");
        }

        Assert.Single(_smtpSink.ReceivedPayloads);
        var rawMime = _smtpSink.ReceivedPayloads.First();
        Assert.Contains("Taboor Live SMTP", rawMime);
        Assert.Contains("mailer@taboor.local", rawMime);
        Assert.Contains("reply@taboor.local", rawMime);
        Assert.Contains("multipart/alternative", rawMime);
        Assert.Contains("987654", rawMime);

        // Verify delivery log persisted in SQL Server without sensitive OTP value
        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var log = await db.EmailDeliveryLogs
            .OrderByDescending(l => l.CreatedAtUtc)
            .FirstAsync(l => l.TemplateKey == EmailTemplateKeys.EmailVerificationOtp);

        Assert.Equal(EmailDeliveryStatus.Submitted, log.Status);
        Assert.DoesNotContain("987654", log.FallbackReason ?? string.Empty);
        Assert.DoesNotContain("987654", log.SafeFailureSummary ?? string.Empty);
    }

    [Fact]
    public async Task SqlServer_Concurrent_Template_Publish_Prevents_Stale_Overwrite()
    {
        var adminClient = await CreateAdminClientAsync();

        var detailRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}");
        var detail = (await detailRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var draftRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", new
        {
            subjectEn = "Reset v1 - {{PlatformName}}",
            htmlEn = detail.DefaultHtmlEn,
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr
        });
        var draft = (await draftRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        var stamp = draft.Draft!.ConcurrencyStamp;

        var publish1 = adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/publish", new
        {
            expectedDraftConcurrencyStamp = stamp,
            publicationNote = "Concurrent 1"
        });
        var publish2 = adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/publish", new
        {
            expectedDraftConcurrencyStamp = stamp,
            publicationNote = "Concurrent 2"
        });

        var responses = await Task.WhenAll(publish1, publish2);
        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictOrBadCount = responses.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest);
        Assert.Equal(1, okCount);
        Assert.Equal(1, conflictOrBadCount);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var tpl = await db.EmailTemplates
            .SingleAsync(t => t.TemplateKey == EmailTemplateKeys.PasswordResetOtp);
        Assert.NotNull(tpl.ActiveVersionId);
        Assert.Equal(1, tpl.ActiveVersionNumber);
    }

    [Fact]
    public async Task Real_MailKit_Arabic_Submission_And_TestConnection_Unreachable_Work()
    {
        var adminClient = await CreateAdminClientAsync();
        var secRes = await adminClient.GetAsync("/api/platform/settings/sections/email");
        var sec = (await secRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;

        var putRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/email", new
        {
            expectedConcurrencyStamp = sec.ConcurrencyStamp,
            values = new Dictionary<string, string?>
            {
                [EmailSettingKeys.SenderNameEn] = "Taboor EN",
                [EmailSettingKeys.SenderNameAr] = "طابور المباشر",
                [EmailSettingKeys.SenderEmail] = "mailer@taboor.local",
                [EmailSettingKeys.ReplyToEmail] = "reply@taboor.local"
            }
        });
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var emailMgmt = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await emailMgmt.SendTemplatedEmailAsync(
                EmailTemplateKeys.PasswordResetOtp,
                "ar.smtp@example.com",
                "ar",
                new Dictionary<string, string?>
                {
                    ["OtpCode"] = "246810",
                    ["ExpiryMinutes"] = "10"
                },
                deliveryPurpose: "PasswordReset");
        }

        Assert.Contains(_smtpSink.ReceivedPayloads, mime =>
            mime.Contains("mailer@taboor.local") &&
            mime.Contains("reply@taboor.local") &&
            mime.Contains("246810"));

        // Verify TestConnectionAsync against an unreachable port fails safely without leaking secrets
        using var unreachFactory = _baseFactory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GoogleSMTP:Host"] = "127.0.0.1",
                ["GoogleSMTP:Port"] = "1",
                ["GoogleSMTP:Username"] = "mailer@taboor.local",
                ["GoogleSMTP:Password"] = "super-secret-password",
                ["GoogleSMTP:UseSsl"] = "false"
            });
        }));
        var unreachClient = unreachFactory.CreateClient();
        using (var s = unreachFactory.Services.CreateScope())
        {
            var um = s.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var ts = s.ServiceProvider.GetRequiredService<ITokenService>();
            var u = await um.FindByEmailAsync("admin@taboor.com");
            var jwt = await ts.GenerateAccessToken(u!);
            unreachClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        }

        var connRes = await unreachClient.PostAsync("/api/platform/settings/email/test-connection", null);
        Assert.Equal(HttpStatusCode.OK, connRes.StatusCode);
        var body = await connRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("super-secret-password", body);
        var conn = JsonSerializer.Deserialize<ApiResponse<EmailConnectionTestResultDto>>(body, JsonOptions)!.Data!;
        Assert.False(conn.Success);
        Assert.Equal("TemporarilyUnavailable", conn.Status);
    }

    [Fact]
    public async Task SqlServer_Concurrent_Otp_Verification_Enforces_Attempts_Without_500_Or_Overshoot()
    {
        var targetEmail = $"sql-otp-{Guid.NewGuid():N}@taboor.local";
        var anonClient = _factory.CreateClient();

        // Issue OTP via real /api/Auth/send-code on SQL Server
        var sendRes = await anonClient.PostAsJsonAsync("/api/Auth/send-code", new { email = targetEmail });
        Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);

        // Concurrent wrong verification attempts must serialize via sp_getapplock + Serializable tx without 500
        var verifyTasks = Enumerable.Range(0, 4)
            .Select(_ => anonClient.PostAsJsonAsync("/api/Auth/verify-email", new { email = targetEmail, code = "000000" }))
            .ToArray();
        var verifyResponses = await Task.WhenAll(verifyTasks);
        Assert.All(verifyResponses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var otp = await db.OtpCodes.AsNoTracking().SingleAsync(o => o.Email == targetEmail);
        Assert.True(otp.FailedAttempts >= 1);
        Assert.NotNull(otp.LastAttemptAtUtc);
    }
}
