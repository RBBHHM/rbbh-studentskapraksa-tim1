using System.ComponentModel.DataAnnotations;

namespace RBBH.ConnectedParties.DL.Entities.Notifications;

public sealed class TrackedRelease
{
    public long Id { get; set; }
    [MaxLength(4)] public string Environment { get; set; } = "";
    [MaxLength(50)] public string Version { get; set; } = "";
    [MaxLength(40)] public string Head { get; set; } = "";
    [MaxLength(40)] public string? PreviousHead { get; set; }
    public string CommitsJson { get; set; } = "[]";
    public int CommitCount { get; set; }
    [MaxLength(12000)] public string Comment { get; set; } = "";
    [MaxLength(200)] public string? ModifiedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    [ConcurrencyCheck] public DateTimeOffset? ModifiedAt { get; set; }
}
