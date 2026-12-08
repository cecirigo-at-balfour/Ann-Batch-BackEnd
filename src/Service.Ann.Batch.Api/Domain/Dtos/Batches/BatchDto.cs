namespace Service.Ann.Batch.Api.Domain.Dtos.Batches;

public class BatchDto
{
    public Guid Id { get; set; }
    public DateTime BatchDate { get; set; }

    public string Fo { get; set; } = "";
    public int? FoLineNum { get; set; }
    public string Item { get; set; } = "";
    public string? ItemBaan { get; set; } = "";
    public string School { get; set; } = "";
    public decimal? SchoolNum { get; set; }
    public string StudentName { get; set; } = "";
    public string? StudentLastName { get; set; }

    public string Sr { get; set; } = "";
    public bool? Srapproved { get; set; }
    public DateTime? Srapprdate { get; set; }

    public DateTime? As400appdate { get; set; }

    public DateTime? Apprequestdate { get; set; }

    public bool? Themes { get; set; }
    public bool? StockType { get; set; }
    public bool? GradprodItems { get; set; }
    public string Magento { get; set; } = "";
    public string Po { get; set; } = "";
    public string Uuid { get; set; } = "";
    public string? ShipTracking { get; set; }
    public string? ShipMethod { get; set; }
    public DateTime? ShipDate { get; set; }

    public string? AddressName { get; set; }
    public string? ShipAddress { get; set; }
    public string? ShipAddress2 { get; set; }
    public string? ShipAddress3 { get; set; }

    public string? ShipCity { get; set; }
    public string? ShipState { get; set; }
    public string? ShipCode { get; set; }

    public DateTime? DeliveryDate { get; set; }
    public DateTime? BookDate { get; set; }

    public string? Files { get; set; }
    public DateTime? FilesDate { get; set; }

    public string? Priority { get; set; }

    public string? LineStatus { get; set; }
    public string? Status { get; set; }

    public decimal? OrderTotal { get; set; }
    public decimal? Payments { get; set; }
    public decimal? BalanceDue { get; set; }
    public int? Quantity { get; set; }
    public string? Comments { get; set; }
    public string? Responsible { get; set; }
    public string? Problem { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ModifiedAt { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

