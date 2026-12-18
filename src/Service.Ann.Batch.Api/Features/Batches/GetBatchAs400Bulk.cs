using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Features.Batch;
using Service.Ann.Batch.Api.Infrastructure.Configuration;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using System.Text.Json;

namespace Service.Ann.Batch.Api.Features.Batches;

public record GetBatchAs400BulkCommand(List<Guid> Ids)
    : IRequest<SuccessResponse<string>>;

public sealed class GetBatchAs400BulkValidator
    : AbstractValidator<GetBatchAs400BulkCommand>
{
    public GetBatchAs400BulkValidator()
    {
        RuleFor(x => x.Ids)
            .NotEmpty()
            .WithMessage("Ids list is required");

        RuleForEach(x => x.Ids)
            .NotEqual(Guid.Empty)
            .WithMessage("Id cannot be empty");
    }
}

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchAs400BulkController(IMediator mediator)
    : ControllerBase
{
    [HttpPost("get-as400-bulk")]
    public async Task<IActionResult> Post(
        [FromBody] GetBatchAs400BulkCommand command,
        CancellationToken ct)
    {
        var response = await mediator.Send(command, ct);
        return Ok(response);
    }
}
public sealed class GetBatchAs400BulkHandler(
    AppDbContext dbContext,
    IHttpClientFactory httpClientFactory,
    ILogger<GetBatchAs400BulkHandler> logger,
    IOptions<ApiSettings> apiSettings)
    : IRequestHandler<GetBatchAs400BulkCommand, SuccessResponse<string>>
{
    private string _ApiKey = "gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA_gEIKqr1fWertQhg2Rm5LGzc3Qxl5uNoA-SeG";
    private readonly string _AS400BaseUrl = apiSettings.Value.AS400BaseUrl;

    public async Task<SuccessResponse<string>> Handle(
        GetBatchAs400BulkCommand request,
        CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.Add("x-api-key", _ApiKey);

        int updated = 0;
        int notFound = 0;
        int failed = 0;

        foreach (var id in request.Ids)
        {
            try
            {
                var entity = await dbContext.Batches
                    .AsTracking()
                    .FirstOrDefaultAsync(x => x.Id == id, ct);

                if (entity is null)
                {
                    notFound++;
                    continue;
                }

                var fo = entity.Fo.Trim();
                if (string.IsNullOrWhiteSpace(fo))
                {
                    failed++;
                    continue;
                }

                var response = await client.GetAsync(
                    $"{_AS400BaseUrl}/{fo}",
                    ct);

                if (!response.IsSuccessStatusCode)
                {
                    failed++;
                    continue;
                }

                var json = await response.Content.ReadAsStringAsync(ct);

                var result = JsonSerializer.Deserialize<AnnAs400Response>(
                    json,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                if (result?.Data is null)
                {
                    failed++;
                    continue;
                }

                // ✅ actualizar entidad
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

                updated++;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing Batch Id {Id}", id);
                failed++;
            }
        }

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "AS400 Bulk completed | Updated: {Updated}, NotFound: {NotFound}, Failed: {Failed}",
            updated, notFound, failed);

        return new SuccessResponse<string>(
            "Success",
            $"Updated: {updated}, NotFound: {notFound}, Failed: {failed}");
    }
}