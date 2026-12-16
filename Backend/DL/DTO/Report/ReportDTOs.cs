// File: src/RBBH.ConnectedParties/DL/DTO/Report/ReportDTOs.cs

namespace RBBH.ConnectedParties.DL.DTO.Report;

/// <summary>DTO za prikaz jednog izvještaja u listi.</summary>
public class ReportDTO
{
    public string DataSource { get; set; } = "legacy.unspecified";
    public bool IsAuthoritative => DataSource is "finance.monthlyhistory" or "finance.monthly.parties" or "finance.daily.analitika" or "finance.daily.analitika.metrics" or "finance.daily.analstanja" or "finance.monthly.fba";
    public long Id { get; set; }
    public string ReportType { get; set; } = string.Empty;
    public DateTime ReportDate { get; set; }
    // Available on generation without loading archived snapshots in list queries.
    public int? RegistryClients { get; set; }
    public int TotalClients { get; set; }
    public int ClientsWithBreachedLimit { get; set; }
    public decimal TotalExposure { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>DTO za paginiranu listu izvještaja.</summary>
public class ReportListDTO
{
    public List<ReportDTO> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary>DTO za globalni (jedinstveni) zapis kapitala — modul Kapital.</summary>
public class CapitalDTO
{
    public long Id { get; set; }
    public decimal RegulatoryCapital { get; set; }
    public decimal CoreCapital { get; set; }
    public decimal SupplementaryCapital { get; set; }
    public DateTime CapitalDate { get; set; }
    public DateTime ValidTill { get; set; }
    public bool IsActive { get; set; }
    public DateTime? ModifiedAt { get; set; }
}

/// <summary>Request za ažuriranje kapitala (Regulatorni/Osnovni/Dopunski + datum) — modul Kapital.</summary>
public class UpdateCapitalDTO
{
    public decimal? RegulatoryCapital { get; set; }
    public decimal? CoreCapital { get; set; }
    public decimal? SupplementaryCapital { get; set; }
    public DateTime? ValidTill { get; set; }
    public long? ExpectedId { get; set; }
    public DateTime? ExpectedModifiedAt { get; set; }
}
public sealed class CapitalHistoryDTO
{
    public long Id { get; set; }
    public DateTime ValidTill { get; set; }
    public DateTime EffectiveDate { get; set; }
    public decimal RegulatoryCapital { get; set; }
    public decimal CoreCapital { get; set; }
    public decimal SupplementaryCapital { get; set; }
    public DateTime RecordedAt { get; set; }
    public string RecordedBy { get; set; } = string.Empty;
}
