using System.ComponentModel.DataAnnotations;
using MediRoute.Services;

namespace MediRoute.Web.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "Enter your phone number or username.")]
    [StringLength(32, ErrorMessage = "This is too long.")]
    [RegularExpression(Rules.LoginIdPattern, ErrorMessage = "Use letters and digits only.")]
    [Display(Name = "Phone number or username")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Enter your password.")]
    [StringLength(64, ErrorMessage = "This is too long.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}

public class RegisterViewModel
{
    [Required(ErrorMessage = "Enter your full name.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Your name must be 2 to 60 characters.")]
    [RegularExpression(Rules.NamePattern, ErrorMessage = "Use letters, spaces, dots, apostrophes and hyphens only.")]
    [Display(Name = "Full name")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Enter your mobile number.")]
    [RegularExpression(Rules.PhonePattern, ErrorMessage = "Enter 11 digits starting with 03, for example 03001234567.")]
    [Display(Name = "Mobile number")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Choose a password.")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "Your password must be 8 to 64 characters.")]
    [RegularExpression(Rules.PasswordPattern, ErrorMessage = "Your password must contain at least one letter and one number.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";
}

public class MedicineForm
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter the medicine name.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "The name must be 2 to 100 characters.")]
    public string Name { get; set; } = "";

    [StringLength(50, ErrorMessage = "The category can be at most 50 characters.")]
    public string? Category { get; set; }

    [Required(ErrorMessage = "Enter the price.")]
    [Range(typeof(decimal), "0.01", "100000", ErrorMessage = "The price must be between 0.01 and 100000.")]
    public decimal? Price { get; set; }
}

public class BatchForm
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a medicine.")]
    [Display(Name = "Medicine")]
    public int MedicineId { get; set; }

    [Required(ErrorMessage = "Enter the batch number.")]
    [StringLength(32, MinimumLength = 3, ErrorMessage = "The batch number must be 3 to 32 characters.")]
    [RegularExpression(Rules.BatchPattern, ErrorMessage = "Use letters, digits, hyphen, underscore or slash.")]
    [Display(Name = "Batch number")]
    public string BatchNo { get; set; } = "";

    [Required(ErrorMessage = "Enter the expiry date.")]
    [DataType(DataType.Date)]
    [DisplayFormat(DataFormatString = "{0:yyyy-MM-dd}", ApplyFormatInEditMode = true)]
    public DateTime? Expiry { get; set; }

    [Required(ErrorMessage = "Enter the quantity.")]
    [Range(1, Rules.MaxBatchQuantity, ErrorMessage = "The quantity must be between 1 and 100000.")]
    public int? Quantity { get; set; }
}

public class CatalogViewModel
{
    public string? Query { get; set; }
    public string Sort { get; set; } = "name";
    public IReadOnlyList<StockRow> Rows { get; set; } = Array.Empty<StockRow>();
}

public class DispatcherViewModel
{
    public IReadOnlyList<IncidentView> Incidents { get; set; } = Array.Empty<IncidentView>();
    public IReadOnlyList<OrderView> Orders { get; set; } = Array.Empty<OrderView>();
    public DashboardCounts Counts { get; set; } = default!;
}

public class MedicinesViewModel
{
    public IReadOnlyList<StockRow> Rows { get; set; } = Array.Empty<StockRow>();
    public MedicineForm Form { get; set; } = new();
}

public class BatchesViewModel
{
    public IReadOnlyList<BatchRow> Batches { get; set; } = Array.Empty<BatchRow>();
    public IReadOnlyList<StockRow> Medicines { get; set; } = Array.Empty<StockRow>();
    public BatchForm Form { get; set; } = new();
}

public class RecallViewModel
{
    public string? BatchNo { get; set; }
    public string? Error { get; set; }
    public IReadOnlyList<RecallRow>? Rows { get; set; }
}

public class HomeViewModel
{
    public int Hospitals { get; set; }
    public int Pharmacies { get; set; }
    public int Junctions { get; set; }
    public int RoadSegments { get; set; }
    public int AreaKm2 { get; set; }
}

public class BenchmarksViewModel
{
    public MediRoute.Engine.Benchmarks.BenchmarkReport? Report { get; set; }
    public bool Running { get; set; }
}
