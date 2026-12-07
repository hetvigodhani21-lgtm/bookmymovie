using System.ComponentModel.DataAnnotations;

namespace BookMyMovie.Web.ViewModels;

/// <summary>TempData keys for one-off success/error banners shown by the layouts.</summary>
public static class Flash
{
    public const string Success = "Flash.Success";
    public const string Error = "Flash.Error";
}

/// <summary>Poster image (or generated placeholder). Set <paramref name="Eager"/> for posters that are visible without scrolling.</summary>
public sealed record PosterViewModel(int MovieId, string Title, string? PosterPath, string? CssClass = null, bool Eager = false);

public sealed class LoginViewModel
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterViewModel
{
    [Required, StringLength(100), Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Phone, StringLength(15), Display(Name = "Mobile number (optional)")]
    public string? PhoneNumber { get; set; }

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The passwords do not match."), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}
