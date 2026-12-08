using Dapper;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using System.Globalization;

namespace Service.Ann.Batch.Api.Features.Batches;


public class SyncSrApprovalResponse
{
    public bool? Appr { get; set; }
    public DateTime? Date { get; set; }
    public string Msg { get; set; } = "";
}
#region COMMAND

public record SyncSrApprovalCommand(
    string Sr
) : IRequest<SuccessResponse<SyncSrApprovalResponse>>;

#endregion



#region VALIDATOR

public sealed class SyncSrApprovalValidator
    : AbstractValidator<SyncSrApprovalCommand>
{
    public SyncSrApprovalValidator()
    {
        RuleFor(x => x.Sr)
            .NotEmpty()
            .WithMessage("SR is required.");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class SyncSrApprovalController(
    IMediator mediator)
    : ControllerBase
{
    [HttpPost("sync-sr-approval")]
    public async Task<IActionResult> Sync(
        [FromBody] SyncSrApprovalCommand command,
        CancellationToken ct)
    {
        var response = await mediator.Send(
            command,
            ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class SyncSrApprovalHandler(
    IConfiguration configuration,
    AppDbContext dbContext,
    ILogger<SyncSrApprovalHandler> logger)
    : IRequestHandler<SyncSrApprovalCommand, SuccessResponse<SyncSrApprovalResponse>>
{
    private sealed class OracleApprovalResult
    {
        public int? APPR { get; set; }
        public string? SRAPPDATE { get; set; }
    }

    public async Task<SuccessResponse<SyncSrApprovalResponse>> Handle(
        SyncSrApprovalCommand request,
        CancellationToken ct)
    {
        try
        {
            var connectionString =
                configuration.GetConnectionString(
                    "DefaultConnectionOracle");

            await using var connection =
                new OracleConnection(connectionString);

            const string sql = @"
                SELECT
                    T$APPR AS APPR,
                    TO_CHAR(T$DATE, 'YYYY-MM-DD') AS SRAPPDATE
                FROM TRITON.TTMXCH401100
                WHERE TRIM(T$SRNO) = :sr
            ";

            var oracle =
                await connection.QueryFirstOrDefaultAsync<OracleApprovalResult>(
                    sql,
                    new { sr = request.Sr.Trim() });

            if (oracle is null)
            {
                return new SuccessResponse<SyncSrApprovalResponse>(
                    new SyncSrApprovalResponse
                    {
                        Appr = null,
                        Date = null,
                        Msg = $"SR {request.Sr} not found"
                    });
            }

            DateTime? parsedDate = null;
            if (!string.IsNullOrWhiteSpace(oracle.SRAPPDATE) &&
                DateTime.TryParseExact(
                    oracle.SRAPPDATE,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var dt) &&
                dt.Year is > 1900 and < 9999)
            {
                parsedDate = dt;
            }

            bool isApproved = oracle.APPR == 1;

            var response = new SyncSrApprovalResponse
            {
                Appr = isApproved,
                Date = parsedDate
            };

            var batches = await dbContext.Batches
                .AsTracking()
                .Where(x => x.Sr == request.Sr)
                .ToListAsync(ct);

            foreach (var batch in batches)
            {
                batch.Srapproved = isApproved;
                batch.Srapprdate = parsedDate;
            }

            await dbContext.SaveChangesAsync(ct);

            response.Msg = $"{batches.Count} batch(es) updated";

            return new SuccessResponse<SyncSrApprovalResponse>(response);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Error synchronizing approval for SR {Sr}",
                request.Sr);

            throw;
        }
    }
}

#endregion