using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Auth.Api.DTOs;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("registro")]
    [AllowAnonymous]
    public async Task<IActionResult> Registrar([FromBody] RegistroDto dto)
    {
        var usuario = new IdentityUser
        {
            UserName = dto.Email,
            Email = dto.Email,
            EmailConfirmed = true
        };

        var resultadoCreacion = await _userManager.CreateAsync(usuario, dto.Password);
        if (!resultadoCreacion.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "No se pudo registrar el usuario.",
                errores = resultadoCreacion.Errors.Select(e => e.Description)
            });
        }

        var resultadoRol = await _userManager.AddToRoleAsync(usuario, "Cliente");
        if (!resultadoRol.Succeeded)
        {
            await _userManager.DeleteAsync(usuario);
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                mensaje = "No se pudo asignar el rol inicial al usuario."
            });
        }

        var perfilDto = new CrearPerfilUsuarioDto
        {
            UsuarioId = usuario.Id,
            Email = dto.Email,
            Nombres = dto.Nombres,
            Apellidos = dto.Apellidos,
            Telefono = dto.Telefono,
            Direccion = dto.Direccion
        };

        var resultadoPerfil = await CrearPerfilConCompensacionAsync(usuario, perfilDto);
        if (!resultadoPerfil.Exito)
        {
            return StatusCode(resultadoPerfil.StatusCode, new { mensaje = resultadoPerfil.Mensaje });
        }

        // Notificación de bienvenida best-effort: no revierte el registro si Notificaciones.Api falla.
        var notificacion = new EnviarNotificacionDto
        {
            Destinatario = dto.Email,
            Asunto = "Bienvenido al Sistema Distribuido",
            Tipo = "Bienvenida",
            Contenido = $"Hola {dto.Nombres} {dto.Apellidos}, tu cuenta ha sido registrada exitosamente."
        };

        var notifResultado = await EnviarNotificacionInternaAsync(notificacion);
        if (!notifResultado.Exito)
        {
            return Ok(new
            {
                mensaje = "Usuario registrado correctamente.",
                usuarioId = usuario.Id,
                advertencia = "No se pudo enviar el correo de bienvenida en este momento."
            });
        }

        return Ok(new
        {
            mensaje = "Usuario registrado correctamente.",
            usuarioId = usuario.Id
        });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var usuario = await _userManager.FindByEmailAsync(dto.Email);
        if (usuario is null)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        var resultado = await _signInManager.CheckPasswordSignInAsync(
            usuario,
            dto.Password,
            lockoutOnFailure: true);

        if (resultado.IsLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new
            {
                mensaje = "Cuenta bloqueada temporalmente por múltiples intentos fallidos. Intente nuevamente en unos minutos."
            });
        }

        if (!resultado.Succeeded)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        return Ok(await GenerarRespuestaJwtAsync(usuario));
    }

    [HttpPost("google")]
    [AllowAnonymous]
    public async Task<IActionResult> GoogleLogin([FromBody] GoogleLoginDto dto)
    {
        var googleClientId = _configuration["Google:ClientId"];
        if (string.IsNullOrWhiteSpace(googleClientId) ||
            googleClientId.StartsWith("CONFIGURAR_EN_USER_SECRETS", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                mensaje = "Google:ClientId no está configurado en el servidor."
            });
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { googleClientId }
            };
            payload = await GoogleJsonWebSignature.ValidateAsync(dto.IdToken, settings);
        }
        catch (InvalidJwtException)
        {
            return Unauthorized(new { mensaje = "El token de Google es inválido o ha expirado." });
        }

        if (string.IsNullOrWhiteSpace(payload.Email))
        {
            return Unauthorized(new { mensaje = "El token de Google no contiene un correo electrónico válido." });
        }

        var usuario = await _userManager.FindByEmailAsync(payload.Email);
        if (usuario is null)
        {
            usuario = new IdentityUser
            {
                UserName = payload.Email,
                Email = payload.Email,
                EmailConfirmed = true
            };

            var creacion = await _userManager.CreateAsync(usuario);
            if (!creacion.Succeeded)
            {
                return BadRequest(new
                {
                    mensaje = "No se pudo crear la cuenta asociada a Google.",
                    errores = creacion.Errors.Select(e => e.Description)
                });
            }

            var asignacionRol = await _userManager.AddToRoleAsync(usuario, "Cliente");
            if (!asignacionRol.Succeeded)
            {
                await _userManager.DeleteAsync(usuario);
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    mensaje = "No se pudo asignar el rol inicial al usuario de Google."
                });
            }

            var perfilDto = new CrearPerfilUsuarioDto
            {
                UsuarioId = usuario.Id,
                Email = payload.Email,
                Nombres = string.IsNullOrWhiteSpace(payload.GivenName)
                    ? (string.IsNullOrWhiteSpace(payload.Name) ? "Usuario" : payload.Name)
                    : payload.GivenName,
                Apellidos = string.IsNullOrWhiteSpace(payload.FamilyName) ? "Google" : payload.FamilyName,
                Telefono = string.Empty,
                Direccion = string.Empty
            };

            var resultadoPerfil = await CrearPerfilConCompensacionAsync(usuario, perfilDto);
            if (!resultadoPerfil.Exito)
            {
                return StatusCode(resultadoPerfil.StatusCode, new { mensaje = resultadoPerfil.Mensaje });
            }
        }

        if (await _userManager.IsLockedOutAsync(usuario))
        {
            return StatusCode(StatusCodes.Status423Locked, new
            {
                mensaje = "Cuenta bloqueada temporalmente."
            });
        }

        var loginsExternos = await _userManager.GetLoginsAsync(usuario);
        var yaVinculado = loginsExternos.Any(l => l.LoginProvider == "Google" && l.ProviderKey == payload.Subject);
        if (!yaVinculado)
        {
            var infoLogin = new UserLoginInfo("Google", payload.Subject, "Google");
            var vinculo = await _userManager.AddLoginAsync(usuario, infoLogin);
            if (!vinculo.Succeeded)
            {
                _logger.LogWarning("No se pudo vincular el login de Google para el usuario {UsuarioId}.", usuario.Id);
            }
        }

        return Ok(await GenerarRespuestaJwtAsync(usuario));
    }

    [HttpPost("olvide-contrasena")]
    [AllowAnonymous]
    public async Task<IActionResult> OlvideContrasena([FromBody] OlvideContrasenaDto dto)
    {
        const string mensajeGenerico = "Si el correo existe en nuestro sistema, recibirás un token para restablecer tu contraseña.";

        var usuario = await _userManager.FindByEmailAsync(dto.Email);
        if (usuario is null)
        {
            return Ok(new { mensaje = mensajeGenerico });
        }

        var tokenRecuperacion = await _userManager.GeneratePasswordResetTokenAsync(usuario);

        var notificacion = new EnviarNotificacionDto
        {
            Destinatario = usuario.Email ?? dto.Email,
            Asunto = "Recuperación de contraseña",
            Tipo = "RecuperacionContrasena",
            Contenido = $"Tu token temporal de recuperación de contraseña es: {tokenRecuperacion}"
        };

        var envio = await EnviarNotificacionInternaAsync(notificacion);
        if (!envio.Exito)
        {
            return StatusCode(envio.StatusCode, new
            {
                mensaje = envio.StatusCode == StatusCodes.Status408RequestTimeout
                    ? "Notificaciones.Api tardó demasiado al intentar enviar el correo de recuperación."
                    : "No se pudo enviar el correo de recuperación en este momento."
            });
        }

        return Ok(new { mensaje = mensajeGenerico });
    }

    [HttpPost("restablecer-contrasena")]
    [AllowAnonymous]
    public async Task<IActionResult> RestablecerContrasena([FromBody] RestablecerContrasenaDto dto)
    {
        var usuario = await _userManager.FindByEmailAsync(dto.Email);
        if (usuario is null)
        {
            return BadRequest(new { mensaje = "No se pudo restablecer la contraseña con los datos proporcionados." });
        }

        var resultado = await _userManager.ResetPasswordAsync(usuario, dto.Token, dto.NuevaPassword);
        if (!resultado.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "El token es inválido, expiró, ya fue utilizado o la contraseña no cumple los requisitos.",
                errores = resultado.Errors.Select(e => e.Description)
            });
        }

        return Ok(new { mensaje = "Contraseña restablecida correctamente." });
    }

    [HttpPut("asignar-rol")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> AsignarRol([FromBody] AsignarRolDto dto)
    {
        if (dto.NuevoRol is not ("Cliente" or "Administrador"))
        {
            return BadRequest(new { mensaje = "El rol permitido debe ser 'Cliente' o 'Administrador'." });
        }

        if (string.IsNullOrWhiteSpace(dto.UsuarioId) && string.IsNullOrWhiteSpace(dto.Email))
        {
            return BadRequest(new { mensaje = "Debe especificar UsuarioId o Email." });
        }

        IdentityUser? usuario = !string.IsNullOrWhiteSpace(dto.UsuarioId)
            ? await _userManager.FindByIdAsync(dto.UsuarioId)
            : await _userManager.FindByEmailAsync(dto.Email!);

        if (usuario is null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado en AuthDB." });
        }

        if (!await _roleManager.RoleExistsAsync(dto.NuevoRol))
        {
            return BadRequest(new { mensaje = $"El rol '{dto.NuevoRol}' no existe." });
        }

        var rolesActuales = await _userManager.GetRolesAsync(usuario);
        var remover = await _userManager.RemoveFromRolesAsync(usuario, rolesActuales);
        if (!remover.Succeeded)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "No se pudieron actualizar los roles actuales." });
        }

        var agregar = await _userManager.AddToRoleAsync(usuario, dto.NuevoRol);
        if (!agregar.Succeeded)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "No se pudo asignar el nuevo rol." });
        }

        return Ok(new
        {
            mensaje = $"Rol '{dto.NuevoRol}' asignado correctamente. El cambio aplicará en el próximo JWT emitido.",
            usuarioId = usuario.Id,
            email = usuario.Email,
            rol = dto.NuevoRol
        });
    }

    [HttpGet("usuarios-roles")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetUsuariosRoles()
    {
        var usuarios = await _userManager.Users
            .AsNoTracking()
            .OrderBy(u => u.Email)
            .ToListAsync();

        var resultado = new List<object>(usuarios.Count);
        foreach (var usuario in usuarios)
        {
            var roles = await _userManager.GetRolesAsync(usuario);
            var bloqueado = await _userManager.IsLockedOutAsync(usuario);

            resultado.Add(new
            {
                usuarioId = usuario.Id,
                email = usuario.Email,
                roles,
                bloqueado,
                lockoutEnd = usuario.LockoutEnd,
                intentosFallidos = usuario.AccessFailedCount
            });
        }

        return Ok(resultado);
    }

    private async Task<(bool Exito, int StatusCode, string Mensaje)> CrearPerfilConCompensacionAsync(
        IdentityUser usuario,
        CrearPerfilUsuarioDto perfilDto)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("UsuariosApi");
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/usuarios")
            {
                Content = JsonContent.Create(perfilDto)
            };
            request.Headers.Add("X-Internal-Key", ObtenerClaveInterna());

            using var response = await client.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                return (true, StatusCodes.Status201Created, string.Empty);
            }

            await _userManager.DeleteAsync(usuario);
            return (false, (int)response.StatusCode,
                "El registro fue revertido porque Usuarios.Api rechazó la creación del perfil.");
        }
        catch (TaskCanceledException)
        {
            await _userManager.DeleteAsync(usuario);
            return (false, StatusCodes.Status408RequestTimeout,
                "El registro fue revertido por tiempo de espera agotado al conectar con Usuarios.Api.");
        }
        catch (HttpRequestException)
        {
            await _userManager.DeleteAsync(usuario);
            return (false, StatusCodes.Status503ServiceUnavailable,
                "El registro fue revertido porque Usuarios.Api no está disponible en este momento.");
        }
    }

    private async Task<(bool Exito, int StatusCode)> EnviarNotificacionInternaAsync(EnviarNotificacionDto notificacion)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("NotificacionesApi");
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/notificaciones/enviar")
            {
                Content = JsonContent.Create(notificacion)
            };
            request.Headers.Add("X-Api-Key", ObtenerClaveInterna());

            using var response = await client.SendAsync(request);
            return response.IsSuccessStatusCode
                ? (true, (int)response.StatusCode)
                : (false, StatusCodes.Status503ServiceUnavailable);
        }
        catch (TaskCanceledException)
        {
            return (false, StatusCodes.Status408RequestTimeout);
        }
        catch (HttpRequestException)
        {
            return (false, StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task<object> GenerarRespuestaJwtAsync(IdentityUser usuario)
    {
        var roles = await _userManager.GetRolesAsync(usuario);
        var rolPrincipal = roles.FirstOrDefault() ?? "Cliente";

        var jwtKey = _configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Falta configurar Jwt:Key.");
        var jwtIssuer = _configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Falta configurar Jwt:Issuer.");
        var jwtAudience = _configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Falta configurar Jwt:Audience.");
        var expiracionMinutos = int.TryParse(_configuration["Jwt:ExpirationMinutes"], out var mins) ? mins : 60;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.Id),
            new(JwtRegisteredClaimNames.Email, usuario.Email ?? string.Empty),
            new("role", rolPrincipal),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var clave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var credenciales = new SigningCredentials(clave, SecurityAlgorithms.HmacSha256);
        var expiracion = DateTime.UtcNow.AddMinutes(expiracionMinutos);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: jwtIssuer,
            audience: jwtAudience,
            claims: claims,
            expires: expiracion,
            signingCredentials: credenciales);

        var tokenJwt = new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);

        return new
        {
            token = tokenJwt,
            expiracion,
            usuarioId = usuario.Id,
            email = usuario.Email,
            rol = rolPrincipal
        };
    }

    private string ObtenerClaveInterna()
    {
        return _configuration["InternalSecurity:ApiKey"]
            ?? throw new InvalidOperationException("Falta configurar InternalSecurity:ApiKey.");
    }
}
