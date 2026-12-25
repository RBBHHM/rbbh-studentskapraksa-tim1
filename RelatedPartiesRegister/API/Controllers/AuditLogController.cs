using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.DL.Entities.Audit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.Helpers.Constants;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Policy = ApplicationPolicies.AdministrationRead)]
public class AuditLogController(ConnectedPartiesDbContext db) : ControllerBase
{
    private static readonly string[] ActionCodes =
    [
        "INSERT",
        "UPDATE",
        "DELETE",
        "VERIFY",
        "CREATE",
        "DEACTIVATE",
        "REACTIVATE",
        "ROLE_ASSIGN",
        "ROLE_REMOVE",
        "ROLE_CATALOG_CREATE",
        "ROLE_CATALOG_UPDATE",
        "LOCALIZATION_UPDATE",
        "ROLE_CATALOG_DELETE",
        "ADMIN_TRANSFER",
        "CODELIST_ADD",
        "CODELIST_UPDATE",
        "CODELIST_DELETE",
        "PERIOD_LOCK",
        "PERIOD_UNLOCK",
        "UNLOCK_REQUEST",
        "UNLOCK_REQUEST_REJECTED",
        "UNLOCK_REQUEST_NEEDS_INFO",
        "IMPORT",
        "EXPORT",
        "GENERATE",
        "WORK_AUTH_INSERT",
        "WORK_AUTH_UPDATE",
        "WORK_AUTH_DELETE",
        "SUBJECT_LINK",
        "ROLE_REQUEST",
        "ROLE_REQUEST_APPROVED",
        "ROLE_REQUEST_REJECTED",
    ];

