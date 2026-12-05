using Microsoft.EntityFrameworkCore;
using OlaInfrastructure.Data;
using OlaAPI.Controllers;
using OlaCore.Models;
using OlaAPI.Services;

var builder = WebApplication.CreateBuilder(args);

// Configuración de la base de datos
var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");

// Prioridad: 1) DATABASE_URL (env), 2) PostgresConnection (appsettings), 3) SQLite
var postgresConnString = builder.Configuration.GetConnectionString("PostgresConnection");

if (!string.IsNullOrEmpty(databaseUrl))
{
    // Producción: PostgreSQL via variable de entorno
    var connStr = databaseUrl;
    if (databaseUrl.StartsWith("postgres://") || databaseUrl.StartsWith("postgresql://"))
    {
        var uri = new Uri(databaseUrl);
        var userInfo = uri.UserInfo.Split(':');
        connStr = $"Host={uri.Host};Port={uri.Port};Database={uri.AbsolutePath.TrimStart('/')};Username={userInfo[0]};Password={userInfo[1]};SSL Mode=Require;Trust Server Certificate=true";
    }

    builder.Services.AddDbContext<OlaDbContext>(options =>
        options.UseNpgsql(connStr));
    Console.WriteLine("Using PostgreSQL database (DATABASE_URL)");
}
else if (!string.IsNullOrEmpty(postgresConnString))
{
    // Desarrollo local con PostgreSQL (appsettings.json)
    var connStr = postgresConnString;
    if (postgresConnString.StartsWith("postgres://") || postgresConnString.StartsWith("postgresql://"))
    {
        var uri = new Uri(postgresConnString);
        var userInfo = uri.UserInfo.Split(':');
        connStr = $"Host={uri.Host};Port={uri.Port};Database={uri.AbsolutePath.TrimStart('/')};Username={userInfo[0]};Password={userInfo[1]};SSL Mode=Require;Trust Server Certificate=true";
    }

    builder.Services.AddDbContext<OlaDbContext>(options =>
        options.UseNpgsql(connStr));
    Console.WriteLine("Using PostgreSQL database (appsettings)");
}
else
{
    // Desarrollo: SQLite local
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    builder.Services.AddDbContext<OlaDbContext>(options =>
        options.UseSqlite(connectionString));
    Console.WriteLine("Using SQLite database");
}

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Avisos de lugar liberado (portal + email con Resend)
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddHttpClient<IEmailSender, ResendEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHostedService<EmailBackgroundService>();
builder.Services.AddScoped<LugarLiberadoService>();

// Notificaciones push (Web Push con claves VAPID)
builder.Services.AddSingleton<PushConfig>();
builder.Services.AddSingleton<PushQueue>();
builder.Services.AddHostedService<PushBackgroundService>();

// Configuración de CORS
var allowedOriginsEnv = Environment.GetEnvironmentVariable("ALLOWED_ORIGINS");
Console.WriteLine($"ALLOWED_ORIGINS env: {allowedOriginsEnv ?? "(not set)"}");

var allowedOrigins = allowedOriginsEnv?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? new[] { "http://localhost:5173", "http://localhost:3000", "https://ola-taller.vercel.app" };

Console.WriteLine($"Allowed origins: {string.Join(", ", allowedOrigins)}");

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend",
        policy =>
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        });
});

var app = builder.Build();

