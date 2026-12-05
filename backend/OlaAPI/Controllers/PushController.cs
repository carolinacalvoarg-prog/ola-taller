using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OlaAPI.Services;
using OlaCore.Models;
using OlaInfrastructure.Data;
using WebPush;

namespace OlaAPI.Controllers;

public class PushSuscripcionDto
{
    public int AlumnoId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public PushKeysDto Keys { get; set; } = new();
}

public class PushKeysDto
{
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
}

public class PushEndpointDto
{
    public string Endpoint { get; set; } = string.Empty;
}

[ApiController]
[Route("api/[controller]")]
public class PushController : ControllerBase
{
    private readonly OlaDbContext _context;
    private readonly PushConfig _config;
    private readonly PushQueue _queue;
    private readonly IWebHostEnvironment _env;

    public PushController(OlaDbContext context, PushConfig config, PushQueue queue, IWebHostEnvironment env)
    {
        _context = context;
        _config = config;
        _queue = queue;
        _env = env;
    }

    // GET: api/Push/clave-publica
    // El frontend la necesita para suscribirse. Si no hay claves configuradas devuelve 404 y el portal no muestra el botón.
    [HttpGet("clave-publica")]
    public IActionResult GetClavePublica()
    {
        if (!_config.Configurado) return NotFound("Las notificaciones push no están configuradas.");
        return Ok(new { ClavePublica = _config.PublicKey });
    }

    // POST: api/Push/suscribir
    [HttpPost("suscribir")]
    public async Task<IActionResult> Suscribir(PushSuscripcionDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Endpoint) || string.IsNullOrWhiteSpace(dto.Keys.P256dh) || string.IsNullOrWhiteSpace(dto.Keys.Auth))
            return BadRequest("Suscripción incompleta.");
        if (!await _context.Alumnos.AnyAsync(a => a.Id == dto.AlumnoId))
            return NotFound("Alumno no encontrado.");

        // El mismo dispositivo puede volver a suscribirse (o lo usa otro alumno): se actualiza
        var existente = await _context.PushSuscripciones.FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint);
        if (existente == null)
        {
            existente = new PushSuscripcion { Endpoint = dto.Endpoint, FechaCreacion = DateTime.UtcNow };
            _context.PushSuscripciones.Add(existente);
        }
        existente.AlumnoId = dto.AlumnoId;
        existente.P256dh = dto.Keys.P256dh;
        existente.Auth = dto.Keys.Auth;
        var ua = Request.Headers.UserAgent.ToString();
        existente.UserAgent = ua.Length > 300 ? ua[..300] : ua;

        await _context.SaveChangesAsync();
        return NoContent();
    }

    // POST: api/Push/desuscribir
    [HttpPost("desuscribir")]
    public async Task<IActionResult> Desuscribir(PushEndpointDto dto)
    {
        var existente = await _context.PushSuscripciones.FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint);
        if (existente != null)
        {
            _context.PushSuscripciones.Remove(existente);
            await _context.SaveChangesAsync();
        }
        return NoContent();
    }

    // POST: api/Push/prueba/5 — manda una notificación de prueba a todos los dispositivos del alumno
    [HttpPost("prueba/{alumnoId}")]
    public async Task<IActionResult> Prueba(int alumnoId)
    {
        if (!await _context.PushSuscripciones.AnyAsync(s => s.AlumnoId == alumnoId))
            return NotFound("Este alumno no tiene dispositivos con notificaciones activadas.");

        _queue.Encolar(new PushPendiente(alumnoId, "Ola Taller", "¡Listo! Las notificaciones están activadas.", "/portal-alumno", "prueba"));
        return NoContent();
    }

    // GET: api/Push/generar-claves — solo en desarrollo, para crear las claves VAPID una vez
    [HttpGet("generar-claves")]
    public IActionResult GenerarClaves()
    {
        if (!_env.IsDevelopment()) return NotFound();
        var claves = VapidHelper.GenerateVapidKeys();
        return Ok(new Dictionary<string, string> { ["VAPID_PUBLIC_KEY"] = claves.PublicKey, ["VAPID_PRIVATE_KEY"] = claves.PrivateKey });
    }
}
