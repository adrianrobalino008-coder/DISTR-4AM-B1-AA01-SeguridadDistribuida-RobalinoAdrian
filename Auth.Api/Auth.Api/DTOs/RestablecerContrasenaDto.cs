using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs;

public class RestablecerContrasenaDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string NuevaPassword { get; set; } = string.Empty;
}
