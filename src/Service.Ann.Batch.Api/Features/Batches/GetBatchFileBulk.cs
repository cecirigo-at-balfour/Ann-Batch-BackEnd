using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Infrastructure.Persistence;
using Service.Ann.Batch.Api.Infrastructure.Services;

namespace Service.Ann.Batch.Api.Features.Batches;

#region COMMAND

public record GetBatchFileBulkCommand(
    List<Guid> Ids
) : IRequest<SuccessResponse<string>>;

#endregion

#region VALIDATOR

public sealed class GetBatchFileBulkValidator
    : AbstractValidator<GetBatchFileBulkCommand>
{
    public GetBatchFileBulkValidator()
    {
        RuleFor(x => x.Ids)
            .NotEmpty()
            .WithMessage("At least one Id is required");

        RuleForEach(x => x.Ids)
            .NotEqual(Guid.Empty)
            .WithMessage("Id cannot be empty");
    }
}

#endregion

#region CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchFileBulkController(IMediator mediator)
    : ControllerBase
{
    [HttpPost("get-files-bulk")]
    public async Task<IActionResult> Post(
        [FromBody] GetBatchFileBulkCommand command,
        CancellationToken ct)
    {
        var response = await mediator.Send(command, ct);
        return Ok(response);
    }
}

#endregion

#region HANDLER

public sealed class GetBatchFileBulkHandler(
    AppDbContext dbContext,
    ILogger<GetBatchFileBulkHandler> logger,
    IFileResolverService fileResolverService)
    : IRequestHandler<GetBatchFileBulkCommand, SuccessResponse<string>>
{
    public async Task<SuccessResponse<string>> Handle(
        GetBatchFileBulkCommand request,
        CancellationToken ct)
    {
        int updated = 0;
        int noFiles = 0;
        int notFound = 0;
        int failed = 0;

        foreach (var id in request.Ids.Distinct())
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

                var (files, date) = fileResolverService.ResolveFiles(fo, entity.Item);

                if (string.IsNullOrWhiteSpace(files))
                {
                    logger.LogInformation(
                        "No files were found for Batch Id {Id} (FO {Fo}, FoLineNum {FoLineNum})",
                        entity.Id,
                        fo,
                        entity.FoLineNum);

                    noFiles++;
                    continue;
                }

                entity.Files = files;
                entity.FilesDate = date;

                updated++;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error resolving files for Batch Id {Id}", id);
                failed++;
            }
        }

        if (updated > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        logger.LogInformation(
            "Batch files bulk completed | Updated: {Updated}, NoFiles: {NoFiles}, NotFound: {NotFound}, Failed: {Failed}",
            updated, noFiles, notFound, failed);

        return new SuccessResponse<string>(
            "Completed",
            $"Updated: {updated}, NoFiles: {noFiles}, NotFound: {notFound}, Failed: {failed}");
    }
}

#endregion

