using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace MawaidiClinics.Api.Services;

public class NotificationProvidersOptions
{
    public FcmProviderOptions Fcm { get; set; } = new();
    public SmsProviderOptions Sms { get; set; } = new();
    public WhatsappProviderOptions Whatsapp { get; set; } = new();
    public EmailProviderOptions Email { get; set; } = new();
}

public class FcmProviderOptions
{
    public bool Enabled { get; set; }
    public string ProjectId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
}

public class SmsProviderOptions
{
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = "Mawaidi";
}

public class WhatsappProviderOptions
{
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = "https://graph.facebook.com/v20.0";
    public string PhoneNumberId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string TemplateName { get; set; } = "appointment_update";
}

public class EmailProviderOptions
{
    public bool Enabled { get; set; }
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
}

public record NotificationChannelMessage(
    long OutboxMessageId,
    string EventType,
    string IdempotencyKey,
    string CorrelationId,
    int ClinicId,
    int AppointmentId,
    string BookingReference,
    string ClinicNameAr,
    string DoctorNameAr,
    string PatientPhone,
    string? PatientEmail,
    string PreferredLanguage,
    string AppointmentDate,
    string StartTime,
    string Status,
    string? DeviceToken = null);

public record NotificationDispatchResult(
    string Channel,
    string Provider,
    bool Delivered,
    bool SkippedUnconfigured,
    string Detail);

public record NotificationProviderStatusDto(
    string Channel,
    string ProviderName,
    bool Enabled,
    bool CredentialsConfigured,
    string[] RequiredConfigurationKeys);

public interface IFcmNotificationProvider
{
    bool IsConfigured { get; }
    Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default);
}

public interface ISmsNotificationProvider
{
    bool IsConfigured { get; }
    Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default);
}

public interface IWhatsappNotificationProvider
{
    bool IsConfigured { get; }
    Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default);
}

public interface IEmailNotificationProvider
{
    bool IsConfigured { get; }
    Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default);
}

public interface INotificationChannelRouter
{
    Task<IReadOnlyList<NotificationDispatchResult>> DispatchAsync(NotificationChannelMessage message, CancellationToken ct = default);
    IReadOnlyList<NotificationProviderStatusDto> GetProvidersStatus();
}

public class FcmNotificationProvider : IFcmNotificationProvider
{
    private readonly IOptionsMonitor<NotificationProvidersOptions> _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<FcmNotificationProvider> _logger;

    public FcmNotificationProvider(
        IOptionsMonitor<NotificationProvidersOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<FcmNotificationProvider> logger)
    {
        _options = options;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsConfigured
    {
        get
        {
            var cfg = _options.CurrentValue.Fcm;
            return cfg.Enabled && !string.IsNullOrWhiteSpace(cfg.ProjectId) && !string.IsNullOrWhiteSpace(cfg.AccessToken);
        }
    }

    public async Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default)
    {
        var cfg = _options.CurrentValue.Fcm;
        if (!IsConfigured || string.IsNullOrWhiteSpace(message.DeviceToken))
        {
            var reason = !IsConfigured
                ? "FCM disabled or missing Notifications:Fcm credentials"
                : "No device push token registered for patient";
            return new NotificationDispatchResult("FCM", "FirebaseCloudMessaging", false, true, reason);
        }

        var endpoint = string.IsNullOrWhiteSpace(cfg.Endpoint)
            ? $"https://fcm.googleapis.com/v1/projects/{cfg.ProjectId}/messages:send"
            : cfg.Endpoint;

        var client = _httpClientFactory.CreateClient("NotificationChannelClient");
        var payload = new
        {
            message = new
            {
                token = message.DeviceToken,
                notification = new
                {
                    title = NotificationTextFormatter.Title(message),
                    body = NotificationTextFormatter.Body(message)
                },
                data = new Dictionary<string, string>
                {
                    ["eventType"] = message.EventType,
                    ["bookingReference"] = message.BookingReference,
                    ["idempotencyKey"] = message.IdempotencyKey
                }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.AccessToken);
        req.Headers.TryAddWithoutValidation("X-Idempotency-Key", message.IdempotencyKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("FCM delivery failed for {Ref} with status {Status}", message.BookingReference, (int)res.StatusCode);
            throw new HttpRequestException($"FCM failed with HTTP {(int)res.StatusCode}: {err}");
        }

        return new NotificationDispatchResult("FCM", "FirebaseCloudMessaging", true, false, "Delivered");
    }
}

public class SmsNotificationProvider : ISmsNotificationProvider
{
    private readonly IOptionsMonitor<NotificationProvidersOptions> _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SmsNotificationProvider> _logger;

