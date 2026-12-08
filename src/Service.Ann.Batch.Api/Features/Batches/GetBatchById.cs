using AutoMapper;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Service.Ann.Batch.Api.Application.Wrappers;
using Service.Ann.Batch.Api.Domain.Dtos.Batches;
using Service.Ann.Batch.Api.Domain.Entities;
using Service.Ann.Batch.Api.Infrastructure.Persistence;

namespace Service.Ann.Batch.Api.Features.Batches;

#region 1. QUERY

/// <summary>
/// Query to retrieve a batch record by Id
/// </summary>
/// <param name="Id" example="d290f1ee-6c54-4b01-90e6-d701748f0851">
/// Batch unique identifier
/// </param>
public record GetBatchByIdQuery(Guid Id)
    : IRequest<SuccessResponse<BatchDto>>;

#endregion

#region 2. VALIDATOR

public sealed class GetBatchByIdValidator : AbstractValidator<GetBatchByIdQuery>
{
    public GetBatchByIdValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithMessage("Id is required.");
    }
}

#endregion

#region 3. AUTOMAPPER

public sealed class GetBatchByIdMappingProfile : Profile
{
    public GetBatchByIdMappingProfile()
    {
        CreateMap<BatchEntity, BatchDto>();
    }
}

#endregion

#region 4. CONTROLLER

[ApiController]
[Route("batch")]
[Tags("Batch")]
public class GetBatchByIdController(IMediator mediator) : ControllerBase
{
    /// <summary>
    /// Get batch record by Id
    /// </summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(SuccessResponse<BatchDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromRoute] Guid id,
        CancellationToken ct)
    {
        var response = await mediator.Send(
            new GetBatchByIdQuery(id), ct);

        return Ok(response);
    }
}

#endregion

#region 5. HANDLER

public sealed class GetBatchByIdHandler(
    AppDbContext dbContext,
    IMapper mapper,
    ILogger<GetBatchByIdHandler> logger)
    : IRequestHandler<GetBatchByIdQuery, SuccessResponse<BatchDto>>
{
    public async Task<SuccessResponse<BatchDto>> Handle(
        GetBatchByIdQuery request,
        CancellationToken ct)
    {
        try
        {
            logger.LogInformation("Fetching batch by Id: {Id}", request.Id);

            var entity = await dbContext.Batches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.Id, ct);

            if (entity is null)
            {
                logger.LogWarning("Batch with Id {Id} not found", request.Id);

                return new SuccessResponse<BatchDto>(
                    data: null!,
                    message: "Batch not found");
            }

            var result = mapper.Map<BatchDto>(entity);

            return new SuccessResponse<BatchDto>(
                result,
                "Batch retrieved successfully");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error fetching batch by Id");
            throw;
        }
    }
}

#endregion
