using System.Security.Cryptography;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using Notificaciones.Api.Data;
using Notificaciones.Api.DTOs;
using Notificaciones.Api.Models;

namespace Notificaciones.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NotificacionesController : ControllerBase
{
    private readonly NotificacionesDBContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<NotificacionesController> _logger;

    public NotificacionesController(
        NotificacionesDBContext context,
        IConfiguration configuration,
        ILogger<NotificacionesController> logger)
    {
        _context = context;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("enviar")]
    [AllowAnonymous]
    public async Task<IActionResult> EnviarNotificacion([FromBody] EnviarNotificacionDto dto)
    {
        if (!ValidarApiKeyInterna())
        {
            return Unauthorized(new { mensaje = "Clave API inválida o ausente." });
        }

        var log = new NotificacionLog
        {
            Destinatario = dto.Destinatario,
            Asunto = dto.Asunto,
            Tipo = dto.Tipo,
            Contenido = dto.Contenido,
            EstadoEnvio = "Fallido",
            FechaEnvio = DateTime.Now
        };

        var smtpHost = _configuration["Smtp:Host"] ?? "smtp.gmail.com";
        var smtpPort = int.TryParse(_configuration["Smtp:Port"], out var port) ? port : 587;
        var smtpEmail = _configuration["Smtp:Email"];
        var smtpPassword = _configuration["Smtp:Password"];

        if (string.IsNullOrWhiteSpace(smtpEmail) ||
            string.IsNullOrWhiteSpace(smtpPassword) ||
            smtpEmail.StartsWith("CONFIGURAR_EN_USER_SECRETS", StringComparison.OrdinalIgnoreCase) ||
            smtpPassword.StartsWith("CONFIGURAR_EN_USER_SECRETS", StringComparison.OrdinalIgnoreCase))
        {
            log.DetalleError = "Configuración SMTP incompleta en User Secrets.";
            _context.NotificacionesLog.Add(log);
            await _context.SaveChangesAsync();

            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje = "El servicio SMTP no está configurado.",
                idNotificacion = log.IdNotificacion
            });
        }

        try
        {
            var mensaje = new MimeMessage();
            mensaje.From.Add(new MailboxAddress("Sistema Autenticación Distribuido", smtpEmail));
            mensaje.To.Add(MailboxAddress.Parse(dto.Destinatario));
            mensaje.Subject = dto.Asunto;
            mensaje.Body = new TextPart("plain") { Text = dto.Contenido };

            using var smtpClient = new SmtpClient();
            smtpClient.Timeout = 10000;
            await smtpClient.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTls);
            await smtpClient.AuthenticateAsync(smtpEmail, smtpPassword);
            await smtpClient.SendAsync(new MailKit.SendRequest(mensaje));
            await smtpClient.DisconnectAsync(true);

            log.EstadoEnvio = "Enviado";
            log.DetalleError = null;
            _context.NotificacionesLog.Add(log);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                mensaje = "Notificación enviada correctamente.",
                idNotificacion = log.IdNotificacion
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al enviar correo SMTP a {Destinatario}", dto.Destinatario);

            log.EstadoEnvio = "Fallido";
            log.DetalleError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            _context.NotificacionesLog.Add(log);
            await _context.SaveChangesAsync();

            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje = "No se pudo enviar la notificación por correo electrónico en este momento.",
                idNotificacion = log.IdNotificacion
            });
        }
    }

    [HttpGet("historial")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetHistorial()
    {
        var historial = await _context.NotificacionesLog
            .AsNoTracking()
            .OrderByDescending(n => n.FechaEnvio)
            .ToListAsync();

        return Ok(historial);
    }

    private bool ValidarApiKeyInterna()
    {
        var expectedKey = _configuration["InternalSecurity:ApiKey"];
        if (string.IsNullOrWhiteSpace(expectedKey) ||
            !Request.Headers.TryGetValue("X-Api-Key", out var providedKey))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedKey),
            Encoding.UTF8.GetBytes(providedKey.ToString()));
    }
}