// Aplicar migraciones automáticamente (desarrollo y producción)
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<OlaDbContext>();
    context.Database.Migrate();

    var isSqlite = context.Database.ProviderName?.Contains("Sqlite") == true;

    if (isSqlite)
    {
        // Asegurar columna FechaNacimiento en SQLite (por si la migración no se aplicó)
        try
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Alumnos ADD COLUMN FechaNacimiento TEXT;");
            Console.WriteLine("Column FechaNacimiento added to Alumnos");
        }
        catch (Exception)
        {
            // Falla si la columna ya existe; ignorar.
        }

        // Crear tablas DiasSinClase y AusenciasProgramadas en SQLite si no existen
        try
        {
            context.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS DiasSinClase (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Fecha TEXT NOT NULL,
                    Motivo TEXT
                );
                CREATE UNIQUE INDEX IF NOT EXISTS IX_DiasSinClase_Fecha ON DiasSinClase(Fecha);
            ");
            context.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS AusenciasProgramadas (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    InscripcionId INTEGER NOT NULL,
                    Fecha TEXT NOT NULL,
                    GeneraRecuperacion INTEGER NOT NULL DEFAULT 1,
                    FOREIGN KEY (InscripcionId) REFERENCES Inscripciones(Id) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS IX_AusenciasProgramadas_InscripcionId_Fecha ON AusenciasProgramadas(InscripcionId, Fecha);
            ");
            Console.WriteLine("Tables DiasSinClase and AusenciasProgramadas ensured");
        }
        catch (Exception)
        {
            // Falla si las tablas ya existen; ignorar.
        }
    }

    Console.WriteLine("Database migrations applied");
}

// Configure the HTTP request pipeline.
// Swagger habilitado en todos los entornos para facilitar testing
app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("AllowFrontend");
app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

// Seed users
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<OlaDbContext>();

    // Config: cuántos meses hacia adelante se pueden ver/cancelar clases
    if (!context.ConfiguracionesSistema.Any(c => c.Clave == "MesesAnticipacionCancelacion"))
    {
        // Id explícito: en PostgreSQL el seed con Id=1 no avanza la secuencia
        var nuevoId = (context.ConfiguracionesSistema.Max(c => (int?)c.Id) ?? 0) + 1;
        context.ConfiguracionesSistema.Add(new ConfiguracionSistema
        {
            Id = nuevoId,
            Clave = "MesesAnticipacionCancelacion",
            Valor = "3",
            Descripcion = "Cantidad de meses hacia adelante en los que el alumno puede ver y cancelar clases"
        });
        context.SaveChanges();
    }
    var defaultPasswordHash = AuthController.GetDefaultPasswordHash();

    // Crear admin si no existe
    if (!context.Usuarios.Any(u => u.Rol == "Admin"))
    {
        var adminUser = new Usuario
        {
            Email = "admin@olataller.com",
            PasswordHash = defaultPasswordHash,
            Rol = "Admin",
            Activo = true
        };
        context.Usuarios.Add(adminUser);
        context.SaveChanges();
        Console.WriteLine("Admin user created: admin@olataller.com");
    }

    // Crear usuarios para alumnos existentes que no tengan usuario
    var alumnosSinUsuario = context.Alumnos
        .Where(a => a.Activo && !context.Usuarios.Any(u => u.AlumnoId == a.Id))
        .ToList();

    foreach (var alumno in alumnosSinUsuario)
    {
        var usuario = new Usuario
        {
            Email = alumno.Email,
            PasswordHash = defaultPasswordHash,
            Rol = "Alumno",
            AlumnoId = alumno.Id,
            Activo = true
        };
        context.Usuarios.Add(usuario);
    }
    if (alumnosSinUsuario.Any())
    {
        context.SaveChanges();
        Console.WriteLine($"Created {alumnosSinUsuario.Count} user(s) for existing alumnos");
    }

    // Crear usuarios para profesores existentes que no tengan usuario
    var profesoresSinUsuario = context.Profesores
        .Where(p => p.Activo && !context.Usuarios.Any(u => u.ProfesorId == p.Id))
        .ToList();

    foreach (var profesor in profesoresSinUsuario)
    {
        var usuario = new Usuario
        {
            Email = profesor.Email,
            PasswordHash = defaultPasswordHash,
            Rol = "Profesor",
            ProfesorId = profesor.Id,
            Activo = true
        };
        context.Usuarios.Add(usuario);
    }
    if (profesoresSinUsuario.Any())
    {
        context.SaveChanges();
        Console.WriteLine($"Created {profesoresSinUsuario.Count} user(s) for existing profesores");
    }
}

app.Run();
