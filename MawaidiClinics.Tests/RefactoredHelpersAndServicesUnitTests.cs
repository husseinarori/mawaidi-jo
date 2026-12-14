using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace MawaidiClinics.Tests;

public sealed class RefactoredHelpersAndServicesUnitTests
{
    [Theory]
    [InlineData("0791234567", true, "0791234567")]
    [InlineData("+962791234567", true, "0791234567")]
    [InlineData("962781234567", true, "0781234567")]
    [InlineData("0779876543", true, "0779876543")]
    [InlineData("0761234567", false, "0761234567")]
    [InlineData("079123", false, "079123")]
    [InlineData("", false, "")]
    [InlineData(null, false, "")]
    public void PhoneNormalizer_ValidatesAndNormalizesJordanNumbers(
        string? raw,
        bool expectedValid,
        string expectedNormalized)
    {
        Assert.Equal(expectedValid, PhoneNormalizer.IsValidJordanPhone(raw));
        Assert.Equal(expectedNormalized, PhoneNormalizer.NormalizeJordanPhone(raw));
    }

    [Fact]
    public void ScheduleValidationHelper_ValidatesWorkingAndBreakWindows()
    {
        var invalidWork = ScheduleValidationHelper.ValidateScheduleWindow(
            true,
            new TimeSpan(17, 0, 0),
            new TimeSpan(9, 0, 0),
            null,
            null);
        Assert.NotNull(invalidWork);

        var invalidBreak = ScheduleValidationHelper.ValidateScheduleWindow(
            true,
            new TimeSpan(9, 0, 0),
            new TimeSpan(17, 0, 0),
            new TimeSpan(14, 0, 0),
            new TimeSpan(13, 0, 0));
        Assert.NotNull(invalidBreak);

        var nonWorkingDayOk = ScheduleValidationHelper.ValidateScheduleWindow(
            false,
            new TimeSpan(17, 0, 0),
            new TimeSpan(9, 0, 0),
            null,
            null);
        Assert.Null(nonWorkingDayOk);

        Assert.NotNull(ScheduleValidationHelper.ValidateLeaveWindow(
            new TimeSpan(12, 0, 0),
            new TimeSpan(11, 0, 0)));
        Assert.Null(ScheduleValidationHelper.ValidateLeaveWindow(
            new TimeSpan(11, 0, 0),
            new TimeSpan(12, 0, 0)));
    }

    [Fact]
    public void DomainMappers_ToClinicSummaryDto_ComputesOpenNowAndActiveDoctorCount()
    {
        var clinic = new Clinic
        {
            Id = 5,
            ClinicCode = "CLN-105",
            NameAr = "عيادة النور",
            NameEn = "Al Noor Clinic",
            Phone = "0790000000",
            IsActive = true,
            CityArea = new CityArea { GovernorateAr = "عمّان", AreaAr = "تلاع العلي" },
            Doctors =
            [
                new Doctor
                {
                    Id = 1,
                    IsActive = true,
                    FullNameAr = "د. أحمد",
                    Schedules =
                    [
                        new DoctorSchedule
                        {
                            DayOfWeek = DayOfWeek.Monday,
                            IsWorkingDay = true,
                            StartTime = new TimeSpan(9, 0, 0),
                            EndTime = new TimeSpan(17, 0, 0),
                            BreakStart = new TimeSpan(13, 0, 0),
                            BreakEnd = new TimeSpan(14, 0, 0)
                        }
                    ]
                },
                new Doctor { Id = 2, IsActive = false, FullNameAr = "د. غير نشط" }
            ]
        };

        // Monday 2026-12-14 10:30 AM -> open
        var duringWork = DomainMappers.ToClinicSummaryDto(clinic, new DateTime(2026, 12, 14, 10, 30, 0));
        Assert.True(duringWork.IsOpenNow);
        Assert.Equal(1, duringWork.DoctorsCount);
        Assert.Equal("عمّان", duringWork.GovernorateAr);

        // Monday 2026-12-14 13:30 -> break (closed)
        var duringBreak = DomainMappers.ToClinicSummaryDto(clinic, new DateTime(2026, 12, 14, 13, 30, 0));
        Assert.False(duringBreak.IsOpenNow);
    }

    [Fact]
    public void BookingResultActionExtensions_MapsSuccessAndErrorResultsConsistently()
    {
        var okResult = BookingOperationResult<string>.Ok("DONE");
        var okAction = Assert.IsType<OkObjectResult>(okResult.ToActionResult());
        Assert.Equal("DONE", okAction.Value);

        var customOk = okResult.ToActionResult(val => new CreatedResult("/api/v1/x", val));
        var created = Assert.IsType<CreatedResult>(customOk);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);

        var failResult = BookingOperationResult<string>.Fail(
            StatusCodes.Status409Conflict,
            "SLOT_CONFLICT",
            "الموعد محجوز مسبقاً");
        var failAction = Assert.IsType<ObjectResult>(failResult.ToActionResult());
        Assert.Equal(StatusCodes.Status409Conflict, failAction.StatusCode);
    }

    [Fact]
    public async Task MediaStorageService_RejectsSpoofedHeaderAndSavesValidPng()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"mawaidi_media_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var env = new StubWebHostEnvironment(tempRoot);
            var svc = new MediaStorageService(env);

            // Spoofed .jpg with plain text bytes
            var spoofBytes = "NOT_AN_IMAGE_PAYLOAD"u8.ToArray();
            await using var spoofStream = new MemoryStream(spoofBytes);
            var spoofFile = new FormFile(spoofStream, 0, spoofBytes.Length, "file", "fake.jpg")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/jpeg"
            };
            var rejected = await svc.SaveDoctorPhotoAsync(1, spoofFile);
            Assert.False(rejected.Succeeded);
            Assert.Null(rejected.RelativeUrl);

            // Valid minimal PNG magic header
            var validPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
            await using var pngStream = new MemoryStream(validPng);
            var pngFile = new FormFile(pngStream, 0, validPng.Length, "file", "avatar.png")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/png"
            };
            var accepted = await svc.SaveDoctorPhotoAsync(42, pngFile);
            Assert.True(accepted.Succeeded);
            Assert.NotNull(accepted.RelativeUrl);
            Assert.StartsWith("/uploads/doctors/doc_42_", accepted.RelativeUrl);

            var expectedDiskPath = Path.Combine(
                tempRoot,
                accepted.RelativeUrl!.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(expectedDiskPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class StubWebHostEnvironment : IWebHostEnvironment
    {
        public StubWebHostEnvironment(string root)
        {
            ContentRootPath = root;
            WebRootPath = root;
            ContentRootFileProvider = new NullFileProvider();
            WebRootFileProvider = new NullFileProvider();
        }

        public string ApplicationName { get; set; } = "MawaidiClinics.Api";
        public IFileProvider ContentRootFileProvider { get; set; }
        public string ContentRootPath { get; set; }
        public string EnvironmentName { get; set; } = "Development";
        public IFileProvider WebRootFileProvider { get; set; }
        public string WebRootPath { get; set; }
    }
}
