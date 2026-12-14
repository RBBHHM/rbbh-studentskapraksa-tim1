using RBBH.ConnectedParties.DL.DTO;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.Helpers.Excel;

internal sealed class WorkbookRowValidation(ImportResultDTO result, int row)
{
    private readonly int _start = result.Details.Count;

    internal void Add(string field, string? message, string code = "validation.invalid")
    {
        if (message is null || result.Details.Skip(_start).Any(issue => issue.Field == field && issue.Message == message))
            return;

        result.Errors.Add(BackendMessages.Message("workbook.row.error", row, message));
        result.Details.Add(new(row, field, code, message));
    }

    internal void Check(string field, Action validate)
    {
        try { validate(); }
        catch (ValidationException exception) { Add(field, exception.ErrorMessage, exception.ResourceKey ?? "validation.invalid"); }
    }

    internal T Read<T>(string field, Func<T> read)
    {
        try { return read(); }
        catch (ValidationException exception)
        {
            Add(field, exception.ErrorMessage);
            return default!;
        }
    }

    internal bool HasIssue(params string[] fields) =>
        result.Details.Skip(_start).Any(issue => fields.Contains(issue.Field));

    internal bool Reject()
    {
        if (result.Details.Count == _start) return false;
        result.Failed++;
        return true;
    }
}
