using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>The signed-in rider's job offers and trips. The rider is always the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Rider")]
[Route("api/riders/me")]
public sealed class RiderTripsController(
    ListMyTripOffers listOffers,
    AcceptTripOffer accept,
    DeclineTripOffer decline,
    ListMyTrips listTrips,
    GetMyTrip getTrip,
    RequestHandoverPhotoUpload photoUpload,
    ConfirmHandover confirmHandover,
    ReportCustomerUnavailable customerUnavailable,
    ListGoodsToPassOn goodsToPassOn) : ControllerBase
{
    /// <summary>Goods the rider still has after their trip went to another rider, with the code to read out.</summary>
    [HttpGet("goods-to-pass-on")]
    public async Task<IActionResult> GoodsToPassOn(CancellationToken ct) =>
        Ok(await goodsToPassOn.HandleAsync(User.UserId()!, ct));

    [HttpGet("offers")]
    public async Task<IActionResult> Offers(CancellationToken ct) =>
        Ok(await listOffers.HandleAsync(User.UserId()!, ct));

    [HttpPost("offers/{offerId}/accept")]
    public async Task<IActionResult> Accept(string offerId, CancellationToken ct)
    {
        var result = await accept.HandleAsync(User.UserId()!, offerId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("offers/{offerId}/decline")]
    public async Task<IActionResult> Decline(string offerId, CancellationToken ct)
    {
        var result = await decline.HandleAsync(User.UserId()!, offerId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("trips")]
    public async Task<IActionResult> Trips([FromQuery] string? group, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listTrips.HandleAsync(User.UserId()!, group, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("trips/{tripId}")]
    public async Task<IActionResult> Trip(string tripId, CancellationToken ct)
    {
        var result = await getTrip.HandleAsync(User.UserId()!, tripId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>A pre-signed URL for the photo of the trip's next handover (stage is pickup, dropoff or transfer).</summary>
    [HttpPost("trips/{tripId}/handovers/{stage}/photo")]
    public async Task<IActionResult> HandoverPhoto(string tripId, string stage, [FromBody] HandoverPhotoUploadRequest request, CancellationToken ct)
    {
        var result = await photoUpload.HandleAsync(User.UserId()!, tripId, stage, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Records the handover with the other person's 4-digit code and the uploaded photo.</summary>
    [HttpPost("trips/{tripId}/handovers/{stage}")]
    public async Task<IActionResult> Handover(string tripId, string stage, [FromBody] ConfirmHandoverRequest request, CancellationToken ct)
    {
        var result = await confirmHandover.HandleAsync(User.UserId()!, tripId, stage, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>The customer isn't at their stop (T29). Send your position; you're paid for the attempt.</summary>
    [HttpPost("trips/{tripId}/customer-unavailable")]
    public async Task<IActionResult> CustomerUnavailable(string tripId, [FromBody] CustomerUnavailableRequest request, CancellationToken ct)
    {
        var result = await customerUnavailable.HandleAsync(User.UserId()!, tripId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
