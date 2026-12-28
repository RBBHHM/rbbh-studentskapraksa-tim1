namespace RBBH.ConnectedParties.Helpers.Constants;

/// <summary>
/// Bootstrap names for the original catalog; runtime choices and grants come from the database.
/// Guest and permission codes are technical invariants, not a fixed assignable-role allow-list.
/// Tehničke Keycloak uloge se ne prikazuju niti mijenjaju kroz ovu aplikaciju.
/// </summary>
public static class ApplicationAccessRoles
{
    public const string PhysicalPersons = "FL";
    public const string LegalPersons = "PL";
    public const string Capital = "kapital";
    public const string Limits = "limiti";
    public const string Administrator = "admin";
    public const string HumanResources = "HR";
    public const string ItAdmin = "IT_ADMIN";
    public const string Guest = "gost";

    // Includes the tolerated historical Guest catalog row, never an assignment requirement.
    public static readonly string[] All =
    [
        PhysicalPersons,
        LegalPersons,
        Capital,
        Limits,
        Administrator,
        HumanResources,
        ItAdmin,
        Guest
    ];

    public static readonly string[] BusinessModules =
    [PhysicalPersons, LegalPersons, Capital, Limits];

    public static readonly string[] Assignable =
    [Administrator, Capital, LegalPersons, PhysicalPersons, Limits, HumanResources, ItAdmin];
}
