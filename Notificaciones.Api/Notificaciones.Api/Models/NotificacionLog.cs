using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notificaciones.Api.Models;

[Table("NotificacionesLog")]
public class NotificacionLog
{
    [Key]
    [Column("IdNotificacion")]
    public int IdNotificacion { get; set; }

    [Required]
    [StringLength(150)]
    [Column("Destinatario")]
    public string Destinatario { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    [Column("Asunto")]
    public string Asunto { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    [Column("Tipo")]
    public string Tipo { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    [Column("Contenido")]
    public string Contenido { get; set; } = string.Empty;

    [Required]
    [StringLength(30)]
    [Column("EstadoEnvio")]
    public string EstadoEnvio { get; set; } = string.Empty;

    [StringLength(500)]
    [Column("DetalleError")]
    public string? DetalleError { get; set; }

    [Column("FechaEnvio")]
    public DateTime FechaEnvio { get; set; } = DateTime.Now;
}
