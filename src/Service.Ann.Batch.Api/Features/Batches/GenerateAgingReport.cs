using ClosedXML.Excel;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Infrastructure.Persistence;

namespace Service.Ann.Batch.Api.Features.Batches;

#region COMMAND

public record GenerateAgingReportCommand(
    IFormFile File
) : IRequest<byte[]>;

#endregion

#region VALIDATOR

public sealed class GenerateAgingReportValidator
    : AbstractValidator<GenerateAgingReportCommand>
{
    public GenerateAgingReportValidator()
    {
        RuleFor(x => x.File)
            .NotNull()
            .WithMessage("Excel file is required.")
            .Must(f => f.Length > 0)
            .WithMessage("Excel file is empty.")
            .Must(f =>
            {
                var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
                return ext is ".xlsx" or ".xlsm";
            })
            .WithMessage("Only .xlsx or .xlsm files are allowed.");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("reports")]
[Tags("Reports")]
public class GenerateAgingReportController(
    IMediator mediator)
    : ControllerBase
{
    /// <summary>
    /// Upload an Excel file containing 'Fulfill Order Number' and generate the aging_report Excel file.
    /// </summary>
    [HttpPost("aging-report")]
    public async Task<IActionResult> Generate(
        IFormFile file,
        CancellationToken ct)
    {
        var excel = await mediator.Send(
            new GenerateAgingReportCommand(file),
            ct);

        return File(
            excel,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"aging_report_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
    }
}

#endregion

#region HANDLER

public sealed class GenerateAgingReportHandler(
    AppDbContext dbContext,
    ILogger<GenerateAgingReportHandler> logger)
    : IRequestHandler<GenerateAgingReportCommand, byte[]>
{
    private const string TargetHeader = "Fulfill Order Number";

    public async Task<byte[]> Handle(
        GenerateAgingReportCommand request,
        CancellationToken ct)
    {
        try
        {
            using var stream = request.File.OpenReadStream();
            using var inputWorkbook = new XLWorkbook(stream);

            var inputSheet = inputWorkbook.Worksheet(1);
            var lastRowUsed = inputSheet.LastRowUsed();
            var lastColumnUsed = inputSheet.LastColumnUsed();

            if (lastRowUsed is null || lastColumnUsed is null)
                throw new Exception("Excel file is empty.");

            int lastRow = lastRowUsed.RowNumber();
            int lastColumn = lastColumnUsed.ColumnNumber();

            int headerRow = -1;
            int foColumn = -1;

            int maxHeaderScanRow = Math.Min(10, lastRow);
            for (int row = 1; row <= maxHeaderScanRow && foColumn == -1; row++)
            {
                for (int col = 1; col <= lastColumn; col++)
                {
                    var header = inputSheet.Cell(row, col).GetString().Trim();
                    if (header.Equals(TargetHeader, StringComparison.OrdinalIgnoreCase))
                    {
                        headerRow = row;
                        foColumn = col;
                        break;
                    }
                }
            }

            if (foColumn == -1)
                throw new Exception($"Column '{TargetHeader}' not found.");

            // Leer los FOs preservando orden y evitando duplicados
            var foList = new List<string>();
            var seenFos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int row = headerRow + 1; row <= lastRow; row++)
            {
                var rawFo = inputSheet.Cell(row, foColumn).GetString().Trim();
                if (string.IsNullOrWhiteSpace(rawFo))
                    continue;

                var fo = rawFo.Split('-')[0].Trim();
                if (string.IsNullOrWhiteSpace(fo))
                    continue;

                if (seenFos.Add(fo))
                    foList.Add(fo);
            }

            // Consultar en DefaultConnection (AppDbContext -> MySQL)
            var batches = foList.Count == 0
                ? []
                : await dbContext.Batches
                    .AsNoTracking()
                    .Where(x => foList.Contains(x.Fo))
                    .OrderByDescending(x => x.BatchDate)
                    .ToListAsync(ct);

            var lookup = batches
                .GroupBy(x => x.Fo, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.First(),
                    StringComparer.OrdinalIgnoreCase);

            // Generar nuevo archivo Excel: aging_report
            using var outputWorkbook = new XLWorkbook();
            var outputSheet = outputWorkbook.Worksheets.Add("aging_report");

            string[] headers = ["fo", "book_date", "as400appdate", "batch_date", "school"];
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = outputSheet.Cell(1, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
            }

            int outputRow = 2;
            foreach (var fo in foList)
            {
                outputSheet.Cell(outputRow, 1).Value = fo;

                if (lookup.TryGetValue(fo, out var batch))
                {
                    if (batch.BookDate.HasValue)
                    {
                        outputSheet.Cell(outputRow, 2).Value = batch.BookDate.Value;
                        outputSheet.Cell(outputRow, 2).Style.DateFormat.Format = "MM/dd/yyyy";
                    }

                    if (batch.As400appdate.HasValue)
                    {
                        outputSheet.Cell(outputRow, 3).Value = batch.As400appdate.Value;
                        outputSheet.Cell(outputRow, 3).Style.DateFormat.Format = "MM/dd/yyyy";
                    }

                    outputSheet.Cell(outputRow, 4).Value = batch.BatchDate;
                    outputSheet.Cell(outputRow, 4).Style.DateFormat.Format = "MM/dd/yyyy";

                    outputSheet.Cell(outputRow, 5).Value = batch.School ?? "";
                }

                outputRow++;
            }

            outputSheet.Columns().AdjustToContents();

            using var output = new MemoryStream();
            outputWorkbook.SaveAs(output);

            logger.LogInformation(
                "Aging report generated successfully. FOs requested: {Requested}, Found: {Found}",
                foList.Count,
                lookup.Count);

            return output.ToArray();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error generating aging_report Excel");
            throw;
        }
    }
}

#endregion

