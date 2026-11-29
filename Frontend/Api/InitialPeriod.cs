namespace RBBH.RelatedPartiesRegister.Web.Api;

internal static class InitialPeriod
{
    public static async Task<(bool Locked, string? Error)> ReadAsync(IPeriodApi api, CancellationToken token)
    {
        try { return ((await api.CurrentAsync(token)).IsLocked, null); }
        catch (RegistryApiException) { return (true, "period.state-unavailable"); }
    }
}
