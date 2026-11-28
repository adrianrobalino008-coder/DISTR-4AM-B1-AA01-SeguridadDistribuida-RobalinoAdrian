# Sistema de Autenticación Distribuido (.NET 10)

Arquitectura distribuida compuesta por **3 microservicios Web API en `.NET 10`** con bases de datos aisladas en SQL Server y una **vista web mínima para Google Sign-In**.

---

## 1. Arquitectura, puertos y bases de datos

| Componente | Puerto HTTPS | Puerto HTTP | Base de datos (`localhost`) | Responsabilidad |
| :--- | :--- | :--- | :--- | :--- |
| **`Auth.Api`** | `https://localhost:7001` | `http://localhost:5001` | `AuthDB` | Registro, Login, Lockout, JWT, Google OAuth, Recuperación de contraseña y Roles |
| **`Usuarios.Api`** | `https://localhost:7002` | `http://localhost:5002` | `UsuariosDB` | Perfiles de usuario (`PerfilesUsuario`), consulta y edición (`mi-perfil` y admin) |
| **`Notificaciones.Api`** | `https://localhost:7003` | `http://localhost:5003` | `NotificacionesDB` | Envío real de correos SMTP (MailKit) y auditoría (`NotificacionesLog`) |
| **`GoogleLoginWeb/`** | — | `http://localhost:5500` | — | Página `index.html` con Google Identity Services para obtener `idToken` y probar `/api/auth/google` |

### Reglas clave de diseño
- **Sin llaves foráneas físicas entre bases de datos:** Cada servicio administra su propia base (`AuthDB`, `UsuariosDB`, `NotificacionesDB`). La relación se mantiene de forma lógica mediante `UsuarioId` (`Id` de ASP.NET Identity) y `Email`.
- **Compensación distribuida:** Si al registrar un usuario (normal o por Google) `Usuarios.Api` falla, tarda más de 5 segundos (`408`) o está caída (`503`), `Auth.Api` elimina automáticamente al usuario recién creado en `AuthDB` para evitar usuarios huérfanos.
- **Notificaciones best-effort en registro:** Si falla `Notificaciones.Api` al enviar el correo de bienvenida, el registro **no** se revierte; devuelve `200 OK` con una advertencia informativa.

---

## 2. Requisitos previos

- **.NET 10 SDK** (`10.0.x`)
- **SQL Server** local en ejecución (`Server=localhost`, Windows Authentication)
- **Visual Studio** (con los 3 proyectos) o terminal PowerShell
- *(Solo si necesitas regenerar/aplicar migraciones)* `dotnet-ef`:
  ```powershell
  dotnet tool install --global dotnet-ef --version 10.0.14
  ```
- *(Recomendado en Windows para evitar errores de certificado al usar `fetch` desde el navegador)*:
  ```powershell
  dotnet dev-certs https --trust
  ```

---

## 3. Configuración de Secretos (`User Secrets`)

Los archivos `appsettings.json` contienen cadenas de conexión locales y marcadores de posición (`CONFIGURAR_EN_USER_SECRETS_...`). Las claves reales deben guardarse en **User Secrets** (en Desarrollo sobrescriben automáticamente a `appsettings.json` y no se suben a Git).

### Regla importante
- **`Jwt:Key`** (mínimo 32 caracteres) y **`InternalSecurity:ApiKey`** deben tener **exactamente el mismo valor** en los 3 proyectos.

### Cómo configurarlos en Visual Studio
Haz **clic derecho sobre cada proyecto** → **Administrar secretos de usuario** y guarda el JSON correspondiente (`Ctrl + S`):

1. **`Auth.Api`**
   ```json
   {
     "Jwt:Key": "ClaveSecretaSuperSeguraDeAlMenos32Caracteres2026!",
     "InternalSecurity:ApiKey": "ClaveInternaCompartida2026#",
     "Google:ClientId": "TU_CLIENT_ID.apps.googleusercontent.com"
   }
   ```
