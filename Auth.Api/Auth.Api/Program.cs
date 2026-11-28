using System.Net.Http.Json;
using System.Text;
using Auth.Api.Data;
using Auth.Api.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

var authConnection = builder.Configuration.GetConnectionString("AuthConnection")
    ?? throw new InvalidOperationException("Falta configurar ConnectionStrings:AuthConnection");

builder.Services.AddDbContext<AuthDBContext>(options =>
    options.UseSqlServer(authConnection));

builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = true;

    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.AllowedForNewUsers = true;

    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<AuthDBContext>()
.AddDefaultTokenProviders();

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Falta configurar Jwt:Key");
var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Falta configurar Jwt:Issuer");
var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Falta configurar Jwt:Audience");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization();

var usuariosApiUrl = builder.Configuration["Servicios:UsuariosApi"]
    ?? throw new InvalidOperationException("Falta configurar Servicios:UsuariosApi");
builder.Services.AddHttpClient("UsuariosApi", client =>
{
    client.BaseAddress = new Uri(usuariosApiUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

var notificacionesApiUrl = builder.Configuration["Servicios:NotificacionesApi"]
    ?? throw new InvalidOperationException("Falta configurar Servicios:NotificacionesApi");
builder.Services.AddHttpClient("NotificacionesApi", client =>
{
    client.BaseAddress = new Uri(notificacionesApiUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowLocalWeb", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            (uri.Host == "localhost" || uri.Host == "127.0.0.1"))
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Auth.Api", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Ingrese el token JWT en formato Bearer."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("AllowLocalWeb");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

if (!EF.IsDesignTime)
{
    await InicializarRolesYAdminAsync(app);
}

app.Run();

static async Task InicializarRolesYAdminAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AuthSeeding");

    try
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<AuthDBContext>();
        if (!await dbContext.Database.CanConnectAsync())
        {
            logger.LogWarning("No se pudo conectar a AuthDB para el seeding inicial. Aplique las migraciones primero.");
            return;
        }

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var httpClientFactory = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        foreach (var rol in new[] { "Cliente", "Administrador" })
        {
            if (!await roleManager.RoleExistsAsync(rol))
            {
                await roleManager.CreateAsync(new IdentityRole(rol));
            }
        }

        const string adminEmail = "admin@sistema.com";
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser is null)
        {
            adminUser = new IdentityUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true
            };

            var resultado = await userManager.CreateAsync(adminUser, "Admin123*");
            if (resultado.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, "Administrador");
            }
        }
        else if (!await userManager.IsInRoleAsync(adminUser, "Administrador"))
        {
            await userManager.AddToRoleAsync(adminUser, "Administrador");
        }

        if (adminUser is not null)
        {
            try
            {
                var client = httpClientFactory.CreateClient("UsuariosApi");
                var internalKey = configuration["InternalSecurity:ApiKey"] ?? string.Empty;
                var perfilAdmin = new CrearPerfilUsuarioDto
                {
                    UsuarioId = adminUser.Id,
                    Email = adminEmail,
                    Nombres = "Administrador",
                    Apellidos = "Sistema",
                    Telefono = string.Empty,
                    Direccion = string.Empty
                };

                using var request = new HttpRequestMessage(HttpMethod.Post, "api/usuarios")
                {
                    Content = JsonContent.Create(perfilAdmin)
                };
                request.Headers.Add("X-Internal-Key", internalKey);

                await client.SendAsync(request);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogInformation("Usuarios.Api no disponible durante el seeding de admin; el perfil se sincronizará cuando esté disponible.");
            }
        }
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Omitiendo seeding inicial de AuthDB (verifique que las migraciones estén aplicadas).");
    }
}
