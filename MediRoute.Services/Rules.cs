namespace MediRoute.Services;

/// <summary>
/// Single place for validation rules. The web forms, the services and the tests all use these,
/// so a rule is never defined twice. The server is always the final check; the browser only gives early feedback.
/// </summary>
public static class Rules
{
    // ---- text patterns ----
    /// <summary>Pakistani mobile number: exactly 11 digits starting with 03 (for example 03001234567).</summary>
    public const string PhonePattern = @"^03[0-9]{9}$";

    /// <summary>Latin letters, spaces, dots, apostrophes and hyphens; must start with a letter.</summary>
    public const string NamePattern = @"^[A-Za-z][A-Za-z .'-]*$";

    /// <summary>At least one letter and one digit.</summary>
    public const string PasswordPattern = @"^(?=.*[A-Za-z])(?=.*[0-9]).+$";

    /// <summary>Phone number for customers, or a staff username (letters, digits, dot, underscore, hyphen).</summary>
    public const string LoginIdPattern = @"^[A-Za-z0-9._-]+$";

    /// <summary>Batch numbers: letters, digits, hyphen, underscore, slash.</summary>
    public const string BatchPattern = @"^[A-Za-z0-9][A-Za-z0-9_/-]*$";

    // ---- limits ----
    public const int MaxQuantityPerItem = 20;
    public const int MaxItemsPerOrder = 10;
    public const int MaxActiveOrdersPerCustomer = 5;
    public const int MaxBatchQuantity = 100_000;
    public const decimal MaxPrice = 100_000m;

    // ---- account security ----
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    // ---- delivery and simulation ----
    /// <summary>A delivery batch holds at most 12 stops (the Held-Karp limit, A-8).</summary>
    public const int MaxStopsPerBatch = 12;
    public static readonly double[] SimulationSpeeds = [1, 5, 10];

    // ---- allowed values ----
    public static readonly string[] EmergencyTypes = ["Cardiac", "Accident", "Other"];
    public static readonly string[] FailureReasons = ["Customer unavailable", "Wrong address", "Customer refused", "Other"];

    /// <summary>Cuts text to a maximum length (database columns have limits, so nothing can overflow).</summary>
    public static string Cut(string? text, int max)
    {
        text ??= "";
        return text.Length <= max ? text : text[..max];
    }
}
