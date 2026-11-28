using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Usuarios.Api.Models;

[Table("PerfilesUsuario")]
public class PerfilUsuario
{
    [Key]
    [Column("IdPerfil")]
    public int IdPerfil { get; set; }

    [Required]
    [StringLength(450)]
    [Column("UsuarioId")]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    [Column("Email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    [Column("Nombres")]
    public string Nombres { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    [Column("Apellidos")]
    public string Apellidos { get; set; } = string.Empty;

    [StringLength(20)]
    [Column("Telefono")]
    public string Telefono { get; set; } = string.Empty;

    [StringLength(250)]
    [Column("Direccion")]
    public string Direccion { get; set; } = string.Empty;

    [Column("Activo")]
    public bool Activo { get; set; } = true;

    [Column("FechaRegistro")]
    public DateTime FechaRegistro { get; set; } = DateTime.Now;
}
