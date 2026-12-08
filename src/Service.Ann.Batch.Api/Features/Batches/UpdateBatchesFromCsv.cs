using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Common.Helpers;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using System.Globalization;
using System.Text;

namespace Service.Ann.Batch.Api.Features.Batches;

#region COMMAND

public record UpdateBatchesFromCsvCommand(
    IFormFile File
) : IRequest<SuccessResponse<UpdateBatchesFromCsvResponse>>;

#endregion

#region RESPONSE

public class UpdateBatchesFromCsvResponse
{
    public int TotalRows { get; set; }
    public int UpdatedCount { get; set; }
    public int NotFoundCount { get; set; }
    public List<UpdatedBatchCsvItem> UpdatedRecords { get; set; } = [];
    public List<NotFoundBatchCsvItem> NotFoundRecords { get; set; } = [];
}

public class UpdatedBatchCsvItem
{
    public Guid Id { get; set; }
    public string Fo { get; set; } = "";
    public int? FoLineNum { get; set; }
    public string? ItemBaan { get; set; }
    public string? Sr { get; set; }
    public DateTime? BookDate { get; set; }
    public string? Problem { get; set; }
}

public class NotFoundBatchCsvItem
{
    public int Row { get; set; }
    public string Fo { get; set; } = "";
    public string ItemType { get; set; } = "";
    public string? Sr { get; set; }
}

#endregion

#region VALIDATOR

