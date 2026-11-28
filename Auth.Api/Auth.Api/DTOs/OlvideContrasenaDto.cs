using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs;

public class OlvideContrasenaDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}
