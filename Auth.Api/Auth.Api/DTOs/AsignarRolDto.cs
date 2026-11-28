using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs;

public class AsignarRolDto
{
    public string? UsuarioId { get; set; }

    [EmailAddress]
    public string? Email { get; set; }

    [Required]
    [StringLength(50)]
    public string NuevoRol { get; set; } = string.Empty;
}