    public SmsNotificationProvider(
        IOptionsMonitor<NotificationProvidersOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<SmsNotificationProvider> logger)
    {
        _options = options;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsConfigured
    {
        get
        {
            var cfg = _options.CurrentValue.Sms;
            return cfg.Enabled && !string.IsNullOrWhiteSpace(cfg.Endpoint) && !string.IsNullOrWhiteSpace(cfg.ApiKey);
        }
    }

    public async Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default)
    {
        var cfg = _options.CurrentValue.Sms;
        if (!IsConfigured || string.IsNullOrWhiteSpace(message.PatientPhone))
        {
            return new NotificationDispatchResult("SMS", "ConfiguredSmsGateway", false, true,
                "SMS provider disabled or missing Notifications:Sms credentials");
        }

        var client = _httpClientFactory.CreateClient("NotificationChannelClient");
        var payload = new
        {
            to = message.PatientPhone,
            senderId = cfg.SenderId,
            text = NotificationTextFormatter.Body(message),
            idempotencyKey = message.IdempotencyKey
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, cfg.Endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);
        req.Headers.TryAddWithoutValidation("Idempotency-Key", message.IdempotencyKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("SMS delivery failed for {Ref} with status {Status}", message.BookingReference, (int)res.StatusCode);
            throw new HttpRequestException($"SMS failed with HTTP {(int)res.StatusCode}: {err}");
        }

        return new NotificationDispatchResult("SMS", "ConfiguredSmsGateway", true, false, "Delivered");
    }
}

public class WhatsappNotificationProvider : IWhatsappNotificationProvider
{
    private readonly IOptionsMonitor<NotificationProvidersOptions> _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WhatsappNotificationProvider> _logger;

    public WhatsappNotificationProvider(
        IOptionsMonitor<NotificationProvidersOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<WhatsappNotificationProvider> logger)
    {
        _options = options;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsConfigured
    {
        get
        {
            var cfg = _options.CurrentValue.Whatsapp;
            return cfg.Enabled
                && !string.IsNullOrWhiteSpace(cfg.PhoneNumberId)
                && !string.IsNullOrWhiteSpace(cfg.AccessToken);
        }
    }

    public async Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default)
    {
        var cfg = _options.CurrentValue.Whatsapp;
        if (!IsConfigured || string.IsNullOrWhiteSpace(message.PatientPhone))
        {
            return new NotificationDispatchResult("WhatsApp", "WhatsAppBusinessCloudApi", false, true,
                "WhatsApp Business API disabled or missing Notifications:Whatsapp credentials");
        }

        var endpoint = $"{cfg.Endpoint.TrimEnd('/')}/{cfg.PhoneNumberId}/messages";
        var client = _httpClientFactory.CreateClient("NotificationChannelClient");
        var payload = new
        {
            messaging_product = "whatsapp",
            to = message.PatientPhone,
            type = "template",
            template = new
            {
                name = cfg.TemplateName,
                language = new { code = message.PreferredLanguage == "en" ? "en" : "ar" }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.AccessToken);
        req.Headers.TryAddWithoutValidation("X-Idempotency-Key", message.IdempotencyKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("WhatsApp delivery failed for {Ref} with status {Status}", message.BookingReference, (int)res.StatusCode);
            throw new HttpRequestException($"WhatsApp failed with HTTP {(int)res.StatusCode}: {err}");
        }

        return new NotificationDispatchResult("WhatsApp", "WhatsAppBusinessCloudApi", true, false, "Delivered");
    }
}

public class EmailNotificationProvider : IEmailNotificationProvider
{
    private readonly IOptionsMonitor<NotificationProvidersOptions> _options;

    public EmailNotificationProvider(IOptionsMonitor<NotificationProvidersOptions> options)
    {
        _options = options;
    }

    public bool IsConfigured
    {
        get
        {
            var cfg = _options.CurrentValue.Email;
            return cfg.Enabled
                && !string.IsNullOrWhiteSpace(cfg.SmtpHost)
                && !string.IsNullOrWhiteSpace(cfg.FromAddress);
        }
    }

    public async Task<NotificationDispatchResult> SendAsync(NotificationChannelMessage message, CancellationToken ct = default)
    {
        var cfg = _options.CurrentValue.Email;
        if (!IsConfigured || string.IsNullOrWhiteSpace(message.PatientEmail))
        {
            return new NotificationDispatchResult("Email", "SmtpEmailProvider", false, true,
                "Email provider disabled, unconfigured, or recipient email missing");
        }

        using var mail = new MailMessage(cfg.FromAddress, message.PatientEmail)
        {
            Subject = NotificationTextFormatter.Title(message),
            Body = NotificationTextFormatter.Body(message),
            IsBodyHtml = false
        };
        mail.Headers.Add("X-Mawaidi-Idempotency-Key", message.IdempotencyKey);

        using var smtp = new SmtpClient(cfg.SmtpHost, cfg.SmtpPort)
        {
            EnableSsl = cfg.UseSsl
        };
        if (!string.IsNullOrWhiteSpace(cfg.Username))
            smtp.Credentials = new NetworkCredential(cfg.Username, cfg.Password);

        await smtp.SendMailAsync(mail, ct);
        return new NotificationDispatchResult("Email", "SmtpEmailProvider", true, false, "Delivered");
    }
}

public class NotificationChannelRouter : INotificationChannelRouter
{
    private readonly IFcmNotificationProvider _fcm;
    private readonly ISmsNotificationProvider _sms;
    private readonly IWhatsappNotificationProvider _whatsapp;
    private readonly IEmailNotificationProvider _email;
    private readonly IOptionsMonitor<NotificationProvidersOptions> _options;

