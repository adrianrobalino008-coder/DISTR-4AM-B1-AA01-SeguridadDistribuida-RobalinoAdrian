using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Usuarios.Api.Data;
using Usuarios.Api.DTOs;
using Usuarios.Api.Models;

namespace Usuarios.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsuariosController : ControllerBase
{
    private readonly UsuariosDBContext _context;
    private readonly IConfiguration _configuration;

    public UsuariosController(UsuariosDBContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> CrearPerfil([FromBody] CrearPerfilDto dto)
    {
        if (!ValidarClaveInterna())
        {
            return Unauthorized(new { mensaje = "Clave interna inválida o ausente." });
        }

        var existePerfil = await _context.PerfilesUsuario
            .AsNoTracking()
            .AnyAsync(p => p.UsuarioId == dto.UsuarioId);

        if (existePerfil)
        {
            return Conflict(new { mensaje = "Ya existe un perfil registrado para este UsuarioId." });
        }

        var perfil = new PerfilUsuario
        {
            UsuarioId = dto.UsuarioId,
            Email = dto.Email,
            Nombres = dto.Nombres,
            Apellidos = dto.Apellidos,
            Telefono = dto.Telefono,
            Direccion = dto.Direccion,
            Activo = true,
            FechaRegistro = DateTime.Now
        };

        _context.PerfilesUsuario.Add(perfil);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetUsuarioPorId), new { id = perfil.IdPerfil }, perfil);
    }

    [HttpGet("mi-perfil")]
    [Authorize]
    public async Task<IActionResult> GetMiPerfil()
    {
        var usuarioId = ObtenerUsuarioIdDesdeToken();
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return Unauthorized(new { mensaje = "El token no contiene el identificador del usuario." });
        }

        var perfil = await _context.PerfilesUsuario
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "No se encontró el perfil para el usuario autenticado." });
        }

        return Ok(perfil);
    }

    [HttpPut("mi-perfil")]
    [Authorize]
    public async Task<IActionResult> ActualizarMiPerfil([FromBody] ActualizarMiPerfilDto dto)
    {
        var usuarioId = ObtenerUsuarioIdDesdeToken();
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return Unauthorized(new { mensaje = "El token no contiene el identificador del usuario." });
        }

        var perfil = await _context.PerfilesUsuario
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "No se encontró el perfil para el usuario autenticado." });
        }

        perfil.Nombres = dto.Nombres;
        perfil.Apellidos = dto.Apellidos;
        perfil.Telefono = dto.Telefono;
        perfil.Direccion = dto.Direccion;

        await _context.SaveChangesAsync();
        return Ok(perfil);
    }

    [HttpGet]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetUsuarios()
    {
        var perfiles = await _context.PerfilesUsuario
            .AsNoTracking()
            .OrderByDescending(p => p.FechaRegistro)
            .ToListAsync();

        return Ok(perfiles);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetUsuarioPorId(int id)
    {
        var perfil = await _context.PerfilesUsuario
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.IdPerfil == id);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil de usuario no encontrado." });
        }

        return Ok(perfil);
    }

    [HttpGet("por-usuario/{usuarioId}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetPorUsuarioId(string usuarioId)
    {
        var perfil = await _context.PerfilesUsuario
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil de usuario no encontrado para ese UsuarioId." });
        }

        return Ok(perfil);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> ActualizarPerfil(int id, [FromBody] ActualizarPerfilAdminDto dto)
    {
        var perfil = await _context.PerfilesUsuario.FirstOrDefaultAsync(p => p.IdPerfil == id);
        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil de usuario no encontrado." });
        }

        perfil.Nombres = dto.Nombres;
        perfil.Apellidos = dto.Apellidos;
        perfil.Telefono = dto.Telefono;
        perfil.Direccion = dto.Direccion;
        perfil.Activo = dto.Activo;

        await _context.SaveChangesAsync();
        return Ok(perfil);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> EliminarPerfil(int id)
    {
        var perfil = await _context.PerfilesUsuario.FirstOrDefaultAsync(p => p.IdPerfil == id);
        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil de usuario no encontrado." });
        }

        _context.PerfilesUsuario.Remove(perfil);
        await _context.SaveChangesAsync();

        return Ok(new { mensaje = "Perfil eliminado correctamente.", idPerfil = id });
    }

    private string? ObtenerUsuarioIdDesdeToken()
    {
        return User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    private bool ValidarClaveInterna()
    {
        var expectedKey = _configuration["InternalSecurity:ApiKey"];
        if (string.IsNullOrWhiteSpace(expectedKey) ||
            !Request.Headers.TryGetValue("X-Internal-Key", out var providedKey))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedKey),
            Encoding.UTF8.GetBytes(providedKey.ToString()));
    }
}
