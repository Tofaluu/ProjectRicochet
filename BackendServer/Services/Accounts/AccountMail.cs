using System.Net.Http.Headers;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace BackendServer.Services;

public interface IAccountMail
{
    bool Enabled { get; }
    bool TrySend(string address, string code, bool reset, DateTime expires);
}

/// <summary>The daily reminder by email, through the same provider and queue as the account codes.</summary>
public interface IReminderMail
{
    bool Enabled { get; }
    bool TrySendReminder(string address, string subject, string text, string stopUrl, DateTime expires);
}

public sealed class AccountMail : BackgroundService, IAccountMail, IReminderMail
{
    private readonly Channel<Message> _queue = Channel.CreateBounded<Message>(32);
    private readonly IHttpClientFactory _clients;
    private readonly AccountOptions _options;
    private readonly bool _local;
    private readonly TimeProvider _time;
    private readonly ILogger<AccountMail> _log;

    private sealed record Message(string Address, string Subject, string Text, DateTime Expires, string? StopUrl = null);

    public AccountMail(IHttpClientFactory clients, IOptions<AccountOptions> options, IHostEnvironment environment,
        TimeProvider time, ILogger<AccountMail> log)
    {
        _clients = clients;
        _options = options.Value;
        _local = environment.IsDevelopment() && _options.UseLocalEmail;
        _time = time;
        _log = log;
    }

    public bool Enabled => _local || (!string.IsNullOrWhiteSpace(_options.ResendApiKey) &&
        !string.IsNullOrWhiteSpace(_options.EmailFrom));

    public bool TrySend(string address, string code, bool reset, DateTime expires) => TryQueue(new Message(address,
        reset ? "Reset your Ricochet password" : "Verify your Ricochet email",
        $"Your Ricochet code is {code}. It expires 15 minutes after you requested it.\n\nIf you didn't request this code, you can ignore this email.",
        expires));

    public bool TrySendReminder(string address, string subject, string text, string stopUrl, DateTime expires) =>
        TryQueue(new Message(address, subject, $"{text}\n\nStop these emails: {stopUrl}", expires, stopUrl));

    private bool TryQueue(Message message)
    {
        if (!Enabled)
            return false;
        if (_queue.Writer.TryWrite(message))
            return true;
        _log.LogWarning("Account email queue is full");
        return false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            if (message.Expires <= _time.GetUtcNow().UtcDateTime)
                continue;
            if (_local)
            {
                _log.LogInformation("Local mail to {Email}: {Subject}. {Text}", message.Address, message.Subject, message.Text);
                continue;
            }
            try
            {
                using var client = _clients.CreateClient(nameof(AccountMail));
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ResendApiKey);
                request.Content = JsonContent.Create(new
                {
                    from = _options.EmailFrom,
                    to = new[] { message.Address },
                    subject = message.Subject,
                    text = message.Text,
                    // Mail apps show their own "unsubscribe" button for these (RFC 8058).
                    headers = message.StopUrl == null ? null : new Dictionary<string, string>
                    {
                        ["List-Unsubscribe"] = $"<{message.StopUrl}>",
                        ["List-Unsubscribe-Post"] = "List-Unsubscribe=One-Click",
                    },
                }, options: new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
                {
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                });
                using var result = await client.SendAsync(request, stoppingToken);
                if (!result.IsSuccessStatusCode)
                    _log.LogWarning("Account email provider returned HTTP {Status}", (int)result.StatusCode);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogWarning("Account email delivery failed: {ErrorType}", e.GetType().Name);
            }
        }
    }
}
