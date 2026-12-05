using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Channels;
using OlaInfrastructure.Data;

namespace OlaAPI.Services;

public record EmailPendiente(string Para, string Asunto, string Html, int? NotificacionId);

/// <summary>
/// Cola en memoria para mandar emails sin demorar la respuesta de la API.
/// Si el servidor se reinicia con emails en cola, esos emails se pierden
/// (el aviso en el portal sí queda guardado).
/// </summary>
public class EmailQueue
{
    private readonly Channel<EmailPendiente> _canal = Channel.CreateUnbounded<EmailPendiente>();

    public void Encolar(EmailPendiente email) => _canal.Writer.TryWrite(email);

    public IAsyncEnumerable<EmailPendiente> LeerTodos(CancellationToken ct) => _canal.Reader.ReadAllAsync(ct);
}

public interface IEmailSender
{
    bool Configurado { get; }
    Task EnviarAsync(string para, string asunto, string html, CancellationToken ct = default);
}

/// <summary>
/// Envío de emails con Resend (https://resend.com).
/// Variables de entorno: RESEND_API_KEY y EMAIL_FROM (ej. "Ola Taller &lt;avisos@tudominio.com&gt;").
/// Sin RESEND_API_KEY no se manda nada: solo se escribe en el log.
/// </summary>
public class ResendEmailSender : IEmailSender
{
    private readonly HttpClient _http;
    private readonly ILogger<ResendEmailSender> _logger;
    private readonly string? _apiKey = Environment.GetEnvironmentVariable("RESEND_API_KEY");
    private readonly string _from = Environment.GetEnvironmentVariable("EMAIL_FROM") ?? "Ola Taller <onboarding@resend.dev>";

    public ResendEmailSender(HttpClient http, ILogger<ResendEmailSender> logger)
    {
        _http = http;
        _logger = logger;
    }

    public bool Configurado => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task EnviarAsync(string para, string asunto, string html, CancellationToken ct = default)
    {
        if (!Configurado)
        {
            _logger.LogInformation("[Email no enviado: falta RESEND_API_KEY] Para: {Para} | {Asunto}", para, asunto);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = JsonContent.Create(new { from = _from, to = new[] { para }, subject = asunto, html });

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Resend respondió {(int)response.StatusCode}: {body}");
        }
    }
}

/// <summary>Toma los emails de la cola y los manda de a uno.</summary>
public class EmailBackgroundService : BackgroundService
{
    private readonly EmailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailBackgroundService> _logger;

    public EmailBackgroundService(EmailQueue queue, IServiceScopeFactory scopeFactory, ILogger<EmailBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in _queue.LeerTodos(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                await sender.EnviarAsync(email.Para, email.Asunto, email.Html, stoppingToken);

                if (sender.Configurado && email.NotificacionId.HasValue)
                {
                    var db = scope.ServiceProvider.GetRequiredService<OlaDbContext>();
                    var notif = await db.Notificaciones.FindAsync(new object[] { email.NotificacionId.Value }, stoppingToken);
                    if (notif != null)
                    {
                        notif.EmailEnviado = true;
                        await db.SaveChangesAsync(stoppingToken);
                    }
                }

                // Resend permite ~2 requests por segundo en el plan gratuito
                await Task.Delay(600, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enviando email a {Para}", email.Para);
            }
        }
    }
}