2. **`Usuarios.Api`**
   ```json
   {
     "Jwt:Key": "ClaveSecretaSuperSeguraDeAlMenos32Caracteres2026!",
     "InternalSecurity:ApiKey": "ClaveInternaCompartida2026#"
   }
   ```
3. **`Notificaciones.Api`**
   ```json
   {
     "Jwt:Key": "ClaveSecretaSuperSeguraDeAlMenos32Caracteres2026!",
     "InternalSecurity:ApiKey": "ClaveInternaCompartida2026#",
     "Smtp:Email": "tu_correo@gmail.com",
     "Smtp:Password": "tu_app_password_de_16_caracteres"
   }
   ```

### Cómo obtener las credenciales externas
- **`Google:ClientId`:**
  1. Ve a [Google Cloud Console](https://console.cloud.google.com/) → **APIs y servicios** → **Credenciales**.
  2. Crea un **ID de cliente de OAuth** tipo **Aplicación web**.
  3. En **Orígenes autorizados de JavaScript**, agrega `http://localhost:5500` y `http://127.0.0.1:5500`.
  4. Copia el **Client ID** (termina en `.apps.googleusercontent.com`).
- **`Smtp:Email` y `Smtp:Password`:**
  1. En tu cuenta de Google → **Seguridad**, activa la **Verificación en 2 pasos**.
  2. Genera una **Contraseña de aplicación** de 16 caracteres (no uses tu contraseña normal de Gmail).

---

## 4. Bases de datos y migraciones

Las migraciones iniciales (`Inicial`) ya están creadas dentro de cada proyecto. Si las ejecutas en una máquina nueva o necesitas reaplicarlas desde `C:\Users\adria\Desktop\tareadistribuida2`:

```powershell
dotnet ef database update --project Auth.Api\Auth.Api\Auth.Api.csproj --startup-project Auth.Api\Auth.Api\Auth.Api.csproj
dotnet ef database update --project Usuarios.Api\Usuarios.Api\Usuarios.Api.csproj --startup-project Usuarios.Api\Usuarios.Api\Usuarios.Api.csproj
dotnet ef database update --project Notificaciones.Api\Notificaciones.Api\Notificaciones.Api.csproj --startup-project Notificaciones.Api\Notificaciones.Api\Notificaciones.Api.csproj
```

Para inspeccionar los datos relacionados lógicamente entre las 3 bases en **SQL Server Management Studio (SSMS)**:

```sql
SELECT
    u.Id AS UsuarioId,
    u.Email,
    r.Name AS Rol,
    p.IdPerfil,
    p.Nombres,
    p.Apellidos,
    n.Tipo AS TipoNotificacion,
    n.EstadoEnvio,
    n.FechaEnvio
FROM AuthDB.dbo.AspNetUsers u
LEFT JOIN AuthDB.dbo.AspNetUserRoles ur ON u.Id = ur.UserId
LEFT JOIN AuthDB.dbo.AspNetRoles r      ON ur.RoleId = r.Id
LEFT JOIN UsuariosDB.dbo.PerfilesUsuario p ON u.Id = p.UsuarioId
LEFT JOIN NotificacionesDB.dbo.NotificacionesLog n ON u.Email = n.Destinatario;
```

---

## 5. Cómo ejecutar y activar los servicios

### Opción A: Visual Studio
Abre cada proyecto (o una solución que incluya los 3) y ejecútalos con el perfil **`https`** para que escuchen en `7001`, `7002` y `7003`.

### Opción B: Por consola (3 terminales en `C:\Users\adria\Desktop\tareadistribuida2`)
```powershell
# Terminal 1 (Usuarios.Api - ideal arrancarla primero para sincronizar el perfil admin)
dotnet run --project Usuarios.Api\Usuarios.Api\Usuarios.Api.csproj --launch-profile https

# Terminal 2 (Notificaciones.Api)
dotnet run --project Notificaciones.Api\Notificaciones.Api\Notificaciones.Api.csproj --launch-profile https

# Terminal 3 (Auth.Api)
dotnet run --project Auth.Api\Auth.Api\Auth.Api.csproj --launch-profile https
```

### Swagger UI (en modo Development)
- `Auth.Api`: `https://localhost:7001/swagger`
- `Usuarios.Api`: `https://localhost:7002/swagger`
- `Notificaciones.Api`: `https://localhost:7003/swagger`

### Usuario administrador inicial (Seeding automático)
Al arrancar `Auth.Api`, si no existen, se crean automáticamente:
- **Roles:** `Cliente`, `Administrador`
- **Usuario Admin:** `admin@sistema.com` / `Admin123*` (con rol `Administrador`)

*(Si `Usuarios.Api` estaba encendida al iniciar `Auth.Api`, también sincroniza automáticamente el perfil del administrador en `UsuariosDB`).*

---

## 6. Guía de uso de endpoints y funcionalidades

### A. Flujo estándar (Registro, Login y Perfil)
1. **Registrar cliente:** `POST https://localhost:7001/api/auth/registro`
   - Crea cuenta en `AuthDB` (rol `Cliente`), crea perfil en `UsuariosDB` y envía correo de bienvenida vía `Notificaciones.Api`.
   - *Prueba de resiliencia:* Detén `Usuarios.Api` e intenta registrar un usuario; `Auth.Api` devolverá `503` y revertirá el usuario en `AuthDB`.
2. **Iniciar sesión:** `POST https://localhost:7001/api/auth/login`
   - Devuelve `token` JWT (vigencia de 60 minutos).
   - *Prueba de bloqueo:* Ingresa una contraseña incorrecta 5 veces seguidas; devolverá `423 Locked` durante 5 minutos.
3. **Ver y editar mi perfil:**
   - `GET https://localhost:7002/api/usuarios/mi-perfil` (Header `Authorization: Bearer <JWT>`)
   - `PUT https://localhost:7002/api/usuarios/mi-perfil` (Header `Authorization: Bearer <JWT>`)

### B. Recuperación de contraseña
1. `POST https://localhost:7001/api/auth/olvide-contrasena` con `{ "email": "..." }`
   - Genera un token temporal de un solo uso y lo envía por correo mediante `Notificaciones.Api`.
2. `POST https://localhost:7001/api/auth/restablecer-contrasena` con `{ "email": "...", "token": "...", "nuevaPassword": "..." }`

### C. Administración (requiere JWT de `Administrador`)
Inicia sesión con `admin@sistema.com` / `Admin123*` y usa el JWT resultante en:
- `GET https://localhost:7001/api/auth/usuarios-roles` — Lista usuarios, roles y estado de bloqueo.
- `PUT https://localhost:7001/api/auth/asignar-rol` — Cambia el rol entre `Cliente` y `Administrador`.
- `GET/PUT/DELETE https://localhost:7002/api/usuarios` y `/api/usuarios/{id}` — Gestión administrativa de perfiles.
- `GET https://localhost:7003/api/notificaciones/historial` — Historial de correos enviados y fallidos.

### D. Cómo activar y probar Google Sign-In (`GoogleLoginWeb/index.html`)
Google Identity Services **no funciona** abriendo el archivo como `file://`. Debes servirlo desde un servidor HTTP local en `http://localhost:5500` o `http://127.0.0.1:5500`:

- **Con VS Code:** Clic derecho en `GoogleLoginWeb/index.html` → **Open with Live Server**.
- **Con Python (desde `C:\Users\adria\Desktop\tareadistribuida2\GoogleLoginWeb`):**
  ```powershell
  python -m http.server 5500
  ```
- Luego abre `http://localhost:5500`:
  1. Pega tu `Google Client ID` (el mismo configurado en `Auth.Api`) y haz clic en **Inicializar botón de Google**.
  2. Inicia sesión con tu cuenta de Google.
  3. La página mostrará el `idToken` (con botón para copiarlo y probarlo en Postman), lo enviará automáticamente a `POST https://localhost:7001/api/auth/google`, mostrará el JWT local devuelto y consultará `GET https://localhost:7002/api/usuarios/mi-perfil`.
