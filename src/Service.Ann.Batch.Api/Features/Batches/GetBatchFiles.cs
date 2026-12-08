using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Common.Settings;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using Service.Ann.Batch.Api.Infrastructure.Services;
using System.Text.Json;

namespace Service.Ann.Batch.Api.Features.Batch;

#region COMMAND

public record GetBatchFilesCommand(
    string Fo,
    int FoLineNum
) : IRequest<SuccessResponse<string>>;

#endregion

#region VALIDATOR

public sealed class GetBatchFilesValidator
    : AbstractValidator<GetBatchFilesCommand>
{
    public GetBatchFilesValidator()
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

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchFilesController(IMediator mediator)
    : ControllerBase
{
    [HttpPost("get-files")]
    public async Task<IActionResult> Post(
        [FromBody] GetBatchFilesCommand command,
        CancellationToken ct)
    {
        var response = await mediator.Send(command, ct);

        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class GetBatchFilesHandler(
    AppDbContext dbContext,
    ILogger<GetBatchFilesHandler> logger,
    IFileResolverService fileResolverService)
    : IRequestHandler<GetBatchFilesCommand, SuccessResponse<string>>
{
    private readonly BatchSettings _batchSettings =
        AppSettingsAnn.AppSettings.BatchSettings;

    public async Task<SuccessResponse<string>> Handle(
        GetBatchFilesCommand request,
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

        var (files, date) = fileResolverService.ResolveFiles(entity.Fo, entity.Item);

        if (string.IsNullOrWhiteSpace(files))
        {
            logger.LogInformation(
                "No files were found for FO {Fo} and FoLineNum {FoLineNum}",
                fo,
                request.FoLineNum);

            return new SuccessResponse<string>(
                "No files were found",
                "No files were found");
        }

        Console.WriteLine(files);
        entity.Files = files;
        entity.FilesDate = date;

        var rows = await dbContext.SaveChangesAsync(ct);

        Console.WriteLine($"Rows affected: {rows}");

        logger.LogInformation(
            "Files updated for FO {Fo} and FoLineNum {FoLineNum} (Id: {Id})",
            fo,
            request.FoLineNum,
            entity.Id);

        return new SuccessResponse<string>(
            files,
            "Files updated successfully");
    }
       
}

#endregion