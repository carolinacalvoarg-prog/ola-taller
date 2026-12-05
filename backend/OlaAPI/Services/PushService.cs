using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using OlaInfrastructure.Data;
using WebPush;

namespace OlaAPI.Services;

/// <summary>Una notificación push para todos los dispositivos de un alumno.</summary>
/// <param name="Url">Ruta del frontend que se abre al tocar la notificación (ej. "/portal-alumno").</param>
/// <param name="Tag">Notificaciones con el mismo tag se reemplazan en vez de acumularse.</param>
public record PushPendiente(int AlumnoId, string Titulo, string Cuerpo, string Url = "/", string? Tag = null);

/// <summary>
/// Claves VAPID para Web Push. Variables de entorno:
///   VAPID_PUBLIC_KEY, VAPID_PRIVATE_KEY (generar con GET /api/push/generar-claves en desarrollo)
///   VAPID_SUBJECT (ej. "mailto:contacto@olataller.com")
/// Sin claves no se manda nada: solo se escribe en el log.
/// </summary>
public class PushConfig
{
    public string? PublicKey { get; } = Environment.GetEnvironmentVariable("VAPID_PUBLIC_KEY");
    public string? PrivateKey { get; } = Environment.GetEnvironmentVariable("VAPID_PRIVATE_KEY");
    public string Subject { get; } = Environment.GetEnvironmentVariable("VAPID_SUBJECT") ?? "mailto:admin@olataller.com";

    public bool Configurado => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}

/// <summary>Cola en memoria de notificaciones push (igual que EmailQueue).</summary>
public class PushQueue
{
    private readonly Channel<PushPendiente> _canal = Channel.CreateUnbounded<PushPendiente>();

    public void Encolar(PushPendiente push) => _canal.Writer.TryWrite(push);

    public IAsyncEnumerable<PushPendiente> LeerTodos(CancellationToken ct) => _canal.Reader.ReadAllAsync(ct);
}

/// <summary>Toma las notificaciones de la cola y las manda a cada dispositivo del alumno.</summary>
public class PushBackgroundService : BackgroundService
{
    private readonly PushQueue _queue;
    private readonly PushConfig _config;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PushBackgroundService> _logger;
    private readonly WebPushClient _client = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public PushBackgroundService(PushQueue queue, PushConfig config, IServiceScopeFactory scopeFactory, ILogger<PushBackgroundService> logger)
    {
        _queue = queue;
        _config = config;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var push in _queue.LeerTodos(stoppingToken))
        {
            try
            {
                await EnviarAsync(push, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enviando push al alumno {AlumnoId}", push.AlumnoId);
            }
        }
    }

    private async Task EnviarAsync(PushPendiente push, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OlaDbContext>();

        var suscripciones = await db.PushSuscripciones.Where(s => s.AlumnoId == push.AlumnoId).ToListAsync(ct);
        if (suscripciones.Count == 0) return;

        if (!_config.Configurado)
        {
            _logger.LogInformation("[Push no enviado: faltan claves VAPID] Alumno {AlumnoId} ({Cantidad} dispositivo/s) | {Titulo}: {Cuerpo}",
                push.AlumnoId, suscripciones.Count, push.Titulo, push.Cuerpo);
            return;
        }

        var vapid = new VapidDetails(_config.Subject, _config.PublicKey, _config.PrivateKey);
        var payload = JsonSerializer.Serialize(new { title = push.Titulo, body = push.Cuerpo, url = push.Url, tag = push.Tag }, JsonOpts);

        var vencidas = false;
        foreach (var s in suscripciones)
        {
            try
            {
                await _client.SendNotificationAsync(new PushSubscription(s.Endpoint, s.P256dh, s.Auth), payload, vapid, ct);
            }
            catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                // El navegador dio de baja la suscripción (desinstaló la app, borró datos, etc.)
                db.PushSuscripciones.Remove(s);
                vencidas = true;
            }
            catch (WebPushException ex)
            {
                _logger.LogWarning("Push rechazado ({Status}) para alumno {AlumnoId}: {Mensaje}", (int)ex.StatusCode, push.AlumnoId, ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Un dispositivo con problemas no tiene que frenar a los demás
                _logger.LogWarning("No se pudo mandar push a un dispositivo del alumno {AlumnoId}: {Mensaje}", push.AlumnoId, ex.Message);
            }
        }

        _logger.LogInformation("Push enviado al alumno {AlumnoId} ({Cantidad} dispositivo/s): {Titulo}", push.AlumnoId, suscripciones.Count, push.Titulo);
        if (vencidas) await db.SaveChangesAsync(ct);
    }
}