public sealed class UpdateBatchesFromCsvValidator
    : AbstractValidator<UpdateBatchesFromCsvCommand>
{
    public UpdateBatchesFromCsvValidator()
    {
        RuleFor(x => x.File)
            .NotNull()
            .WithMessage("CSV file is required.")
            .Must(f => f.Length > 0)
            .WithMessage("CSV file is empty.")
            .Must(f => Path.GetExtension(f.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Only .csv files are allowed.");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class UpdateBatchesFromCsvController(
    IMediator mediator)
    : ControllerBase
{
    /// <summary>
    /// Upload a CSV file to update BookDate, Problem, and FoLineNum matching by FO Number and Item Type (item_baan).
    /// </summary>
    [HttpPost("update-from-csv")]
    [ProducesResponseType(typeof(SuccessResponse<UpdateBatchesFromCsvResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Upload(
        IFormFile file,
        CancellationToken ct)
    {
        var response = await mediator.Send(
            new UpdateBatchesFromCsvCommand(file),
            ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class UpdateBatchesFromCsvHandler(
    AppDbContext dbContext,
    ILogger<UpdateBatchesFromCsvHandler> logger)
    : IRequestHandler<UpdateBatchesFromCsvCommand, SuccessResponse<UpdateBatchesFromCsvResponse>>
{
    private sealed record CsvRowData(
        int RowNumber,
        string Fo,
        int? FoLineNum,
        DateTime? OrderDate,
        string RawItemType,
        string MappedItemBaan,
        string Sr,
        string ErrorMessage
    );

    public async Task<SuccessResponse<UpdateBatchesFromCsvResponse>> Handle(
        UpdateBatchesFromCsvCommand request,
        CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(request.File.OpenReadStream());

            var headerLine = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(headerLine))
                throw new Exception("CSV file is empty.");

            var headers = ParseCsvLine(headerLine.TrimStart('\uFEFF'));

            int foCol = FindHeaderIndex(headers, "FO Number");
            int foLineCol = FindHeaderIndex(headers, "Fo Number Line");
            int orderDateCol = FindHeaderIndex(headers, "Order Date");
            int itemTypeCol = FindHeaderIndex(headers, "Item Type");
            int srCol = FindHeaderIndex(headers, "SR");
            int errorMsgCol = FindHeaderIndex(headers, "Error Message");

            if (foCol == -1)
                throw new Exception("Column 'FO Number' not found in CSV.");

            if (itemTypeCol == -1)
                throw new Exception("Column 'Item Type' not found in CSV.");

            var csvRows = new List<CsvRowData>();
            int rowNumber = 1;

            while (!reader.EndOfStream)
            {
                var line = await reader.ReadLineAsync(ct);
                rowNumber++;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var columns = ParseCsvLine(line);

                var rawFo = GetColumnValue(columns, foCol);
                if (string.IsNullOrWhiteSpace(rawFo))
                    continue;

                var fo = rawFo.Split('-')[0].Trim();
                if (string.IsNullOrWhiteSpace(fo))
                    continue;

                int? foLineNum = null;
                var rawLine = GetColumnValue(columns, foLineCol);
                if (int.TryParse(rawLine, out var parsedLine))
                    foLineNum = parsedLine;

                DateTime? orderDate = ParseDate(GetColumnValue(columns, orderDateCol));

                var rawItemType = GetColumnValue(columns, itemTypeCol);
                var mappedItemBaan = ItemTypeMapper.GetDescription(rawItemType);
                var sr = GetColumnValue(columns, srCol);
                var errorMessage = GetColumnValue(columns, errorMsgCol);

                csvRows.Add(new CsvRowData(
                    rowNumber,
                    fo,
                    foLineNum,
                    orderDate,
                    rawItemType,
                    mappedItemBaan,
                    sr,
                    errorMessage));
            }

            var foList = csvRows
                .Select(x => x.Fo)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Consultar registros candidatos en DefaultConnection (AppDbContext -> MySQL)
            var candidateBatches = foList.Count == 0
                ? []
                : await dbContext.Batches
                    .AsTracking()
                    .Where(x => foList.Contains(x.Fo))
                    .ToListAsync(ct);

            var result = new UpdateBatchesFromCsvResponse
            {
                TotalRows = csvRows.Count
            };

            foreach (var rowData in csvRows)
            {
                var matchesByFoAndItem = candidateBatches
                    .Where(x =>
                        x.Fo.Equals(rowData.Fo, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(x.ItemBaan) &&
                        (x.ItemBaan.Trim().Equals(rowData.MappedItemBaan, StringComparison.OrdinalIgnoreCase) ||
                         x.ItemBaan.Trim().Equals(rowData.RawItemType, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                var entity = (rowData.FoLineNum.HasValue
                        ? matchesByFoAndItem.FirstOrDefault(x => x.FoLineNum == rowData.FoLineNum)
                        : null)
                    ?? matchesByFoAndItem.FirstOrDefault(x => !x.FoLineNum.HasValue)
                    ?? matchesByFoAndItem.FirstOrDefault();

                if (entity is null)
                {
                    result.NotFoundRecords.Add(new NotFoundBatchCsvItem
                    {
                        Row = rowData.RowNumber,
                        Fo = rowData.Fo,
                        ItemType = rowData.RawItemType,
                        Sr = rowData.Sr
                    });
                    continue;
                }

                if (rowData.OrderDate.HasValue)
                    entity.BookDate = rowData.OrderDate.Value;

                if (!string.IsNullOrWhiteSpace(rowData.ErrorMessage))
                {
                    entity.Problem = string.IsNullOrWhiteSpace(entity.Problem)
                        ? rowData.ErrorMessage
                        : $"{entity.Problem.Trim()}; {rowData.ErrorMessage}";
                }

                if (rowData.FoLineNum.HasValue)
                    entity.FoLineNum = rowData.FoLineNum.Value;

                entity.ModifiedAt = DateTime.UtcNow;

                result.UpdatedRecords.Add(new UpdatedBatchCsvItem
                {
                    Id = entity.Id,
                    Fo = entity.Fo,
                    FoLineNum = entity.FoLineNum,
                    ItemBaan = entity.ItemBaan,
                    Sr = entity.Sr,
                    BookDate = entity.BookDate,
                    Problem = entity.Problem
                });
            }

            result.UpdatedCount = result.UpdatedRecords.Count;
            result.NotFoundCount = result.NotFoundRecords.Count;

            if (result.UpdatedCount > 0)
                await dbContext.SaveChangesAsync(ct);

            logger.LogInformation(
                "CSV batch update completed. TotalRows: {Total}, Updated: {Updated}, NotFound: {NotFound}",
                result.TotalRows,
                result.UpdatedCount,
                result.NotFoundCount);

            return new SuccessResponse<UpdateBatchesFromCsvResponse>(
                result,
                $"Updated: {result.UpdatedCount}, NotFound: {result.NotFoundCount} (Total rows: {result.TotalRows})");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating batches from CSV");
            throw;
        }
    }

    private static int FindHeaderIndex(List<string> headers, string target) =>
        headers.FindIndex(h => h.Trim().Equals(target, StringComparison.OrdinalIgnoreCase));

    private static string GetColumnValue(List<string> columns, int index) =>
        index >= 0 && index < columns.Count ? columns[index].Trim() : string.Empty;

    private static DateTime? ParseDate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
            DateTime.TryParse(raw, out parsed))
        {
            return parsed.Date;
        }

        return null;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString());
        return values;
    }
}

#endregion