    public NotificationChannelRouter(
        IFcmNotificationProvider fcm,
        ISmsNotificationProvider sms,
        IWhatsappNotificationProvider whatsapp,
        IEmailNotificationProvider email,
        IOptionsMonitor<NotificationProvidersOptions> options)
    {
        _fcm = fcm;
        _sms = sms;
        _whatsapp = whatsapp;
        _email = email;
        _options = options;
    }

    public async Task<IReadOnlyList<NotificationDispatchResult>> DispatchAsync(NotificationChannelMessage message, CancellationToken ct = default)
    {
        var results = new List<NotificationDispatchResult>
        {
            await _fcm.SendAsync(message, ct),
            await _sms.SendAsync(message, ct),
            await _whatsapp.SendAsync(message, ct),
            await _email.SendAsync(message, ct)
        };
        return results;
    }

    public IReadOnlyList<NotificationProviderStatusDto> GetProvidersStatus()
    {
        var cfg = _options.CurrentValue;
        return new[]
        {
            new NotificationProviderStatusDto(
                "FCM",
                "FirebaseCloudMessaging",
                cfg.Fcm.Enabled,
                _fcm.IsConfigured,
                new[] { "Notifications:Fcm:Enabled", "Notifications:Fcm:ProjectId", "Notifications:Fcm:AccessToken" }),
            new NotificationProviderStatusDto(
                "SMS",
                "ConfiguredSmsGateway",
                cfg.Sms.Enabled,
                _sms.IsConfigured,
                new[] { "Notifications:Sms:Enabled", "Notifications:Sms:Endpoint", "Notifications:Sms:ApiKey", "Notifications:Sms:SenderId" }),
            new NotificationProviderStatusDto(
                "WhatsApp",
                "WhatsAppBusinessCloudApi",
                cfg.Whatsapp.Enabled,
                _whatsapp.IsConfigured,
                new[] { "Notifications:Whatsapp:Enabled", "Notifications:Whatsapp:PhoneNumberId", "Notifications:Whatsapp:AccessToken" }),
            new NotificationProviderStatusDto(
                "Email",
                "SmtpEmailProvider",
                cfg.Email.Enabled,
                _email.IsConfigured,
                new[] { "Notifications:Email:Enabled", "Notifications:Email:SmtpHost", "Notifications:Email:SmtpPort", "Notifications:Email:FromAddress" })
        };
    }
}

internal static class NotificationTextFormatter
{
    public static string Title(NotificationChannelMessage m) => m.EventType switch
    {
        Models.OutboxEventTypes.AppointmentCreated => m.PreferredLanguage == "en" ? "Booking Received" : "تم استلام الحجز",
        Models.OutboxEventTypes.AppointmentConfirmed => m.PreferredLanguage == "en" ? "Appointment Confirmed" : "تم تأكيد الموعد",
        Models.OutboxEventTypes.AppointmentRejected => m.PreferredLanguage == "en" ? "Appointment Rejected" : "تعذر قبول الموعد",
        Models.OutboxEventTypes.AppointmentRescheduled => m.PreferredLanguage == "en" ? "Appointment Rescheduled" : "تم تعديل الموعد",
        Models.OutboxEventTypes.AppointmentCancelled => m.PreferredLanguage == "en" ? "Appointment Cancelled" : "تم إلغاء الموعد",
        Models.OutboxEventTypes.AppointmentCompleted => m.PreferredLanguage == "en" ? "Visit Completed" : "تم إتمام الزيارة",
        Models.OutboxEventTypes.AppointmentReminder => m.PreferredLanguage == "en" ? "Appointment Reminder" : "تذكير بموعدك",
        _ => m.PreferredLanguage == "en" ? "Appointment Update" : "تحديث على موعدك"
    };

    public static string Body(NotificationChannelMessage m) => m.PreferredLanguage == "en"
        ? $"Ref {m.BookingReference} with {m.DoctorNameAr} at {m.ClinicNameAr} on {m.AppointmentDate} {m.StartTime}."
        : $"الحجز رقم {m.BookingReference} لدى {m.ClinicNameAr} مع {m.DoctorNameAr} بتاريخ {m.AppointmentDate} الساعة {m.StartTime}.";
}
