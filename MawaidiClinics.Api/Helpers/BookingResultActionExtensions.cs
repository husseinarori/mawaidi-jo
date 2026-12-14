using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MawaidiClinics.Api.Helpers;

public static class BookingResultActionExtensions
{
    public static IActionResult ToActionResult<T>(
        this BookingOperationResult<T> result,
        Func<T, IActionResult>? onSuccess = null)
    {
        if (result.Success && result.Data is not null)
        {
            return onSuccess != null ? onSuccess(result.Data) : new OkObjectResult(result.Data);
        }

        return new ObjectResult(new
        {
            error = result.ErrorCode,
            message = result.ErrorMessageAr
        })
        {
            StatusCode = result.HttpStatusCode
        };
    }
}
