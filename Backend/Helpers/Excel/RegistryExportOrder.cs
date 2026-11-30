namespace RBBH.ConnectedParties.Helpers.Excel;

// Map the original workbook columns to their positions in the current exports.
internal static class RegistryExportOrder
{
    internal static IReadOnlyList<int> LegalColumnsWithRegistration { get; } =
        [1, 2, 3, 4, 5, 11, 12, 13, 14, 6, 7, 8, 9, 10, 15, 16, 17, 18, 19, 20, 21];
    internal static IReadOnlyList<int> LegalColumns { get; } = LegalColumnsWithRegistration.Where(column => column != 11).ToArray();

    internal static IReadOnlyList<int> PhysicalColumns { get; } =
        [1, 2, 3, 4, 5, 6, 7, 27, 8, 25, 26, 17, 18, 19, 16, 12, 13, 14, 15, 9, 10, 11, 20, 21, 22, 23, 24, 28, 29];

    internal static T[] Physical<T>(T[] values) => PhysicalColumns.Select(column => values[column - 1]).ToArray();

    internal static int Position(IReadOnlyList<int> order, int original)
    {
        for (var index = 0; index < order.Count; index++)
            if (order[index] == original) return index + 1;
        throw new ArgumentOutOfRangeException(nameof(original));
    }
}
