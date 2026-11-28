using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.DTOs;

public class CrearPerfilDto
{
    [Required]
    [StringLength(450)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string Nombres { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string Apellidos { get; set; } = string.Empty;

    [StringLength(20)]
    public string Telefono { get; set; } = string.Empty;

    [StringLength(250)]
    public string Direccion { get; set; } = string.Empty;
}

public class ActualizarMiPerfilDto
{
    [Required]
    [StringLength(100)]
    public string Nombres { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string Apellidos { get; set; } = string.Empty;

    [StringLength(20)]
    public string Telefono { get; set; } = string.Empty;

    [StringLength(250)]
    public string Direccion { get; set; } = string.Empty;
}

public class ActualizarPerfilAdminDto
{
    [Required]
    [StringLength(100)]
    public string Nombres { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string Apellidos { get; set; } = string.Empty;

    [StringLength(20)]
    public string Telefono { get; set; } = string.Empty;

    [StringLength(250)]
    public string Direccion { get; set; } = string.Empty;

    public bool Activo { get; set; } = true;
}