    [HttpGet]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> GetLogs(
        [FromQuery] int      page       = 1,
        [FromQuery] int      pageSize   = 20,
        [FromQuery] string?  tableName  = null,
        [FromQuery] string?  action     = null,
        [FromQuery] string?  username   = null,
        [FromQuery] string?  search     = null,
        [FromQuery] DateTime? dateFrom  = null,
        [FromQuery] DateTime? dateTo    = null,
        [FromQuery] bool includeSummary = true)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var language = Request.Headers.AcceptLanguage.ToString();
        var english = language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(tableName))
            query = query.Where(l => l.TableName == tableName);

        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(l => l.Action == action);

        if (!string.IsNullOrWhiteSpace(username))
        {
            var term = username.Trim();
            query = db.Database.IsRelational()
                ? query.Where(l => EF.Functions.Like(l.Username, $"%{term}%"))
                : query.Where(l => l.Username.ToLower().Contains(term.ToLower()));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            var numericId = long.TryParse(term, out var id) ? (long?)id : null;
            var actions = ActionCodes.Where(key =>
                ActionDisplayName(key, language).Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
            query = query.Where(log => log.Username.ToUpper().Contains(term) ||
                log.Action.ToUpper().Contains(term) || actions.Contains(log.Action) ||
                log.TableName.ToUpper().Contains(term) || (numericId.HasValue && log.Id == numericId.Value) ||
                (log.NewValues != null && log.NewValues.ToUpper().Contains(term)) ||
                (log.OldValues != null && log.OldValues.ToUpper().Contains(term)));
        }

        if (dateFrom.HasValue)
            query = query.Where(l => l.Timestamp >= DateTime.SpecifyKind(dateFrom.Value.Date, DateTimeKind.Utc));

        if (dateTo.HasValue && dateTo.Value.Date < DateTime.MaxValue.Date)
            query = query.Where(l => l.Timestamp < DateTime.SpecifyKind(dateTo.Value.Date.AddDays(1), DateTimeKind.Utc));

        var ct = HttpContext.RequestAborted;

        var logEntities = await query
            .OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.Id)
            .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue))
            .Take(pageSize)
            .ToListAsync(ct);
        var total = page == 1 && logEntities.Count < pageSize ? logEntities.Count : await query.CountAsync(ct);
        var logs = logEntities.Select(l =>
        {
            var oldValues = l.OldValues;
            var newValues = l.NewValues;
            return new
            {
                id            = l.Id,
                tableName     = l.TableName,
                action        = l.Action,
                actionDisplay = ActionDisplayName(l.Action, language),
                areaDisplay   = AreaDisplayName(l.TableName, language),
                changeSummary = includeSummary ? BuildChangeSummary(oldValues, newValues, language) : null,
                oldValues,
                newValues,
                username      = l.Username,
                timestamp     = l.Timestamp
            };
        }).ToList();

        var referenceIds = new Dictionary<string, HashSet<long>>(StringComparer.OrdinalIgnoreCase);
        foreach (var log in logEntities)
        {
            CollectReferences(log.OldValues, referenceIds);
            CollectReferences(log.NewValues, referenceIds);
        }

        var referenceNames = new Dictionary<string, Dictionary<long, string>>(StringComparer.OrdinalIgnoreCase);
        async Task LoadNames(string field, IQueryable<ReferenceName> source)
        {
            if (!referenceIds.TryGetValue(field, out var ids)) return;
            referenceNames[field] = await source.Where(item => ids.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, HttpContext.RequestAborted);
        }

        await LoadNames("LegalEntityId", db.LegalEntities.IgnoreQueryFilters()
            .Select(item => new ReferenceName { Id = item.Id, Name = item.Name }));
        await LoadNames("DefinitionId", db.CodeListDefinitions.IgnoreQueryFilters()
            .Select(item => new ReferenceName { Id = item.Id, Name = item.Name }));
        var relatedFields = new[] { "RelatedPersonId", "RelatedToPersonId" };
        var personIds = relatedFields.Where(referenceIds.ContainsKey).SelectMany(field => referenceIds[field]).ToHashSet();
        if (personIds.Count > 0)
        {
            var people = await db.RelatedPersons.IgnoreQueryFilters().AsNoTracking()
                .Where(person => personIds.Contains(person.Id))
                .ToDictionaryAsync(person => person.Id, person => person.FirstName + " " + person.LastName, ct);
            foreach (var field in relatedFields.Where(referenceIds.ContainsKey))
                referenceNames[field] = referenceIds[field].Where(people.ContainsKey).ToDictionary(id => id, id => people[id]);
        }
        await LoadNames("ParentFamilyMemberId", db.FamilyMembers.IgnoreQueryFilters()
            .Select(item => new ReferenceName { Id = item.Id, Name = item.FirstName + " " + item.LastName }));
        if (referenceIds.TryGetValue("CapitalId", out var capitalIds))
        {
            var dates = await db.Capitals.IgnoreQueryFilters().Where(item => capitalIds.Contains(item.Id))
                .Select(item => new { item.Id, item.CapitalDate }).ToListAsync(HttpContext.RequestAborted);
            referenceNames["CapitalId"] = dates.ToDictionary(item => item.Id,
                item => item.CapitalDate.ToString(english ? "yyyy-MM-dd" : "dd.MM.yyyy.", System.Globalization.CultureInfo.InvariantCulture));
        }

        Dictionary<long, string> permissionCodes = [];
        if (referenceIds.TryGetValue("PermissionIds", out var permissionIds))
        {
            permissionCodes = await db.Permissions.AsNoTracking().Where(permission => permissionIds.Contains(permission.Id))
                .ToDictionaryAsync(permission => permission.Id, permission => permission.Code, HttpContext.RequestAborted);
        }

        return Ok(new { logs, total, page, pageSize, permissionCodes, referenceNames });
    }

    private sealed class ReferenceName
    {
        public long Id { get; init; }
        public required string Name { get; init; }
    }

    private static readonly HashSet<string> ReferenceFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "LegalEntityId", "DefinitionId", "RelatedPersonId", "RelatedToPersonId", "ParentFamilyMemberId", "CapitalId"
    };

    private static void CollectReferences(string? snapshot, Dictionary<string, HashSet<long>> idsByField)
    {
        if (string.IsNullOrWhiteSpace(snapshot)) return;
        try
        {
            using var document = JsonDocument.Parse(snapshot);
            Visit(document.RootElement);
        }
        catch (JsonException)
        {
            // Older entries can contain text instead of a JSON snapshot.
        }

        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray()) Visit(item);
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (ReferenceFields.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.Number &&
                        property.Value.TryGetInt64(out var id))
                    {
                        if (!idsByField.TryGetValue(property.Name, out var ids))
                            idsByField[property.Name] = ids = [];
                        ids.Add(id);
                    }
                    if (property.Name.Equals("PermissionIds", StringComparison.OrdinalIgnoreCase) &&
                        property.Value.ValueKind == JsonValueKind.Array)
                    {
                        if (!idsByField.TryGetValue("PermissionIds", out var permissions))
                            idsByField["PermissionIds"] = permissions = [];
                        foreach (var item in property.Value.EnumerateArray())
                            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var permissionId))
                                permissions.Add(permissionId);
                    }
                    Visit(property.Value);
                }
            }
        }
    }

    private static string ActionDisplayName(string action, string language)
    {
        var key = "audit.action." + action.ToLowerInvariant().Replace('_', '.');
        var fallback = System.Globalization.CultureInfo.InvariantCulture.TextInfo
            .ToTitleCase(action.Replace('_', ' ').ToLowerInvariant());
        return BackendMessages.Display(key, fallback, language);
    }

    private static string AreaDisplayName(string tableName, string language)
    {
        var key = tableName switch
        {
            "RelatedPerson" or "FamilyMember" => "audit.area.individuals",
            "LegalEntity" => "audit.area.legal",
            "Limit" or "Limiti" => "audit.area.limits",
            "Role" => "audit.area.roles",
            "AppUser" => "audit.area.users",
            "RoleRequest" => "audit.area.role.requests",
            "Capital" => "audit.area.capital",
            "PeriodLock" or "UnlockRequest" => "audit.area.period",
            "CodeList" => "audit.area.codelists",
            "Report" => "audit.area.reports",
            _ => null
        };
        return key is null ? tableName : BackendMessages.Display(key, tableName, language);
    }

    private static string BuildChangeSummary(string? oldValues, string? newValues, string language)
    {
        var value = string.IsNullOrWhiteSpace(newValues) ? oldValues : newValues;
        if (string.IsNullOrWhiteSpace(value)) return BackendMessages.Display("audit.summary.empty", "", language);
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return value;
            return string.Join("; ", document.RootElement.EnumerateObject().Take(5).Select(property =>
                $"{property.Name}: {property.Value.ToString()}"));
        }
        catch (System.Text.Json.JsonException) { return value; }
    }

}
