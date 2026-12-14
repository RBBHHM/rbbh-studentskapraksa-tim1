using RBI.ApiCore;

namespace RBBH.RelatedPartiesRegister.Web.Api;

public sealed record ApplicationProfile(string? UserId, string? FullName, string? Username,
    string? Email, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, long? ApplicationUserId = null);

public interface IProfileApi
{
    Task<ApplicationProfile> GetAsync(CancellationToken cancellationToken = default);
}

public sealed class ProfileApi(IRbiApiTransport transport, ProfileRequest? sharedRequest = null) : IProfileApi
{
    public Task<ApplicationProfile> GetAsync(CancellationToken cancellationToken = default) =>
        sharedRequest is null
            ? ReadAsync(cancellationToken)
            : sharedRequest.GetAsync(() => ReadAsync(CancellationToken.None), cancellationToken);

    private async Task<ApplicationProfile> ReadAsync(CancellationToken cancellationToken)
    {
        var result = await transport.GetAsync<ApplicationProfile>("api/auth/profile", cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.IsSuccess || result.Value.Roles is null || result.Value.Permissions is null)
            throw new RegistryApiException(result.Error?.StatusCode);
        return result.Value;
    }
}

internal sealed class UnconfiguredProfileApi : IProfileApi
{
    public Task<ApplicationProfile> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromException<ApplicationProfile>(new RegistryApiException());
    }
}

// Never expose upstream ProblemDetails, exception messages or database errors.
public sealed class RegistryApiException : Exception
{
    public RegistryApiException(System.Net.HttpStatusCode? statusCode = null, string? code = null) : base("The application service is unavailable.")
    {
        StatusCode = statusCode;
        Code = code;
    }
    public System.Net.HttpStatusCode? StatusCode { get; }
    public string? Code { get; }
    public string? TraceId { get; init; }
    public bool TimedOut { get; init; }
    public string MessageKey => (StatusCode, Code) switch
    {
        (System.Net.HttpStatusCode.Forbidden, "identity.verified_email_required") => "roles.verified-email-required",
        (System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Forbidden, "verification.self_denied") => "common.verify-own",
        (System.Net.HttpStatusCode.Conflict, "users.duplicate") => "users.create-duplicate",
        (System.Net.HttpStatusCode.BadRequest, "users.identity_missing") => "users.identity-not-found",
        (System.Net.HttpStatusCode.Conflict, "identity.ambiguous") => "users.identity-ambiguous",
        (System.Net.HttpStatusCode.BadRequest, "users.email_invalid") => "users.email-invalid",
        (System.Net.HttpStatusCode.BadRequest, "users.names_invalid") => "users.name-invalid",
        (System.Net.HttpStatusCode.BadRequest, "users.roles_invalid") => "users.create-roles-invalid",
        (System.Net.HttpStatusCode.Forbidden, "roles.self_management_denied") => "rolecatalog.self-management-denied",
        (System.Net.HttpStatusCode.Conflict, "roles.in_use") => "rolecatalog.delete-blocked",
        (System.Net.HttpStatusCode.Conflict, "roles.transfer_conflict") => "rolecatalog.transfer-conflict",
        (System.Net.HttpStatusCode.Conflict, "roles.duplicate_name") => "errors.roles.duplicate.name",
        (System.Net.HttpStatusCode.Conflict, "verification.provenance_required") => "errors.verification-provenance-required",
        (System.Net.HttpStatusCode.Forbidden, "verification.shared_role_required") => "errors.verification.shared.role.required",
        (System.Net.HttpStatusCode.Conflict, "registry.legal.delete_in_use") => "errors.registry.legal.delete.in.use",
        (System.Net.HttpStatusCode.NotFound, "registry.legal.not_found") => "errors.registry.legal.not.found",
        (System.Net.HttpStatusCode.BadRequest, "registry.bank_customer_not_found") => "legal.bank-customer-not-found",
        (System.Net.HttpStatusCode.BadRequest, "registry.bank_tax_mismatch") => "legal.bank-tax-mismatch",
        (System.Net.HttpStatusCode.BadRequest, "registry.bank_name_mismatch") => "legal.bank-name-mismatch",
        (System.Net.HttpStatusCode.ServiceUnavailable, "bank_reference.unavailable") => "legal.bank-unavailable",
        (System.Net.HttpStatusCode.BadRequest, "registry.gcc_required") => "legal.gcc-required",
        (System.Net.HttpStatusCode.BadRequest, "registry.invalid_gcc") => "legal.validation.gcc",
        (System.Net.HttpStatusCode.BadRequest, "registry.unknown_gcc") => "legal.gcc-not-found",
        (System.Net.HttpStatusCode.Conflict, "bank_reference.ambiguous") => "legal.bank-ambiguous",
        _ => (int?)StatusCode switch
    {
        401 => "errors.unauthorized",
        403 => "errors.forbidden",
        409 => "errors.conflict",
        423 => "errors.locked",
        400 or 422 => "errors.validation",
        _ => "errors.unavailable"
        }
    };
}
