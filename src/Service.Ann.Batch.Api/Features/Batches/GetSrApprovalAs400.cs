using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Common.Helpers;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using System.Data.OleDb;
using System.Globalization;

namespace Service.Ann.Batch.Api.Features.Batches;

#region DTO

public record SrApprovalDto(
    string SrServiceRequestNbr,
    decimal? SrDateTextApproved,
    DateTime? As400AppDate,
    int BatchesUpdated
);

#endregion

#region QUERY

public record GetSrApprovalDateQuery(
    string SrNumber
) : IRequest<SuccessResponse<SrApprovalDto>>;

#endregion

#region VALIDATOR

public sealed class GetSrApprovalDateValidator
    : AbstractValidator<GetSrApprovalDateQuery>
{
    public GetSrApprovalDateValidator()
    {
        RuleFor(x => x.SrNumber)
            .NotEmpty()
            .WithMessage("SR Number is required.");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetSrApprovalDateController(
    IMediator mediator)
    : ControllerBase
{
    [HttpGet("sr-approval-as400/{srNumber}")]
    [ProducesResponseType(
        typeof(SuccessResponse<SrApprovalDto>),
        StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        string srNumber,
        CancellationToken ct)
    {
        var response = await mediator.Send(
            new GetSrApprovalDateQuery(srNumber),
            ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class GetSrApprovalDateHandler(
    IConfiguration configuration,
    AppDbContext dbContext,
    ILogger<GetSrApprovalDateHandler> logger)
    : IRequestHandler<
        GetSrApprovalDateQuery,
        SuccessResponse<SrApprovalDto>>
{
    public async Task<
        SuccessResponse<SrApprovalDto>> Handle(
        GetSrApprovalDateQuery request,
        CancellationToken ct)
    {
        try
        {
            var srTrimmed = request.SrNumber.Trim();

            var as400Data = await Task.Run(() =>
            {
                var connectionString =
                    configuration.GetConnectionString(
                        "DefaultConnectionAS400")
                    ?? throw new InvalidOperationException(
                        "Missing ConnectionStrings:DefaultConnectionAS400");

                using var cn =
                    new OleDbConnection(
                        connectionString);

                cn.Open();

                using var cmd =
                    cn.CreateCommand();

                cmd.CommandText = @"
                    SELECT
                        SR_SERVICE_REQUEST_NBR,
                        SR_DATE_TEXT_APPROVED
                    FROM CLPRDDTA.CLL4RELE
                    WHERE SR_SERVICE_REQUEST_NBR = ?
                    FETCH FIRST 1 ROW ONLY
                    WITH UR";

                cmd.Parameters.Add(
                    new OleDbParameter
                    {
                        OleDbType =
                            OleDbType.VarChar,
                        Value =
                            srTrimmed
                    });

                using var reader =
                    cmd.ExecuteReader();

                if (reader == null ||
                    !reader.Read())
                {
                    return ((string Sr, decimal? RawDate)?)null;
                }

                var srNbr = reader["SR_SERVICE_REQUEST_NBR"]
                    ?.ToString()
                    ?.Trim() ?? string.Empty;

                decimal? rawDate = reader.IsDBNull(
                    reader.GetOrdinal(
                        "SR_DATE_TEXT_APPROVED"))
                    ? null
                    : Convert.ToDecimal(
                        reader[
                            "SR_DATE_TEXT_APPROVED"]);

                return (srNbr, rawDate);
            }, ct);

            if (as400Data is null)
            {
                return new SuccessResponse<SrApprovalDto>(
                    null!,
                    $"SR {request.SrNumber} not found");
            }

            // Convertir fecha decimal de AS400 (CYYMMDD o YYYYMMDD). Si es 0 o inválida => null
            DateTime? as400AppDate = ParseAs400Date(as400Data.Value.RawDate);

            // Actualizar los registros en MySQL (DefaultConnection via AppDbContext)
            var batches = await dbContext.Batches
                .AsTracking()
                .Where(x => x.Sr == srTrimmed)
                .ToListAsync(ct);

            foreach (var batch in batches)
            {
                batch.As400appdate = as400AppDate;
                batch.ModifiedAt = DateTime.UtcNow;
            }

            if (batches.Count > 0)
            {
                await dbContext.SaveChangesAsync(ct);
            }

            var result = new SrApprovalDto(
                as400Data.Value.Sr,
                as400Data.Value.RawDate,
                as400AppDate,
                batches.Count
            );

            return new SuccessResponse<SrApprovalDto>(
                result,
                $"SR found successfully. {batches.Count} batch(es) updated.");
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Error retrieving SR approval date from AS400 for SR {SrNumber}",
                request.SrNumber);

            throw;
        }
    }

    private static DateTime? ParseAs400Date(decimal? rawDate)
    {
        if (rawDate is null or <= 0)
            return null;

        // 1. Intentar formato AS400 CYYMMDD (ej. 1260511 -> 2026-05-11) usando As400DateHelper
        var isoDate = As400DateHelper.Format(rawDate.Value);
        if (!string.IsNullOrEmpty(isoDate) &&
            DateTime.TryParseExact(
                isoDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedCyy))
        {
            return parsedCyy;
        }

        // 2. Fallback por si viene en formato YYYYMMDD (8 dígitos, ej. 20260511)
        var rawStr = rawDate.Value.ToString(CultureInfo.InvariantCulture);
        if (rawStr.Length == 8 &&
            DateTime.TryParseExact(
                rawStr,
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedYyyy))
        {
            return parsedYyyy;
        }

        return null;
    }
}

#endregion

