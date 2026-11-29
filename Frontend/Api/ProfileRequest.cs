namespace RBBH.RelatedPartiesRegister.Web.Api;

/// <summary>Shares overlapping profile reads within one request or circuit scope.</summary>
public sealed class ProfileRequest
{
    private readonly object _gate = new();
    private Task<ApplicationProfile>? _pending;

    internal Task<ApplicationProfile> GetAsync(Func<Task<ApplicationProfile>> read, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            // Re-read completed profiles so later actions see permission changes.
            if (_pending is null || _pending.IsCompleted)
                _pending = read();
            return _pending.WaitAsync(token);
        }
    }
}
