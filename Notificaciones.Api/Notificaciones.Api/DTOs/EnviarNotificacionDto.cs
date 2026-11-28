using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.DTOs;

public class EnviarNotificacionDto
{
    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Destinatario { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Asunto { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string Tipo { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string Contenido { get; set; } = string.Empty;
}
