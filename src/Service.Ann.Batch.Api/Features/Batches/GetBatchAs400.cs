
using FluentValidation;
using global::Service.Ann.Batch.Api.Application.Wrappers;
using global::Service.Ann.Batch.Api.Infrastructure.Persistence;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Service.Ann.Batch.Api.Domain.Dtos.As400;
using Service.Ann.Batch.Api.Infrastructure.Configuration;
using System.Text.Json;

namespace Service.Ann.Batch.Api.Features.Batch;

#region COMMAND

public record GetBatchAs400Command(
    string Fo,
    int FoLineNum
) : IRequest<SuccessResponse<string>>;

#endregion

#region VALIDATOR

public sealed class GetBatchAs400Validator
    : AbstractValidator<GetBatchAs400Command>
{
    public GetBatchAs400Validator()
    {
        RuleFor(x => x.Fo)
            .NotEmpty()
            .WithMessage("FO is required.");

        RuleFor(x => x.FoLineNum)
            .GreaterThan(0)
            .WithMessage("FoLineNum is required.");
    }
}

#endregion

#region RESPONSE DTO

public class AnnAs400Response
{
    public bool Succeeded { get; set; }

    public string Message { get; set; } = "";

    public OrderDto? Data { get; set; }
}
#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchAs400Controller(IMediator mediator)
    : ControllerBase
{
    [HttpPost("get-as400")]
    public async Task<IActionResult> Post(
        [FromBody] GetBatchAs400Command command,
        CancellationToken ct)
    {
        var response = await mediator.Send(command, ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class GetBatchAs400Handler(
    AppDbContext dbContext,
    IHttpClientFactory httpClientFactory,
    ILogger<GetBatchAs400Handler> logger,
    IOptions<ApiSettings> apiSettings)
    : IRequestHandler<GetBatchAs400Command, SuccessResponse<string>>
{
    private string _ApiKey = "gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA_gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA-SeG";
    private readonly string _AS400BaseUrl = apiSettings.Value.AS400BaseUrl;
    public async Task<SuccessResponse<string>> Handle(
        GetBatchAs400Command request,
        CancellationToken ct)
    {
        var fo = request.Fo.Trim();

        var entity = await dbContext.Batches
            .AsTracking()
            .FirstOrDefaultAsync(
                x => x.Fo == fo && x.FoLineNum == request.FoLineNum,
                ct);

        if (entity is null)
            throw new Exception($"Batch not found for FO {fo} and FoLineNum {request.FoLineNum}");

        var client = httpClientFactory.CreateClient();

        client.DefaultRequestHeaders.Add("x-api-key", _ApiKey);

        var response = await client.GetAsync(
            $"{_AS400BaseUrl}/{fo}",
            ct);
        Console.WriteLine(response);
        if (!response.IsSuccessStatusCode)
            throw new Exception("Announcement API failed");

        var json = await response.Content.ReadAsStringAsync(ct);

        var result = JsonSerializer.Deserialize<AnnAs400Response>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

        if (result?.Data is null)
            throw new Exception("No shipping data found");

        entity.ShipTracking = result.Data.ShipTrackingNum;
        entity.ShipMethod = result.Data.ShippingMthd;           
        entity.ShipDate = result.Data.ShippingDt;
        if (string.IsNullOrWhiteSpace(entity.Status) ||
            string.Equals(result.Data.OrdStsDescription?.Trim(), "Shipped", StringComparison.OrdinalIgnoreCase))
        {
            entity.Status = result.Data.OrdStsDescription?.Trim();
        }

        entity.LineStatus = result.Data.LineStatusDescription;

        entity.StudentName = result.Data.FirstName;
        entity.StudentLastName = result.Data.LastName;

        entity.OrderTotal = result.Data.OrderTotal;
        entity.Payments = result.Data.Payments;
        entity.BalanceDue = result.Data.BalanceDue;       

        entity.BookDate = result.Data.BookDt;
        entity.ShipDate = result.Data.ShipDt;
        entity.DeliveryDate = result.Data.DeliveryDt;

        Console.WriteLine(result.Data.ShipDt);

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Shipping updated for FO {Fo} and FoLineNum {FoLineNum} (Id: {Id})",
            fo,
            request.FoLineNum,
            entity.Id);

        return new SuccessResponse<string>(
            "Success",
            "Shipping updated successfully");
    }
}

#endregion
