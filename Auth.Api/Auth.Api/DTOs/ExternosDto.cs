namespace Auth.Api.DTOs;

public class CrearPerfilUsuarioDto
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Nombres { get; set; } = string.Empty;
    public string Apellidos { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
}

public class EnviarNotificacionDto
{
    public string Destinatario { get; set; } = string.Empty;
    public string Asunto { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Contenido { get; set; } = string.Empty;
}
