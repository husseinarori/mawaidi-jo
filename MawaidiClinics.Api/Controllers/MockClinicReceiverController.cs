#if DEBUG
using System.Security.Cryptography;
using System.Text;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

/// <summary>
/// محاكاة نظام العيادة (HIS / Clinic Software) لاستقبال إشعارات الـ Webhook والتحقق من توقيع HMAC-SHA256
/// </summary>
[ApiController]
[Route("api/v1/mock-clinic")]
public class MockClinicReceiverController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<MockClinicReceiverController> _logger;
    private readonly IWebHostEnvironment _env;

    public MockClinicReceiverController(AppDbContext db, ILogger<MockClinicReceiverController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    [HttpPost("webhook")]
    public async Task<IActionResult> ReceiveWebhook(CancellationToken ct)
    {
        if (!_env.IsDevelopment())
            return NotFound();
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(ct);
        Request.Body.Position = 0;

        var signatureHeader = Request.Headers["X-Mawaidi-Signature-256"].ToString();
        var eventType = Request.Headers["X-Mawaidi-Event"].ToString();
        var deliveryId = Request.Headers["X-Mawaidi-Delivery-Id"].ToString();

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == 1, ct);
        if (clinic == null) return NotFound();

        var expectedSig = "sha256=" + ComputeHmacSha256(rawBody, clinic.WebhookSecret);
        var isValidSignature = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(signatureHeader),
            Encoding.UTF8.GetBytes(expectedSig)
        );

        if (!isValidSignature)
        {
            _logger.LogWarning("Invalid HMAC signature on webhook {DeliveryId}", deliveryId);
            return Unauthorized(new { message = "توقيع HMAC غير صحيح" });
        }

        _logger.LogInformation("Verified Webhook [{EventType}] DeliveryId={DeliveryId}",
            eventType, deliveryId);

        return Ok(new
        {
            received = true,
            signatureVerified = true,
            deliveryId,
            eventType,
            externalClinicAppointmentId = $"HIS-APPT-{Random.Shared.Next(10000, 99999)}"
        });
    }

    private static string ComputeHmacSha256(string payload, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }
}
#endif
