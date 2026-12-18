using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Converters;
using Service.Ann.Batch.Api.Domain.Dtos.As400;
using Service.Ann.Batch.Api.Infrastructure.Configuration;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Service.Ann.Batch.Api.Features.Batches;

#region COMMAND

public record GetBatchShippingByItemCommand(
    string Fo,
    int FoLine,
    string ItemCode
) : IRequest<SuccessResponse<ShippingDto>>;

#endregion

#region RESPONSE DTO

public class ShippingDetailResponse
{
    [JsonPropertyName("succeeded")]
    public bool Succeeded { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("data")]
    public List<ShippingDto>? Data { get; set; }
}

#endregion

#region VALIDATOR

public sealed class GetBatchShippingByItemValidator
    : AbstractValidator<GetBatchShippingByItemCommand>
{
    public GetBatchShippingByItemValidator()
    {
        RuleFor(x => x.Fo)
            .NotEmpty()
            .WithMessage("FO is required.");

        RuleFor(x => x.FoLine)
            .NotEmpty()
            .GreaterThan(0)
            .WithMessage("FoLine is required.");

        RuleFor(x => x.ItemCode)
            .NotEmpty()
            .WithMessage("ItemCode is required.");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchShippingByItemController(IMediator mediator)
    : ControllerBase
{
    [HttpPost("get-shipping-by-item")]
    public async Task<IActionResult> Post(
        [FromBody] GetBatchShippingByItemCommand command,
        CancellationToken ct)
    {
        var response = await mediator.Send(command, ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class GetBatchShippingByItemHandler(
    AppDbContext dbContext,
    IHttpClientFactory httpClientFactory,
    ILogger<GetBatchShippingByItemHandler> logger,
    IOptions<ApiSettings> apiSettings)
    : IRequestHandler<GetBatchShippingByItemCommand, SuccessResponse<ShippingDto>>
{
    private const string ApiKey = "gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA_gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA-SeG";
    private readonly string _AS400BaseUrl = apiSettings.Value.AS400BaseUrl;

    public async Task<SuccessResponse<ShippingDto>> Handle(
        GetBatchShippingByItemCommand request,
        CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.Add("x-api-key", ApiKey);

        var response = await client.GetAsync(
            $"{_AS400BaseUrl}/shipping-detail/{request.Fo.Trim()}",
            ct);

        if (!response.IsSuccessStatusCode)
            throw new Exception("Announcement API failed");

        var json = await response.Content.ReadAsStringAsync(ct);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new NullableDateTimeConverter());

        var result = JsonSerializer.Deserialize<ShippingDetailResponse>(json, options);

        if (result?.Data == null || !result.Data.Any())
            throw new Exception("No shipping data found");

        var targetItemCode = request.ItemCode.Trim();

        // 1. Coincidencia exacta por itemCode (case-insensitive), o parcial si se envía prefijo
        var matchedItem = result.Data.FirstOrDefault(x =>
                x.ItemCode.Trim().Equals(targetItemCode, StringComparison.OrdinalIgnoreCase))
            ?? result.Data.FirstOrDefault(x =>
                x.ItemCode.Contains(targetItemCode, StringComparison.OrdinalIgnoreCase));

        if (matchedItem is null)
        {
            return new SuccessResponse<ShippingDto>(
                null!,
                $"ItemCode '{request.ItemCode}' not found for FO {request.Fo}");
        }

        // Localizar el registro en Batches por FO y FoLine recibido como parámetro
        var entity = await dbContext.Batches
            .AsTracking()
            .FirstOrDefaultAsync(
                x => x.Fo == request.Fo &&
                     x.FoLineNum == request.FoLine,
                ct);

        if (entity is not null)
        {
            entity.Item = matchedItem.ItemCode;
            //entity.FoLineNum ??= matchedItem.FoLineNum;
            //entity.Quantity ??= matchedItem.FoLineQuantity;
            entity.ShipTracking = matchedItem.TrackingNumber;
            entity.AddressName = matchedItem.AddressName;
            entity.ShipAddress = matchedItem.AddressLine1;
            entity.ShipAddress2 = matchedItem.AddressLine2;
            entity.ShipAddress3 = matchedItem.AddressLine3;
            entity.School = matchedItem.SchoolName;
            entity.SchoolNum = matchedItem.SchoolNum;
            entity.ShipCity = matchedItem.City;
            entity.ShipState = matchedItem.State;
            entity.ShipCode = matchedItem.ZipCode;
            entity.ShipDate = matchedItem.ShippingDt;
            entity.StudentName = matchedItem.FullName;
            entity.StudentLastName = matchedItem.LastName;

            if (!string.IsNullOrWhiteSpace(matchedItem.TrackingNumber))
            {
                entity.Status = "Shipped";
            }

            dbContext.Batches.Update(entity);
            await dbContext.SaveChangesAsync(ct);
        }

        logger.LogInformation(
            "Shipping detail retrieved for FO {Fo} and ItemCode {ItemCode} (Line {Line})",
            request.Fo,
            matchedItem.ItemCode,
            matchedItem.FoLineNum);

        return new SuccessResponse<ShippingDto>(
            matchedItem,
            "Shipping detail retrieved successfully");
    }
}

#endregion

